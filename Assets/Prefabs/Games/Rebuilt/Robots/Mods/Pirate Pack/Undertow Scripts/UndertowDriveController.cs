using System;
using Games.Rebuilt.Components;
using MoSimCore.BaseClasses.GameManagement;
using MoSimCore.Enums;
using RobotFramework;
using RobotFramework.Controllers.Drivetrain;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PiratePack.Rebuilt.Undertow
{
    /// <summary>
    /// Field-centric swerve, heading lock and disabled braking for both Pirate Pack robots.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    [RequireComponent(typeof(DriveController), typeof(RobotBase), typeof(PlayerInput))]
    public sealed class UndertowDriveController : MonoBehaviour
    {
        private const float NormalTurnMultiplier = 0.70f;
        private const float SlowMultiplier = 0.25f;
        private const float ScoreOnTheMoveMultiplier = 0.30f;
        private const float FeedOnTheMoveMultiplier = 0.50f;
        private const float BumpMultiplier = 2.8f / (15.5f * 0.3048f);

        [Header("Heading")]
        [SerializeField] private RebuiltAutoAimController autoAim;
        [SerializeField] private Transform practiceHub;
        [SerializeField] private float shooterYaw = 180f;
        [SerializeField, Range(0.5f, 8f)] private float alignmentTolerance = 2f;
        [SerializeField, Range(2f, 20f)] private float passAlignmentTolerance = 8f;
        private Rigidbody body;
        private WheelCollider[] brakeWheels;
        private float? holdHeading;
        private float alignedTime;
        private bool shotRequested;
        private Vector3 previousTarget;
        private bool previousPass;
        private bool warnedMissingTarget;

        [Header("Driver actions")]
        [SerializeField] private InputActionReference slow;
        [SerializeField] private InputActionReference brake;
        [SerializeField] private InputActionReference hubLock;
        [SerializeField] private InputActionReference feedLock;
        [SerializeField] private InputActionReference trenchForeAftLock;
        [SerializeField] private InputActionReference trenchLateralLock;
        [SerializeField] private InputActionReference enableBumpSlow;
        [SerializeField] private InputActionReference disableBumpSlow;
        [SerializeField] private InputActionReference resetPerspective;

        public enum Shot { None, Score, Feed }

        /// <summary>The shot being asked for, set by the fuel controls before this runs.</summary>
        public Shot Firing { get; set; }

        private DriveController _drive;
        private RobotBase _robot;
        private PlayerInput _playerInput;
        private bool _bumpSlow;
        private bool _resetRequested;
        private Action _resetFieldPerspective;

        private void Awake()
        {
            _drive = GetComponent<DriveController>();
            body = GetComponent<Rigidbody>();
            brakeWheels = GetComponentsInChildren<WheelCollider>(true);
            _robot = GetComponent<RobotBase>();
            _playerInput = GetComponent<PlayerInput>();
            // The shipping game may predate the optional perspective reset hook.
            var reset = typeof(DriveController).GetMethod("ResetFieldCentricPerspective", Type.EmptyTypes);
            if (reset != null)
                _resetFieldPerspective = (Action)Delegate.CreateDelegate(typeof(Action), _drive, reset);
        }

        private void Update()
        {
            if (!RobotControls.RobotEnabled)
            {
                _resetRequested = false;
                return;
            }

            var keyboard = GetPairedKeyboard();
            if (keyboard != null && keyboard.nKey.wasPressedThisFrame) _bumpSlow = !_bumpSlow;
            if (Triggered(enableBumpSlow)) _bumpSlow = true;
            if (Triggered(disableBumpSlow)) _bumpSlow = false;
            _resetRequested |= Triggered(resetPerspective) ||
                               (keyboard != null && keyboard.hKey.wasPressedThisFrame);
        }

        private void Start()
        {
            // Practice has a follow camera instead of a driver-station camera.
            if (_robot is EmptyRobotBase && autoAim) _resetRequested = true;
        }

        // Called before drive input is consumed so the feeder and swerve
        // use the same heading error in each physics step.
        public bool RequestShot(bool requested, bool outsideAlliance, out Vector3 target, out bool zonePass)
        {
            target = default;
            zonePass = outsideAlliance && !practiceHub;
            shotRequested = requested;
            if (!requested)
            {
                alignedTime = 0f;
                return false;
            }
            holdHeading = null;
            if (practiceHub) target = practiceHub.position;
            else
            {
                if (!autoAim) { alignedTime = 0f; return false; }
                try
                {
                    if (zonePass) autoAim.SetPassMapClosest();
                    else autoAim.SetDefaultMap(DefaultMap.Hub);
                    target = autoAim.GetCurrentTarget();
                }
                catch (System.Collections.Generic.KeyNotFoundException)
                {
                    target = default;
                }
            }
            if (target == Vector3.zero)
            {
                if (!warnedMissingTarget) Debug.LogWarning("Undertow is waiting for an alliance aim target.", this);
                warnedMissingTarget = true;
                alignedTime = 0f;
                return false;
            }
            warnedMissingTarget = false;
            if (zonePass != previousPass || target != previousTarget) alignedTime = 0f;
            previousPass = zonePass;
            previousTarget = target;
            var delta = target - body.position;
            delta.y = 0f;
            if (delta.sqrMagnitude < 0.01f)
            {
                alignedTime = 0f;
                return false;
            }
            float heading = Mathf.Atan2(delta.x, delta.z) * Mathf.Rad2Deg - shooterYaw;
            // Driving swings the bearing to the target. Turn with it so the robot
            // stays on aim and can keep firing on the move.
            var travel = body.velocity;
            float bearingRate = (delta.x * travel.z - delta.z * travel.x) / delta.sqrMagnitude;
            float error = HoldYaw(heading, bearingRate * Mathf.Rad2Deg, zonePass);
            float tolerance = zonePass ? passAlignmentTolerance : alignmentTolerance;
            // The hub's low turn-rate limit would otherwise delay passes until nearly centered.
            float rateLimit = zonePass ? Mathf.Max(0.21f, tolerance * 5f * Mathf.Deg2Rad) : 0.21f;
            alignedTime = Mathf.Abs(error) <= tolerance && Mathf.Abs(body.angularVelocity.y - bearingRate) < rateLimit
                ? alignedTime + Time.fixedDeltaTime : 0f;
            return alignedTime >= 0.10f;
        }

        private float HoldYaw(float heading, float headingRate, bool zonePass)
        {
            float error = Mathf.DeltaAngle(body.rotation.eulerAngles.y, heading);
            float rate = body.angularVelocity.y * Mathf.Rad2Deg - headingRate;
            // Limit hub turns by the stopping distance remaining, then use
            // yaw-rate feedback to settle inside the firing window.
            float turn = zonePass
                ? Mathf.Clamp(error * 5f - rate * 0.35f, -190f, 190f)
                : HubTurnRate(error, rate);
            _drive.TurnAssist(turn + headingRate, true);
            return error;
        }

        private static float HubTurnRate(float error, float rate)
        {
            const float maxRate = 390f; // degrees per second
            const float braking = 900f; // degrees per second squared
            float limit = Mathf.Min(maxRate, Mathf.Sqrt(2f * braking * Mathf.Abs(error)));
            return Mathf.Clamp(error * 13f - rate * 0.25f, -limit, limit);
        }

        private void BrakeOnGround()
        {
            if (body.isKinematic || body.IsSleeping()) return;
            int contacts = 0;
            foreach (var wheel in brakeWheels)
                if (wheel && wheel.isGrounded) contacts++;
            if (contacts == 0) return;

            // The shared swerve controller uses passive rolling drag when
            // disabled. Add bounded tire braking without freezing collisions.
            float step = Time.fixedDeltaTime * contacts / brakeWheels.Length;
            var planar = Vector3.ProjectOnPlane(body.velocity, Vector3.up);
            body.AddForce(-Vector3.ClampMagnitude(planar, 10f * step), ForceMode.VelocityChange);
            body.AddTorque(Vector3.up * Mathf.Clamp(-body.angularVelocity.y, -20f * step, 20f * step),
                ForceMode.VelocityChange);
        }

        private void FixedUpdate()
        {
            if (!RobotControls.RobotEnabled)
            {
                holdHeading = null;
                if (BaseGameManager.Instance) BrakeOnGround();
                return;
            }

            _robot.IsFieldCentric = true;
            var keyboard = GetPairedKeyboard();

            if (_resetRequested)
            {
                _resetFieldPerspective?.Invoke();
                _resetRequested = false;
            }

            bool slowHeld = Held(slow) || (keyboard != null && keyboard.leftCtrlKey.isPressed);
            float multiplier = _bumpSlow ? BumpMultiplier : slowHeld ? SlowMultiplier : 1f;
            bool firingOnTheMove = Firing != Shot.None && _playerInput.inputIsActive && _robot.TranslateAction != null &&
                                   _robot.TranslateAction.ReadValue<Vector2>().sqrMagnitude > 0.0025f;
            float shotCap = Firing == Shot.Score ? ScoreOnTheMoveMultiplier : FeedOnTheMoveMultiplier;
            _drive.SetDriveMp(firingOnTheMove ? Mathf.Min(multiplier, shotCap) : multiplier);
            _drive.SetTurnMp(Mathf.Min(multiplier, NormalTurnMultiplier));

            if (Held(brake) || (keyboard != null && keyboard.bKey.isPressed))
            {
                holdHeading = null;
                // Unity has no swerve-module X-lock. A zero chassis command is the closest current framework behavior.
                _drive.OverrideInput(0f, 0f, 0f, DriveController.DrivePerspective.RobotRelative);
                return;
            }

            if (shotRequested) return;

            if (autoAim && Held(hubLock))
            {
                autoAim.SetDefaultMap(DefaultMap.Hub);
                autoAim.Aim();
            }
            else if (autoAim && Held(feedLock))
            {
                autoAim.SetPassMapClosest();
                autoAim.Aim();
            }
            else if (autoAim && Held(trenchForeAftLock))
            {
                autoAim.Aim(NearestHeading(0f, 180f), 0f);
            }
            else if (autoAim && Held(trenchLateralLock))
            {
                autoAim.Aim(NearestHeading(90f, 270f), 0f);
            }
            else if (_playerInput.inputIsActive && _robot.TranslateAction != null && _robot.RotateAction != null &&
                     (_robot.TranslateAction.ReadValue<Vector2>().sqrMagnitude > 0.0025f ||
                      (holdHeading.HasValue && body.velocity.sqrMagnitude > 0.01f)) &&
                     Mathf.Abs(_robot.RotateAction.ReadValue<float>()) < 0.05f)
            {
                holdHeading ??= body.rotation.eulerAngles.y;
                // Keep correcting through direction changes and coast-down. A
                // saturated swerve module has little torque left for yaw control.
                float error = Mathf.DeltaAngle(body.rotation.eulerAngles.y, holdHeading.Value);
                float correction = 350f * Mathf.Deg2Rad * error - 36f * body.angularVelocity.y;
                body.AddTorque(Vector3.up * Mathf.Clamp(correction, -24f, 24f), ForceMode.Acceleration);
                _drive.TurnAssist(0f, true);
                return;
            }
            holdHeading = null;
        }

        private Keyboard GetPairedKeyboard()
        {
            if (_robot.SelectedDevice != PlayerDevice.Keyboard || !_playerInput.inputIsActive)
                return null;

            return RobotControls.PairedKeyboard(_playerInput);
        }

        private float NearestHeading(float first, float second)
        {
            float current = transform.eulerAngles.y;
            return Mathf.Abs(Mathf.DeltaAngle(current, first)) <= Mathf.Abs(Mathf.DeltaAngle(current, second))
                ? first
                : second;
        }

        private static bool Held(InputActionReference action) => action != null && action.action != null && action.action.IsPressed();

        private static bool Triggered(InputActionReference action) => action != null && action.action != null && action.action.WasPressedThisFrame();
    }
}
