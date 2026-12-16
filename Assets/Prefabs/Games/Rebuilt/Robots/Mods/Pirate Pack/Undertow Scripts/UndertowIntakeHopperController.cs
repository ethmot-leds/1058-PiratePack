using RobotFramework.Components;
using MoSimCore.BaseClasses.GameManagement;
using MoSimCore.Enums;
using UnityEngine;

namespace PiratePack.Rebuilt.Undertow
{
    /// <summary>
    /// Configurable intake-pivot and hopper-conveyor behavior for Undertow.
    /// Assign the pivot joint and roller groups on the robot prefab, then tune the
    /// heights and RPM values against the finished model.
    /// </summary>
    public sealed class UndertowIntakeHopperController : MonoBehaviour
    {
        public enum IntakePosition
        {
            Retracted,
            Middle,
            Deployed,
            Bump,
            Custom,
            Shooting
        }

        public enum ConveyorState
        {
            Off,
            Intake,
            Feed,
            Reverse
        }

        public enum IntakeRollerState
        {
            Off,
            Intake,
            Reverse
        }

        [Header("Intake pivot")]
        [SerializeField] private GenericJoint intakePivot;
        [Tooltip("Tucked angle before the first deployment, with the hopper collapsed.")]
        [SerializeField, Range(-45f, 0f)] private float startingAngle = -28f;
        [Tooltip("Intake angle while shooting or stowed after the first deployment.")]
        [SerializeField] private float retractedHeight;
        [Tooltip("Unity angle for the Java middle intake position.")]
        [SerializeField] private float middleHeight;
        [Tooltip("Deployed angle in degrees from the assembled pose. Negative values reverse travel.")]
        [SerializeField, Range(-150f, 150f)] private float deployedHeight = 112f;
        [Tooltip("Unity angle used while traversing the bump.")]
        [SerializeField] private float bumpHeight;
        [SerializeField] private float intakeRollerRpm = 300f;
        [SerializeField] private float intakeReverseRpm = -300f;
        [SerializeField] private RollerGroup intakeRollers;

        [Header("Fuel pickup")]
        [SerializeField, Range(0f, 0.35f)] private float suctionReach = 0.105f;
        [SerializeField, Range(0.5f, 5f)] private float suctionSpeed = 1.1f;
        private readonly Collider[] nearby = new Collider[32];
        private readonly System.Collections.Generic.List<Rigidbody> lifting = new System.Collections.Generic.List<Rigidbody>();
        private int fuelMask;
        private Transform mouth;
        private InteractionRoller outerRoller;
        private BoxCollider intakeGate, feedGate;
        private Collider rollerCore;
        private readonly System.Collections.Generic.List<Collider> ballColliders = new System.Collections.Generic.List<Collider>();

        [Header("Hopper conveyor")]
        [SerializeField] private RollerGroup hopperConveyor;
        [Tooltip("Low forward speed used to retain game pieces while intaking. The Java reference currently uses zero output.")]
        [SerializeField] private float hopperIntakeRpm;
        [SerializeField] private float hopperFeedRpm = 3000f;
        [SerializeField] private float hopperReverseRpm = -600f;

        [Header("Runtime state")]
        [SerializeField] private IntakePosition intakePosition = IntakePosition.Retracted;
        [SerializeField] private IntakeRollerState intakeRollerState = IntakeRollerState.Off;
        [SerializeField] private ConveyorState conveyorState = ConveyorState.Off;

        private float _customHeight;
        private ConfigurableJoint pivotJoint;
        private UndertowHopperSlide hopperSlide;
        private Quaternion restRotation;
        private float displayUntil;
        private float? angleOverride;
        private const string AngleKey = "PiratePack.Undertow.DeployedAngle";
        private float DeployedAngle => angleOverride ?? deployedHeight;

