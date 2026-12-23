using System.Collections.Generic;
using RobotFramework.Components;
using UnityEngine;

namespace PiratePack.Rebuilt.Undertow
{
    /// <summary>
    /// Intake pivot, roller control and assisted fuel handling for both robots.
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
        [Tooltip("Intake lift speed while funneling fuel during shooting, in degrees per second.")]
        [SerializeField, Min(1f)] private float shootingLiftSpeed = 65f;
        private float? liftTarget;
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
        private enum PickupStage { UnderRoller, Lift, ThroughGate, Release }
        private struct Pickup
        {
            public Rigidbody ball;
            public PickupStage stage;
            public float started;
        }
        private readonly List<Pickup> activePickups = new();
        private int fuelMask;
        private Transform mouth;
        private InteractionRoller outerRoller;
        // Robot-local face of the gate used by the editor preload layout.
        public const float FeedGateFace = -0.20f;
        public const float NetGateFace = 0.012f;
        private BoxCollider intakeGate, feedGate, shelf, rearGuard;
        private readonly Collider[] contents = new Collider[80];
        private readonly List<(Rigidbody ball, SphereCollider sphere, float radius)> compressed = new();
        private float pressure;
        internal float HopperFront => hopperSlide == null ? 0.325f : Mathf.Max(0.325f, hopperSlide.FrontPosition - 0.10f);
        private Collider rollerCore;
        private float liftStart;
        private readonly List<Collider> ballColliders = new();

        [Header("Hopper conveyor")]
        [SerializeField] private RollerGroup hopperConveyor;
        [Tooltip("Low forward speed used to retain game pieces while intaking. The Java reference currently uses zero output.")]
        [SerializeField] private float hopperIntakeRpm = 100f;
        [SerializeField, Range(0f, 0.12f)] private float maxCompression = 0.02f;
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
        [SerializeField] private string robotName = "Undertow";
        private string AngleKey => $"PiratePack.{robotName}.DeployedAngle";
        private float DeployedAngle => angleOverride ?? deployedHeight;

