using Games.Rebuilt.Robots;
using MoSimCore.BaseClasses.GameManagement;
using MoSimCore.Enums;
using RobotFramework.Components;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PiratePack.Rebuilt.Undertow
{
    [DefaultExecutionOrder(-110)]
    public sealed class UndertowFuelControls : MonoBehaviour
    {
        [SerializeField] private UndertowIntakeHopperController intake;
        [SerializeField] private RollerGroup indexer;
        [SerializeField] private RollerGroup cannon;
        [SerializeField] private Transform hood;
        [SerializeField] private float indexerRpm = 1600f;
        [Header("Hub shots")]
        [SerializeField, Min(1f)] private float maxShotRpm = 5500f;
        [SerializeField, Min(0.1f)] private float speedPerThousandRpm = 2.5f;
        [SerializeField, Min(0.1f)] private float arcClearance = 0.85f;
        [SerializeField, Min(0.05f)] private float shotInterval = 0.16f;
        [SerializeField] private float passRpm = 4800f;
        [SerializeField] private float passHoodAngle = 33f;
        [SerializeField, Min(0f)] private float spinUpSeconds = 0.25f;
        [SerializeField, Min(1f)] private float hoodDegreesPerSecond = 120f;

        private RebuiltRobotBase rebuilt;
        private PlayerInput input;
        private Quaternion homeHoodRotation;
        private float hoodAngle;
        private float spinTime;
        private bool intakeDeployed;
        private UndertowDriveController drive;
        private readonly Collider[] fuel = new Collider[32];
        private int fuelMask;
        private float nextShot;
        private Rigidbody chassis;

        private void Awake()
        {
            rebuilt = GetComponent<RebuiltRobotBase>();
            drive = GetComponent<UndertowDriveController>();
            input = GetComponent<PlayerInput>();
            homeHoodRotation = hood.localRotation;
            chassis = GetComponent<Rigidbody>();
            fuelMask = LayerMask.GetMask("GamePiece1");
        }

        private void Update()
        {
            if (!input || !input.inputIsActive || !BaseGameManager.Instance ||
                BaseGameManager.Instance.RobotState != RobotState.Enabled) return;
            var keyboard = PairedKeyboard();
            if (keyboard == null) return;
            if (keyboard.backslashKey.wasPressedThisFrame)
                intake.TuneDeployment(0f, true);
            else if (keyboard.leftBracketKey.wasPressedThisFrame || keyboard.rightBracketKey.wasPressedThisFrame)
            {
                float step = keyboard.ctrlKey.isPressed ? 1f : 5f;
                intake.TuneDeployment(keyboard.leftBracketKey.wasPressedThisFrame ? -step : step, false);
            }
        }

        private void FixedUpdate()
        {
            bool enabled = BaseGameManager.Instance != null &&
                           BaseGameManager.Instance.RobotState == RobotState.Enabled && input.inputIsActive;
            var keyboard = enabled ? PairedKeyboard() : null;
            bool collecting = enabled && (Pressed("Intake") || (rebuilt != null && rebuilt.IntakeAction) ||
                                           (keyboard != null && keyboard.shiftKey.isPressed));
            bool passing = enabled && (Pressed("AutoPass") || (keyboard != null && keyboard.eKey.isPressed));
            bool shooting = enabled && (Pressed("ManualShoot") || Pressed("AutoShoot") ||
                                       (keyboard != null && (keyboard.qKey.isPressed || keyboard.kKey.isPressed)));
            bool reverse = enabled && (Pressed("DpadR") || (keyboard != null && keyboard.xKey.isPressed));
            bool stow = enabled && (Pressed("Stow") || (keyboard != null && keyboard.zKey.isPressed));
            bool firing = (shooting || passing) && !reverse && !stow;
            bool aligned = drive.RequestHubShot(shooting && firing, out var hub);
            passing &= !shooting;

            // Shift controls roller power directly, but the pivot holds its last command.
            if (!enabled || stow || (shooting && firing))
                intakeDeployed = false;
            else if (collecting)
                intakeDeployed = true;
            collecting &= intakeDeployed;

            var exit = hood.position + transform.up * 0.10f;
            float rpm = 0f, targetHood = 0f;
            if (firing && passing)
            {
                rpm = passRpm;
                targetHood = passHoodAngle;
            }
            else if (firing && !PlanShot(exit, hub, out rpm, out targetHood))
            {
                firing = false;
                targetHood = 0f;
            }
            spinTime = firing ? spinTime + Time.fixedDeltaTime : 0f;
            hoodAngle = Mathf.MoveTowards(hoodAngle, targetHood, hoodDegreesPerSecond * Time.fixedDeltaTime);
            hood.localRotation = homeHoodRotation * Quaternion.AngleAxis(hoodAngle, Vector3.right);
            bool feeding = firing && (passing || aligned) && spinTime >= spinUpSeconds &&
                           Mathf.Abs(hoodAngle - targetHood) < 1f;

            intake.SetIntakePosition(shooting && firing
                ? UndertowIntakeHopperController.IntakePosition.Shooting
                : intakeDeployed
                ? UndertowIntakeHopperController.IntakePosition.Deployed
                : UndertowIntakeHopperController.IntakePosition.Retracted);
            intake.SetIntakeRollerState(reverse ? UndertowIntakeHopperController.IntakeRollerState.Reverse
                : collecting ? UndertowIntakeHopperController.IntakeRollerState.Intake
                : UndertowIntakeHopperController.IntakeRollerState.Off);
            intake.SetConveyorState(reverse ? UndertowIntakeHopperController.ConveyorState.Reverse
                : feeding && passing ? UndertowIntakeHopperController.ConveyorState.Feed
                : collecting ? UndertowIntakeHopperController.ConveyorState.Intake
                : UndertowIntakeHopperController.ConveyorState.Off);
            indexer.SetRpm(reverse ? -indexerRpm : feeding ? indexerRpm : 0f);
            cannon.SetRpm(reverse ? -1200f : firing ? rpm : 0f);
            if (feeding && !passing) FeedHubShot(exit, rpm);
        }

        // Aim for a descending crossing at the hub node. Fuel has zero drag.
        private bool PlanShot(Vector3 exit, Vector3 hub, out float rpm, out float angle)
        {
            rpm = angle = 0f;
            float gravity = -Physics.gravity.y;
            var delta = hub - exit;
            float rise = delta.y + arcClearance;
            if (gravity <= 0f || rise <= 0f || arcClearance <= 0f || hub == Vector3.zero) return false;
            float up = Mathf.Sqrt(2f * gravity * rise);
            float time = up / gravity + Mathf.Sqrt(2f * arcClearance / gravity);
            delta.y = 0f;
            float horizontal = delta.magnitude / time;
            // PhysX integrates gravity before advancing the position.
            up += gravity * Time.fixedDeltaTime * 0.5f;
            angle = Mathf.Atan2(horizontal, up) * Mathf.Rad2Deg;
            rpm = new Vector2(horizontal, up).magnitude * 1000f / speedPerThousandRpm;
            return rpm <= maxShotRpm && angle < 70f;
        }

        private void FeedHubShot(Vector3 exit, float rpm)
        {
            // Keep the rear gate closed and meter the bottom row into the hood.
            int count = Physics.OverlapBoxNonAlloc(transform.TransformPoint(0f, 0.365f, 0.09f),
                new Vector3(0.25f, 0.05f, 0.16f), fuel, transform.rotation, fuelMask,
                QueryTriggerInteraction.Ignore);
            Rigidbody first = null;
            float nearest = 0f;
            for (int i = 0; i < count; i++)
            {
                var ball = fuel[i].attachedRigidbody;
                if (!ball || ball.isKinematic || !ball.CompareTag("Fuel")) continue;
                var local = transform.InverseTransformPoint(ball.position);
                if (Mathf.Abs(local.x) > 0.28f || local.z < -0.14f || local.z > 0.32f ||
                    local.y < 0.29f || local.y > 0.46f) continue;
                if (local.z < nearest)
                {
                    first = ball;
                    nearest = local.z;
                }
                float speed = Vector3.Dot(ball.velocity - chassis.GetPointVelocity(ball.position), transform.forward);
                ball.AddForce(-transform.forward * Mathf.Clamp(speed + 1f, 0f, 18f * Time.fixedDeltaTime),
                    ForceMode.VelocityChange);
            }
            if (!first || Time.fixedTime < nextShot ||
                Physics.CheckSphere(exit, 0.075f, fuelMask, QueryTriggerInteraction.Ignore)) return;
            // Transfer through the CAD indexer, then leave the entire flight to Unity.
            first.position = exit;
            float tilt = hoodAngle * Mathf.Deg2Rad;
            var rear = Vector3.ProjectOnPlane(-transform.forward, Vector3.up).normalized;
            first.velocity = (Vector3.up * Mathf.Cos(tilt) + rear * Mathf.Sin(tilt))
                             * (rpm * speedPerThousandRpm / 1000f);
            nextShot = Time.fixedTime + shotInterval;
        }

        private bool Pressed(string action) => input.currentActionMap?.FindAction(action)?.IsPressed() == true;

        private Keyboard PairedKeyboard()
        {
            foreach (var device in input.devices)
                if (device is Keyboard keyboard)
                    return keyboard;
            return null;
        }
    }
}