        private void Start()
        {
            if (intakePivot != null)
            {
                pivotJoint = intakePivot.GetComponent<ConfigurableJoint>();
                mouth = intakePivot.transform.Find("Fuel Roller 1");
                if (mouth) outerRoller = mouth.GetComponent<InteractionRoller>();
                fuelMask = LayerMask.GetMask("GamePiece1");
                // The CAD hopper has no collision surfaces above the chassis.
                // Overlap the chassis floor and corners. Incoming balls alone
                // pass through the front gate while the rollers guide them in.
                intakeGate = AddHopperWall(new Vector3(0f, 0.41f, 0.345f), new Vector3(0.72f, 0.30f, 0.04f));
                feedGate = AddHopperWall(new Vector3(0f, 0.41f, -0.16f), new Vector3(0.72f, 0.30f, 0.04f));
                foreach (float x in new[] { -0.34f, 0.34f })
                    AddHopperWall(new Vector3(x, 0.41f, 0.09f), new Vector3(0.04f, 0.30f, 0.55f));
                restRotation = pivotJoint.transform.localRotation;
                hopperSlide = new UndertowHopperSlide(pivotJoint.connectedBody, intakePivot.transform, mouth);
                if (!Application.isEditor && PlayerPrefs.HasKey(AngleKey))
                    angleOverride = Mathf.Clamp(PlayerPrefs.GetFloat(AngleKey), -150f, 150f);
                intakePivot.enabled = false;
                // Drive the hinge relative to its assembled rest pose. A Unity
                // local-space joint target uses the inverse of the desired rotation.
                pivotJoint.configuredInWorldSpace = false;
                pivotJoint.swapBodies = false;
                pivotJoint.rotationDriveMode = RotationDriveMode.XYAndZ;
                pivotJoint.targetAngularVelocity = Vector3.zero;
                var drive = pivotJoint.angularXDrive;
                drive.positionSpring = 150f;
                drive.positionDamper = 16f;
                drive.maximumForce = 90f;
                pivotJoint.angularXDrive = drive;
                // Keep the assembled joint frame as zero for shooting. Start
                // tucked around the hinge pin, even during the disabled period.
                var arm = pivotJoint.GetComponent<Rigidbody>();
                var pin = arm.transform.TransformPoint(pivotJoint.anchor);
                var tuck = Quaternion.AngleAxis(startingAngle, arm.transform.TransformDirection(pivotJoint.axis));
                arm.position = pin + tuck * (arm.position - pin);
                arm.rotation = tuck * arm.rotation;
                ApplyIntakeHeight();
            }
        }

        private void FixedUpdate()
        {
            hopperSlide?.Update();
            ApplyIntakeHeight();
            ApplyConveyorState();
            if (feedGate) feedGate.enabled = conveyorState != ConveyorState.Feed;
            if (intakeGate) intakeGate.enabled = intakeRollerState != IntakeRollerState.Reverse;
            AssistPickup();
        }

        private void OnDisable()
        {
            ClearPickup();
            if (outerRoller) outerRoller.enabled = true;
            if (feedGate) feedGate.enabled = true;
            if (intakeGate) intakeGate.enabled = true;
        }

        private BoxCollider AddHopperWall(Vector3 center, Vector3 size)
        {
            var wall = gameObject.AddComponent<BoxCollider>();
            wall.center = center;
            wall.size = size;
            wall.excludeLayers = ~(fuelMask | LayerMask.GetMask("GamePieceAlt"));
            return wall;
        }

        private void SetGatePassage(Rigidbody ball, bool allow)
        {
            if (!ball || !intakeGate) return;
            // InteractionRoller builds its core in Start, after some controllers.
            if (!rollerCore && mouth) rollerCore = mouth.Find("Wheel_InternalCore")?.GetComponent<Collider>();
            ball.GetComponentsInChildren(false, ballColliders);
            foreach (var col in ballColliders)
                if (col.attachedRigidbody == ball && !col.isTrigger)
                {
                    Physics.IgnoreCollision(intakeGate, col, allow);
                    if (rollerCore) Physics.IgnoreCollision(rollerCore, col, allow);
                }
        }

        private void ClearPickup()
        {
            foreach (var ball in lifting) SetGatePassage(ball, false);
            lifting.Clear();
        }