        private void Start()
        {
            if (intakePivot != null)
            {
                pivotJoint = intakePivot.GetComponent<ConfigurableJoint>();
                mouth = intakePivot.transform.Find("Fuel Roller 1");
                if (mouth) outerRoller = mouth.GetComponent<InteractionRoller>();
                fuelMask = LayerMask.GetMask("GamePiece1");
                // Meet a rolling ball below its equator, before it can wedge
                // under the bumper. Keep normal chassis clearance over field bumps.
                var chassis = pivotJoint.connectedBody;
                var bumper = GetComponent<BoxCollider>();
                // Begin lifting before the ball hits the bumper, even when
                // the deployed roller swings back toward the chassis.
                liftStart = bumper.center.z + bumper.size.z * 0.5f + 0.09f;
                var centerOfMass = chassis.centerOfMass;
                // Allow for a pitched approach off the bump. Only fuel sees
                // this extension below the wheel plane, never carpet or robots.
                var skirt = AddHopperWall(new Vector3(bumper.center.x, 0f, bumper.center.z),
                    new Vector3(bumper.size.x + 0.008f, 0.244f, bumper.size.z + 0.008f));
                if (!fuelGlide)
                    fuelGlide = new PhysicMaterial("Undertow fuel glide")
                    {
                        dynamicFriction = 0f, staticFriction = 0f, bounciness = 0f,
                        frictionCombine = PhysicMaterialCombine.Minimum,
                        bounceCombine = PhysicMaterialCombine.Minimum
                    };
                skirt.sharedMaterial = fuelGlide;
                chassis.centerOfMass = centerOfMass;
                foreach (var wheel in GetComponentsInChildren<WheelCollider>())
                    wheel.excludeLayers |= fuelMask | LayerMask.GetMask("GamePieceAlt");
                // The CAD hopper has no collision surfaces above the chassis.
                // Overlap the chassis floor and corners. Incoming balls alone
                // pass through the front gate while the rollers guide them in.
                intakeGate = AddHopperWall(new Vector3(0f, 0.46f, 0.345f), new Vector3(0.72f, 0.40f, 0.035f));
                shelf = AddHopperWall(new Vector3(0f, 0.265f, 0.38f), new Vector3(0.65f, 0.02f, 0.01f));
                shelf.sharedMaterial = fuelGlide;
                // Undertow's indexer occupies the space behind the net. Seal the
                // full stack, overlapping the rear binding and both side walls.
                // Only a ball captured by a free cannon may travel under this wall.
                if (transform.Find("Hopper Net"))
                {
                    const float rear = -0.18f, lip = 0.055f;
                    feedGate = AddHopperWall(new Vector3(0f, 0.445f, NetGateFace - 0.025f),
                        new Vector3(0.68f, 0.39f, 0.05f));
                    feedGate.sharedMaterial = fuelGlide;
                    AddHopperWall(new Vector3(0f, 0.615f, (rear + lip) / 2f),
                        new Vector3(0.68f, 0.05f, lip - rear));
                }
                else
                {
                    feedGate = AddHopperWall(new Vector3(0f, 0.41f, FeedGateFace - 0.02f),
                        new Vector3(0.72f, 0.30f, 0.04f));
                    rearGuard = AddHopperWall(new Vector3(0f, 0.62f, -0.12f), new Vector3(0.68f, 0.28f, 0.12f));
                }
                foreach (float x in new[] { -0.321f, 0.321f })
                    AddHopperWall(new Vector3(x, 0.46f, 0.195f), new Vector3(0.04f, 0.40f, 0.87f));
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
            if (intakeGate) UpdatePacking();
            ApplyIntakeHeight();
            ApplyConveyorState();
            if (feedGate) feedGate.enabled = hopperSlide.Net != null || conveyorState != ConveyorState.Feed;
            if (intakeGate) intakeGate.enabled = intakeRollerState != IntakeRollerState.Reverse;
            AssistPickup();
        }

        private void OnDestroy() => hopperSlide?.Net?.Dispose();

        private void OnDisable()
        {
            for (int i = compressed.Count - 1; i >= 0; i--) Restore(i);
            ClearPickup();
            if (outerRoller) outerRoller.enabled = true;
            if (feedGate) feedGate.enabled = true;
            if (intakeGate) intakeGate.enabled = true;
        }

        private void Restore(int index)
        {
            var entry = compressed[index];
            if (entry.sphere) entry.sphere.radius = entry.radius;
            compressed.RemoveAt(index);
        }

        internal void ReleaseCompression(Rigidbody ball)
        {
            for (int i = compressed.Count - 1; i >= 0; i--)
                if (compressed[i].ball == ball) Restore(i);
        }

        private bool Inside(Rigidbody ball)
        {
            if (!ball || ball.isKinematic || !ball.gameObject.activeInHierarchy) return false;
            var p = transform.InverseTransformPoint(ball.position);
            return Mathf.Abs(p.x) < 0.32f && p.y > 0.32f && p.y < 0.65f &&
                   p.z > -0.14f && p.z < HopperFront;
        }

        private void UpdatePacking()
        {
            float front = HopperFront;
            intakeGate.center = new Vector3(0f, 0.46f, front + 0.0175f);
            float length = Mathf.Max(0.01f, front - 0.38f);
            shelf.center = new Vector3(0f, 0.265f, 0.38f + length * 0.5f);
            shelf.size = new Vector3(0.65f, 0.02f, length);

            int hits = Physics.OverlapBoxNonAlloc(transform.TransformPoint(0f, 0.48f, 0.23f),
                new Vector3(0.32f, 0.17f, 0.37f), contents, transform.rotation, fuelMask, QueryTriggerInteraction.Ignore);
            int held = 0;
            for (int i = 0; i < hits; i++)
            {
                var ball = contents[i].attachedRigidbody;
                if (!Inside(ball) || !ball.CompareTag("Fuel")) continue;
                held++;
                if (hopperSlide.Net != null && ball.detectCollisions)
                {
                    float radius = 0.075f * (1f - maxCompression * pressure);
                    hopperSlide.Net.Press(transform.InverseTransformPoint(ball.position), radius);
                }
                if (conveyorState == ConveyorState.Intake)
                {
                    float speed = Vector3.Dot(ball.velocity - pivotJoint.connectedBody.GetPointVelocity(ball.position), transform.forward);
                    DriveFuel(ball, -transform.forward * Mathf.Clamp(speed + 0.45f, 0f, 5f * Time.fixedDeltaTime));
                }
                else if (Ejecting && ball.detectCollisions)
                {
                    float speed = Vector3.Dot(ball.velocity - pivotJoint.connectedBody.GetPointVelocity(ball.position), transform.forward);
                    DriveFuel(ball, transform.forward * Mathf.Clamp(0.7f - speed, 0f, 8f * Time.fixedDeltaTime));
                }
                if (pressure == 0f) continue;
                bool tracked = false;
                foreach (var entry in compressed)
                    if (entry.ball == ball) { tracked = true; break; }
                if (tracked) continue;
                ball.GetComponentsInChildren(false, ballColliders);
                foreach (var col in ballColliders)
                    if (col is SphereCollider sphere && !col.isTrigger && col.attachedRigidbody == ball)
                        compressed.Add((ball, sphere, sphere.radius));
            }
            // Approximate foam compliance under load. Keep both contact layers
            // proportional and return field fuel to its original size on exit.
            pressure = Mathf.MoveTowards(pressure, Mathf.InverseLerp(16f, 38f, held), 2f * Time.fixedDeltaTime);
            hopperSlide.Net?.Settle();
            for (int i = compressed.Count - 1; i >= 0; i--)
            {
                var entry = compressed[i];
                if (!entry.sphere || !Inside(entry.ball) || pressure == 0f) Restore(i);
                else
                {
                    float radius = entry.radius * (1f - maxCompression * pressure);
                    if (entry.sphere.radius != radius) entry.sphere.radius = radius;
                }
            }
        }

        // Rollers exchange momentum with the chassis. Without the reaction
        // impulse, a stalled lift pushes the entire robot up through the net.
        private void DriveFuel(Rigidbody ball, Vector3 deltaVelocity)
        {
            Vector3 impulse = ball.mass * deltaVelocity;
            ball.AddForce(impulse, ForceMode.Impulse);
            pivotJoint.connectedBody.AddForceAtPosition(-impulse, ball.worldCenterOfMass, ForceMode.Impulse);
        }

        private static PhysicMaterial fuelGlide;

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
            if (!rollerCore && mouth) rollerCore = mouth.Find("Wheel_InternalCore")?.GetComponent<Collider>();
            ball.GetComponentsInChildren(false, ballColliders);
            foreach (var col in ballColliders)
                if (col.attachedRigidbody == ball && !col.isTrigger)
                {
                    Physics.IgnoreCollision(intakeGate, col, allow);
                    Physics.IgnoreCollision(shelf, col, allow);
                    if (rollerCore) Physics.IgnoreCollision(rollerCore, col, allow);
                    // The back row has to rise over the indexer roller to leave.
                    if (rearGuard && (!allow || Ejecting)) Physics.IgnoreCollision(rearGuard, col, allow);
                }
        }

