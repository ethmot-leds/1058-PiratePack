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
    /// Undertow's Java drivetrain behavior layered on Rebuilt's shared field-centric swerve controller.
    /// Assign the action references on the Undertow prefab once its player-input map is finalized.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    [RequireComponent(typeof(DriveController), typeof(RobotBase), typeof(PlayerInput))]
    public sealed class UndertowDriveController : MonoBehaviour
    {
        private const float NormalMultiplier = 0.70f;
        private const float SlowMultiplier = 0.25f;
        private const float BumpMultiplier = 2.8f / (15.5f * 0.3048f);

        [Header("Heading")]
        [SerializeField] private RebuiltAutoAimController autoAim;
        [SerializeField] private Transform practiceHub;
        [SerializeField] private float shooterYaw = 180f;
        [SerializeField, Range(0.5f, 8f)] private float alignmentTolerance = 2f;
        private Rigidbody body;
        private float? holdHeading;
        private float alignedTime;
        private bool shotRequested;
        private bool missingHub;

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
            _robot = GetComponent<RobotBase>();
            _playerInput = GetComponent<PlayerInput>();
            // The shipping game may predate the optional perspective reset hook.
            var reset = typeof(DriveController).GetMethod("ResetFieldCentricPerspective", Type.EmptyTypes);
            if (reset != null)
                _resetFieldPerspective = (Action)Delegate.CreateDelegate(typeof(Action), _drive, reset);
        }

        private void Update()
        {
            if (BaseGameManager.Instance == null || BaseGameManager.Instance.RobotState != RobotState.Enabled)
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

        // Called before drive input is consumed so the feeder and swerve
        // use the same heading error in each physics step.
        public bool RequestHubShot(bool requested, out Vector3 target)
        {
            target = default;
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
                if (!autoAim || missingHub) return false;
                try
                {
                    autoAim.SetDefaultMap(DefaultMap.Hub);
                    target = autoAim.GetCurrentTarget();
                }
                catch (System.Collections.Generic.KeyNotFoundException)
                {
                    missingHub = true;
                    Debug.LogWarning("Undertow cannot shoot without an alliance hub target.", this);
                    return false;
                }
            }
            var delta = target - body.position;
            delta.y = 0f;
            if (delta.sqrMagnitude < 0.01f)
            {
                alignedTime = 0f;
                return false;
            }
            float heading = Mathf.Atan2(delta.x, delta.z) * Mathf.Rad2Deg - shooterYaw;
            float error = HoldYaw(heading);
            alignedTime = Mathf.Abs(error) <= alignmentTolerance && Mathf.Abs(body.angularVelocity.y) < 0.21f
                ? alignedTime + Time.fixedDeltaTime : 0f;
            return alignedTime >= 0.10f;
        }

        private float HoldYaw(float heading)
        {
            float error = Mathf.DeltaAngle(body.rotation.eulerAngles.y, heading);
            float rate = body.angularVelocity.y * Mathf.Rad2Deg;
            _drive.TurnAssist(Mathf.Clamp(error * 5f - rate * 0.35f, -190f, 190f), true);
            return error;
        }

        private void FixedUpdate()
        {
            if (BaseGameManager.Instance == null || BaseGameManager.Instance.RobotState != RobotState.Enabled)
            {
                holdHeading = null;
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
            float multiplier = _bumpSlow ? BumpMultiplier : slowHeld ? SlowMultiplier : NormalMultiplier;
            _drive.SetDriveMp(multiplier);
            _drive.SetTurnMp(multiplier);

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

            foreach (var device in _playerInput.devices)
            {
                if (device is Keyboard keyboard)
                    return keyboard;
            }

            return null;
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