        private void AssistPickup()
        {
            // The roller-to-floor gap is smaller than a rigid fuel ball.
            // Use the guided motion alone to simulate compression during pickup.
            bool assisted = suctionReach > 0f && intakeRollerState == IntakeRollerState.Intake &&
                intakePosition == IntakePosition.Deployed && BaseGameManager.Instance &&
                BaseGameManager.Instance.RobotState == RobotState.Enabled;
            if (outerRoller) outerRoller.enabled = !assisted;
            if (!mouth || !pivotJoint.connectedBody || !assisted)
            {
                ClearPickup();
                return;
            }

            Vector3 tip = transform.InverseTransformPoint(mouth.position);
            if (tip.y > 0.23f || tip.z < 0.45f)
            {
                ClearPickup();
                return;
            }

            Vector3 center = new Vector3(0f, 0.10f, tip.z);
            int count = Physics.OverlapBoxNonAlloc(transform.TransformPoint(center),
                new Vector3(0.27f, 0.11f, suctionReach), nearby, transform.rotation,
                fuelMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; ++i)
            {
                var ball = nearby[i].attachedRigidbody;
                if (!ball || ball.isKinematic || !ball.CompareTag("Fuel") || lifting.Contains(ball)) continue;
                var p = transform.InverseTransformPoint(ball.position);
                if (Mathf.Abs(p.x) <= 0.25f && p.y < tip.y && p.z > 0.4f && p.z <= tip.z + suctionReach)
                {
                    SetGatePassage(ball, true);
                    lifting.Add(ball);
                }
            }

            for (int i = lifting.Count - 1; i >= 0; --i)
            {
                var ball = lifting[i];
                if (!ball || !ball.gameObject.activeInHierarchy || ball.isKinematic)
                {
                    SetGatePassage(ball, false);
                    lifting.RemoveAt(i);
                    continue;
                }
                Vector3 p = transform.InverseTransformPoint(ball.position);
                if (p.z < 0.22f || p.z > tip.z + suctionReach + 0.08f || Mathf.Abs(p.x) > 0.30f ||
                    p.y < -0.05f || p.y > 0.44f)
                {
                    SetGatePassage(ball, false);
                    lifting.RemoveAt(i);
                    continue;
                }
                // Stay on the floor until the ball passes under the outer roller.
                // The chassis front is at z=.395 and the fuel radius is .075 m.
                Vector3 goal;
                if (p.z > tip.z - 0.06f)
                    goal = new Vector3(p.x, 0.075f, 0.43f);
                else if (p.z > 0.41f && p.y < 0.41f)
                    goal = new Vector3(p.x, 0.435f, 0.472f);
                else
                    goal = new Vector3(p.x, 0.425f, 0.19f);
                var relative = Vector3.ClampMagnitude((goal - p) * 14f, suctionSpeed);
                var velocity = pivotJoint.connectedBody.GetPointVelocity(ball.position)
                    + transform.TransformDirection(relative) - Physics.gravity * Time.fixedDeltaTime;
                ball.AddForce(Vector3.ClampMagnitude(velocity - ball.velocity, 42f * Time.fixedDeltaTime),
                    ForceMode.VelocityChange);
            }
        }

        /// <summary>Sets one of Undertow's calibrated intake positions.</summary>
        public void SetIntakePosition(IntakePosition position)
        {
            intakePosition = position;
        }

        /// <summary>
        /// Moves the intake between retracted (0) and deployed (1). This supports
        /// calibration and future operator-controlled positioning without changing the script.
        /// </summary>
        public void SetIntakeHeight(float normalizedHeight)
        {
            _customHeight = Mathf.Lerp(retractedHeight, DeployedAngle, Mathf.Clamp01(normalizedHeight));
            intakePosition = IntakePosition.Custom;
        }

        public void SetConveyorState(ConveyorState state)
        {
            conveyorState = state;
        }

        public void SetIntakeRollerState(IntakeRollerState state)
        {
            intakeRollerState = state;
        }

        public void StopAllRollers()
        {
            intakeRollers?.Stop();
            hopperConveyor?.Stop();
            intakeRollerState = IntakeRollerState.Off;
            conveyorState = ConveyorState.Off;
        }

        public void TuneDeployment(float delta, bool reset)
        {
            angleOverride = reset ? (float?)null : Mathf.Clamp(DeployedAngle + delta, -150f, 150f);
            if (!Application.isEditor)
            {
                if (reset) PlayerPrefs.DeleteKey(AngleKey);
                else PlayerPrefs.SetFloat(AngleKey, DeployedAngle);
            }
            displayUntil = Time.unscaledTime + 4f;
        }