        private void ClearPickup()
        {
            foreach (var item in activePickups) SetGatePassage(item.ball, false);
            activePickups.Clear();
        }

        private bool Ejecting => intakeRollerState == IntakeRollerState.Reverse &&
            intakePosition == IntakePosition.Deployed && RobotControls.RobotEnabled;

        // Start the front-most free ball toward the opening, one per lane at a time.
        private void QueueOuttake()
        {
            int hits = Physics.OverlapBoxNonAlloc(transform.TransformPoint(0f, 0.42f, 0.23f),
                new Vector3(0.32f, 0.16f, 0.41f), contents, transform.rotation, fuelMask, QueryTriggerInteraction.Ignore);
            Rigidbody next = null;
            float front = float.NegativeInfinity;
            for (int i = 0; i < hits; i++)
            {
                var ball = contents[i].attachedRigidbody;
                if (!ball || ball.isKinematic || !ball.detectCollisions || !ball.CompareTag("Fuel")) continue;
                var p = transform.InverseTransformPoint(ball.position);
                if (p.z <= front || p.z > hopperSlide.FrontPosition || p.y < 0.26f || p.y > 0.50f ||
                    Mathf.Abs(p.x) > 0.31f) continue;
                bool busy = false;
                foreach (var item in activePickups)
                {
                    if (!item.ball) continue;
                    var other = transform.InverseTransformPoint(item.ball.position);
                    if (item.ball == ball || (other.y > 0.20f && Mathf.Abs(other.x - p.x) < 0.15f)) { busy = true; break; }
                }
                if (busy) continue;
                next = ball;
                front = p.z;
            }
            if (!next) return;
            SetGatePassage(next, true);
            activePickups.Add(new Pickup { ball = next, stage = PickupStage.Release, started = Time.fixedTime });
        }