        // The editor can temporarily take control without writing a prefab override.
        private float? inspectorAngle;
        public float? InspectorAngle
        {
            get => inspectorAngle;
            set
            {
                if (!Application.isEditor) return;
                if (pivotJoint && value.HasValue != inspectorAngle.HasValue)
                {
                    // Reduce gravity-induced sag while measuring a pose.
                    var drive = pivotJoint.angularXDrive;
                    drive.positionSpring = value.HasValue ? 3000f : 150f;
                    drive.positionDamper = value.HasValue ? 80f : 16f;
                    pivotJoint.angularXDrive = drive;
                }
                inspectorAngle = value;
            }
        }

        public float ActualAngle
        {
            get
            {
                if (!pivotJoint) return 0f;
                var rotation = Quaternion.Inverse(restRotation) * pivotJoint.transform.localRotation;
                var axis = pivotJoint.axis.normalized;
                var reference = Vector3.Cross(axis, pivotJoint.secondaryAxis);
                return Vector3.SignedAngle(reference, rotation * reference, axis);
            }
        }

        private void OnGUI()
        {
            if (!pivotJoint || Time.unscaledTime >= displayUntil) return;
            GUI.Box(new Rect(16, 100, 330, 52),
                $"Undertow intake   Deployed {DeployedAngle:0.#}°   Actual {ActualAngle:0.#}°\n" +
                "[ / ] adjust     Backslash resets     Hold Shift to deploy");
        }

        private void ApplyIntakeHeight()
        {
            if (pivotJoint == null) return;

            // Include each preset and the assembled pose, even when tuning past zero.
            float min = Mathf.Min(Mathf.Min(startingAngle, retractedHeight), Mathf.Min(middleHeight, bumpHeight));
            float max = Mathf.Max(Mathf.Max(0f, retractedHeight), Mathf.Max(middleHeight, bumpHeight));
            if (Application.isEditor && InspectorAngle.HasValue)
            {
                min = Mathf.Min(min, InspectorAngle.Value);
                max = Mathf.Max(max, InspectorAngle.Value);
            }
            var low = pivotJoint.lowAngularXLimit;
            var high = pivotJoint.highAngularXLimit;
            // With swapBodies off, Unity limits the connected body relative
            // to the intake. Invert the interval just like targetRotation.
            float lower = -Mathf.Max(max, DeployedAngle) - 3f;
            float upper = -Mathf.Min(min, DeployedAngle) + 3f;
            if (Mathf.Abs(low.limit - lower) > 0.01f || Mathf.Abs(high.limit - upper) > 0.01f)
            {
                low.limit = lower;
                high.limit = upper;
                pivotJoint.lowAngularXLimit = low;
                pivotJoint.highAngularXLimit = high;
            }

            float stowed = hopperSlide.ClearedIntake ? retractedHeight : startingAngle;
            float target = intakePosition switch
            {
                IntakePosition.Retracted => stowed,
                IntakePosition.Shooting => retractedHeight,
                IntakePosition.Middle => middleHeight,
                IntakePosition.Deployed => DeployedAngle,
                IntakePosition.Bump => bumpHeight,
                IntakePosition.Custom => _customHeight,
                _ => retractedHeight
            };

            if (Application.isEditor && InspectorAngle.HasValue)
                target = InspectorAngle.Value;
            var manager = BaseGameManager.Instance;
            if (manager == null || manager.RobotState != RobotState.Enabled)
                target = stowed;

            pivotJoint.targetRotation = Quaternion.AngleAxis(-target, Vector3.right);
        }

        private void ApplyConveyorState()
        {
            if (hopperConveyor != null)
            {
                switch (conveyorState)
                {
                    case ConveyorState.Intake:
                        hopperConveyor.SetRpm(hopperIntakeRpm);
                        break;
                    case ConveyorState.Feed:
                        hopperConveyor.SetRpm(hopperFeedRpm);
                        break;
                    case ConveyorState.Reverse:
                        hopperConveyor.SetRpm(hopperReverseRpm);
                        break;
                    default:
                        hopperConveyor.Stop();
                        break;
                }
            }

            if (intakeRollers == null) return;

            switch (intakeRollerState)
            {
                case IntakeRollerState.Intake:
                    intakeRollers.SetRpm(intakeRollerRpm);
                    break;
                case IntakeRollerState.Reverse:
                    intakeRollers.SetRpm(intakeReverseRpm);
                    break;
                default:
                    intakeRollers.Stop();
                    break;
            }
        }
    }
}