        private static Vector3 OuttakeGoal(Vector3 p, float x, float tip)
        {
            // Drop through the gap between the bumper and the front plate,
            // then leave along the floor under the plate and the roller.
            if (p.y > 0.12f) return new Vector3(x, p.z < 0.495f ? 0.44f : 0.075f, 0.52f);
            return new Vector3(x, 0.075f, tip + 0.35f);
        }

        private void AssistPickup()
        {
            // The roller-to-floor gap is smaller than a rigid fuel ball.
            // Use the guided motion alone to simulate compression during pickup.
            bool robotEnabled = RobotControls.RobotEnabled;
            bool assisted = suctionReach > 0f && intakeRollerState == IntakeRollerState.Intake &&
                intakePosition == IntakePosition.Deployed && robotEnabled;
            if (outerRoller) outerRoller.enabled = !assisted && activePickups.Count == 0;
            bool ejecting = Ejecting;
            if (!mouth || !pivotJoint.connectedBody || !robotEnabled ||
                (intakeRollerState == IntakeRollerState.Reverse && !ejecting))
            {
                ClearPickup();
                return;
            }

            Vector3 tip = transform.InverseTransformPoint(mouth.position);
            bool accepting = assisted && tip.y <= 0.27f && tip.z >= 0.45f;
            // Wait until the intake is down and has pushed the hopper open.
            if (ejecting && tip.y <= 0.27f && hopperSlide.FrontPosition > 0.60f) QueueOuttake();
            if (!accepting && activePickups.Count == 0) return;

            var chassis = pivotJoint.connectedBody;
            float approach = Mathf.Max(0f, Vector3.Dot(chassis.velocity, transform.forward));
            float reach = suctionReach + Mathf.Min(0.09f, approach * 0.022f);
            Vector3 center = new Vector3(0f, 0.10f, tip.z);
            int count = accepting ? Physics.OverlapBoxNonAlloc(transform.TransformPoint(center),
                new Vector3(0.27f, 0.13f, reach + 0.035f), nearby, transform.rotation,
                fuelMask, QueryTriggerInteraction.Ignore) : 0;
            for (int i = 0; i < count; ++i)
            {
                var ball = nearby[i].attachedRigidbody;
                if (!ball || ball.isKinematic || !ball.CompareTag("Fuel")) continue;
                var p = transform.InverseTransformPoint(ball.position);
                if (Mathf.Abs(p.x) <= 0.25f && p.y < 0.18f && p.z > 0.4f && p.z <= tip.z + reach)
                {
                    bool busy = false;
                    foreach (var item in activePickups)
                    {
                        if (!item.ball) continue;
                        var other = transform.InverseTransformPoint(item.ball.position);
                        if (item.ball == ball || (other.y < 0.22f && other.z < p.z && other.z > 0.37f &&
                            Mathf.Abs(other.x - p.x) < 0.14f)) { busy = true; break; }
                    }
                    if (busy) continue;
                    SetGatePassage(ball, true);
                    activePickups.Add(new Pickup { ball = ball, started = Time.fixedTime });
                }
            }

            for (int i = activePickups.Count - 1; i >= 0; --i)
            {
                var item = activePickups[i];
                var ball = item.ball;
                if (!ball || !ball.gameObject.activeInHierarchy || ball.isKinematic)
                {
                    SetGatePassage(ball, false);
                    activePickups.RemoveAt(i);
                    continue;
                }
                Vector3 p = transform.InverseTransformPoint(ball.position);
                float age = Time.fixedTime - item.started;
                float exit = ejecting ? tip.z + 0.15f : 0.59f;
                if ((p.z < 0.235f && !ejecting) || p.z > Mathf.Max(0.78f, tip.z + reach + 0.02f) || Mathf.Abs(p.x) > 0.31f ||
                    p.y < -0.05f || p.y > 0.54f || age > 1.65f ||
                    (item.stage == PickupStage.Release && p.z > exit))
                {
                    // Leave rolling away, so floor friction does not pull the ball back.
                    if (ejecting && p.z > exit)
                        ball.angularVelocity = Vector3.Cross(Vector3.up, ball.velocity) / 0.075f;
                    SetGatePassage(ball, false);
                    activePickups.RemoveAt(i);
                    continue;
                }
                // Advance once per stage. A bounce off a neighbour must not
                // drive an already rising ball back down against the bumper.
                if (item.stage == PickupStage.UnderRoller && p.z <= Mathf.Max(liftStart, tip.z - 0.055f))
                    item.stage = PickupStage.Lift;
                if (item.stage == PickupStage.Lift && p.y >= 0.36f)
                {
                    SetGatePassage(ball, false);
                    item.stage = PickupStage.ThroughGate;
                }
                if (item.stage == PickupStage.ThroughGate && age > 1.1f)
                {
                    activePickups.RemoveAt(i);
                    continue;
                }
                // Finish a committed transfer on release. Back out an uncommitted
                // ball or a stalled pickup instead of pinning it against the gate.
                if ((!accepting && item.stage == PickupStage.UnderRoller) ||
                    (age > 1.1f && p.z > 0.325f)) item.stage = PickupStage.Release;
                if (ejecting) item.stage = PickupStage.Release;
                activePickups[i] = item;
                float x = Mathf.Clamp(p.x, -0.235f, 0.235f);
                Vector3 goal = item.stage switch
                {
                    PickupStage.UnderRoller => new Vector3(x, 0.075f, 0.43f),
                    PickupStage.Lift => new Vector3(x, 0.435f, 0.46f),
                    PickupStage.ThroughGate => new Vector3(x, 0.415f, 0.19f),
                    _ when ejecting => OuttakeGoal(p, x, tip.z),
                    _ => new Vector3(x, p.z < 0.46f ? 0.41f : 0.075f, 0.72f)
                };
                // Match chassis speed before reaching the bumper, then ease
                // back to the lower transfer speed inside the hopper.
                bool entering = item.stage == PickupStage.UnderRoller || item.stage == PickupStage.Lift;
                float limit = entering ? suctionSpeed * 2.1f + approach * 0.45f : suctionSpeed * 1.45f;
                var relative = Vector3.ClampMagnitude((goal - p) * (entering ? 32f : 18f), limit);
                var velocity = pivotJoint.connectedBody.GetPointVelocity(ball.position)
                    + transform.TransformDirection(relative) - Physics.gravity * Time.fixedDeltaTime;
                float acceleration = entering ? 85f + 28f * approach : 42f;
                DriveFuel(ball, Vector3.ClampMagnitude(velocity - ball.velocity, acceleration * Time.fixedDeltaTime));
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
                $"{robotName} intake   Deployed {DeployedAngle:0.#}Â°   Actual {ActualAngle:0.#}Â°\n" +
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
            bool robotEnabled = RobotControls.RobotEnabled;
            if (!robotEnabled)
                target = stowed;

            // Continue the controlled lift on release, but allow deploy and manual override immediately.
            bool raisingIntake = intakePosition == IntakePosition.Shooting ||
                           (liftTarget.HasValue && intakePosition == IntakePosition.Retracted);
            if (raisingIntake && robotEnabled &&
                !(Application.isEditor && InspectorAngle.HasValue))
            {
                float goal = target;
                target = Mathf.MoveTowards(liftTarget ?? ActualAngle, goal, shootingLiftSpeed * Time.fixedDeltaTime);
                liftTarget = target;
                if (target == goal && intakePosition == IntakePosition.Retracted) liftTarget = null;
            }
            else liftTarget = null;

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
