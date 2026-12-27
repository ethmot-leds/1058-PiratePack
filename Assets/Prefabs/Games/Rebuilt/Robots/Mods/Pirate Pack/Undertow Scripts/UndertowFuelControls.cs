using Games.Rebuilt.Robots;
using RobotFramework.Components;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.InputSystem;
using static PiratePack.Rebuilt.Undertow.UndertowIntakeHopperController;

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
        [SerializeField] private bool forwardShot;
        [SerializeField, Min(1f)] private float maxShotRpm = 5500f;
        [SerializeField, Min(0.1f)] private float speedPerThousandRpm = 2.5f;
        [SerializeField, Min(0.1f)] private float arcClearance = 0.85f;
        [Tooltip("Minimum seconds between shots from the same cannon.")]
        [SerializeField, Min(0.05f)] private float shotInterval = 0.16f;
        [SerializeField] private float passRpm = 4800f;
        [SerializeField] private float passHoodAngle = 33f;
        [SerializeField, Min(0f)] private float spinUpSeconds = 0.25f;
        [Tooltip("Seconds of continuous shooting before the intake pivots up to funnel fuel.")]
        [SerializeField, Min(0f)] private float shootingLiftDelay;
        [SerializeField, Min(1f)] private float hoodDegreesPerSecond = 120f;
        [Tooltip("Degrees below the fully raised CAD pose when idle. Visual only.")]
        [SerializeField, Range(0f, 35f)] private float hoodIdleDrop = 18f;
        [Tooltip("Shot angle from vertical that raises the hood to its CAD pose.")]
        [SerializeField, Range(1f, 70f)] private float hoodFullRaiseAngle = 40f;
        [Header("Mechanism sounds")]
        [SerializeField] private AudioClip intakeClip, flywheelClip, shotClip;
        private AudioSource intakeAudio, flywheelAudio, shotAudio;
        private float nextShotSound;

        private RebuiltRobotBase rebuilt;
        private PlayerInput input;
        private Quaternion homeHoodRotation;
        private Vector3 homeHood, hoodPivot;
        private float hoodAngle;
        private float spinTime;
        private float shootingTime;
        private bool intakeDeployed;
        private UndertowDriveController drive;
        private readonly Collider[] fuel = new Collider[80];
        private int fuelMask;
        private const int LaneCount = 4;
        private readonly float[] laneX = new float[LaneCount];
        private readonly float[] nextShot = new float[LaneCount];
        private readonly Rigidbody[] queued = new Rigidbody[LaneCount];
        private readonly float[] nearest = new float[LaneCount];
        private struct Transfer
        {
            public Rigidbody ball;
            public Vector3 start, target;
            public float elapsed, speed, tilt;
            public bool aimed, zonePass;
        }
        private readonly Transfer[] transfers = new Transfer[LaneCount];
        private Rigidbody chassis;
        private float practiceZoneEdge;

        private void Awake()
        {
            rebuilt = GetComponent<RebuiltRobotBase>();
            drive = GetComponent<UndertowDriveController>();
            input = GetComponent<PlayerInput>();
            AttachHoodHardware();
            homeHoodRotation = Quaternion.Inverse(transform.rotation) * hood.rotation;
            homeHood = transform.InverseTransformPoint(hood.position);
            chassis = GetComponent<Rigidbody>();
            if (!rebuilt)
            {
                // Mirror RebuiltRobotBase.InAllianceZone for the blue practice chassis.
                var extents = GetComponent<BoxCollider>().bounds.extents;
                practiceZoneEdge = 4.25f - new Vector2(extents.x, extents.y).magnitude;
            }
            fuelMask = LayerMask.GetMask("GamePiece1");
            for (int i = 0; i < LaneCount; i++)
            {
                var wheel = (InteractionRoller)cannon.GetRoller(i).Value;
                var center = transform.InverseTransformPoint(wheel.transform.position);
                laneX[i] = center.x;
                hoodPivot += center / LaneCount;
            }
            System.Array.Sort(laneX);
            PoseHood();
            var mixer = Resources.Load<AudioMixer>("MainAudioMixer");
            var groups = mixer ? mixer.FindMatchingGroups("RobotSounds") : null;
            var group = groups != null && groups.Length > 0 ? groups[0] : null;
            intakeAudio = CreateSound(intakeClip, group, true);
            flywheelAudio = CreateSound(flywheelClip, group, true);
            shotAudio = CreateSound(shotClip, group, false);
        }

        private AudioSource CreateSound(AudioClip clip, AudioMixerGroup group, bool loop)
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.outputAudioMixerGroup = group;
            source.spatialBlend = 0.4f;
            source.loop = loop;
            source.volume = loop ? 0f : 0.48f;
            source.clip = clip;
            return source;
        }

        private static void SetMotorSound(AudioSource source, float volume, float pitch)
        {
            if (!source.clip) return;
            source.volume = Mathf.MoveTowards(source.volume, volume, 2.5f * Time.fixedDeltaTime);
            source.pitch = Mathf.MoveTowards(source.pitch, pitch, 2f * Time.fixedDeltaTime);
            if (source.volume > 0f && !source.isPlaying) source.Play();
            else if (source.volume == 0f && source.isPlaying) source.Stop();
        }

        private void AttachHoodHardware()
        {
            // The exported moving panels already define the aiming reference.
            // Keep their pivot intact when attaching the rest of the CAD assembly.
            var assembly = hood.parent.Find(forwardShot ? "Hood Assy <1>" : "V4Hood <1>");
            if (!assembly) return;
            if (forwardShot)
            {
                // V3 groups the complete swinging frame, including its fasteners.
                assembly.SetParent(hood, true);
                return;
            }

            // V4 also groups the stationary motor, pinions and gearbox here.
            foreach (var mesh in assembly.GetComponentsInChildren<MeshRenderer>(true))
            {
                string part = mesh.name;
                if (part.StartsWith("Hood Side Plate", System.StringComparison.Ordinal) ||
                    part.StartsWith("IntergradedHoodGear", System.StringComparison.Ordinal) ||
                    part.StartsWith("Tube ", System.StringComparison.Ordinal))
                    mesh.transform.SetParent(hood, true);
            }
        }

        private void PoseHood()
        {
            // CAD is the upper stop. Map the launch angle to the shorter
            // mechanical travel without changing the shot direction or origin.
            float drop = Mathf.Lerp(hoodIdleDrop, 0f, hoodAngle / hoodFullRaiseAngle);
            var swing = Quaternion.AngleAxis(forwardShot ? -drop : drop, Vector3.right);
            hood.SetPositionAndRotation(transform.TransformPoint(hoodPivot + swing * (homeHood - hoodPivot)),
                transform.rotation * swing * homeHoodRotation);
        }

        private bool CanControl => RobotControls.RobotEnabled && input && input.inputIsActive;

        private void Update()
        {
            if (!CanControl) return;
            var keyboard = RobotControls.PairedKeyboard(input);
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
            bool running = CanControl;
            var keyboard = running ? RobotControls.PairedKeyboard(input) : null;
            bool collecting = running && (Pressed("Intake") || (rebuilt != null && rebuilt.IntakeAction) ||
                                           (keyboard != null && keyboard.shiftKey.isPressed));
            bool passing = running && (Pressed("AutoPass") || (keyboard != null && keyboard.eKey.isPressed));
            bool shooting = running && (Pressed("ManualShoot") || Pressed("AutoShoot") ||
                                       (keyboard != null && (keyboard.qKey.isPressed || keyboard.kKey.isPressed)));
            bool reverse = running && (Pressed("RobotSpecial1") || Pressed("DpadR") ||
                                       (keyboard != null && (keyboard.vKey.isPressed || keyboard.xKey.isPressed)));
            bool stow = running && (Pressed("Stow") || (keyboard != null && keyboard.zKey.isPressed));
            bool firing = (shooting || passing) && !reverse && !stow;
            bool outsideAlliance = shooting && (rebuilt ? !rebuilt.InAllianceZone() :
                transform.localPosition.x <= practiceZoneEdge);
            // A shot from outside the alliance zone is a feed, the same as the pass button.
            drive.Firing = !firing ? UndertowDriveController.Shot.None
                : passing && !shooting || outsideAlliance ? UndertowDriveController.Shot.Feed
                : UndertowDriveController.Shot.Score;
            bool aligned = drive.RequestShot(shooting && firing, outsideAlliance, out var target, out bool zonePass);
            passing &= !shooting;

            // Shift controls roller power directly, but the pivot holds its last command.
            // While shooting, it also waits before lifting. A shorter burst leaves it in place.
            bool shootingNow = shooting && firing;
            // Holding intake while moving keeps it down and collecting, even while shooting.
            bool keepDown = running && !stow && RobotControls.HoldingIntakeOnTheMove(input);
            bool lifting = shootingNow && !keepDown && shootingTime >= shootingLiftDelay;
            shootingTime = shootingNow ? shootingTime + Time.fixedDeltaTime : 0f;
            if (!running || stow || lifting)
                intakeDeployed = false;
            else if (keepDown || ((collecting || reverse) && !shootingNow))
                intakeDeployed = true; // Outtake also needs the intake down and the hopper open.
            collecting &= intakeDeployed && (keepDown || !shootingNow);

            var exit = GetShotExit();
            var shot = UpdateShooter(exit, target, zonePass, passing, aligned, firing);
            ApplyRollers(collecting, reverse, lifting && shot.firing, shot.feeding);
            cannon.SetRpm(reverse ? -1200f : shot.firing ? shot.rpm : 0f);
            AdvanceTransfers(exit, running);
            if (shot.feeding) FeedAimedShot(exit, shot.rpm, !passing, target, zonePass);
        }

        private Vector3 GetShotExit()
        {
            // Plan from the end of the guide, where the ball clears the hood.
            var exit = transform.TransformPoint(homeHood) + transform.up * 0.10f + transform.forward * (forwardShot ? 0.105f : -0.19f);
            return exit - transform.right * Vector3.Dot(exit - transform.position, transform.right);
        }

        private (bool firing, bool feeding, float rpm) UpdateShooter(
            Vector3 exit, Vector3 target, bool zonePass, bool passing, bool aligned, bool firing)
        {
            float rpm = 0f;
            float targetHood = 0f;
            if (firing && passing)
            {
                rpm = passRpm;
                targetHood = passHoodAngle;
            }
            else if (firing && !PlanShot(exit, target, zonePass, out rpm, out targetHood))
            {
                firing = false;
                targetHood = 0f;
            }
            spinTime = firing ? spinTime + Time.fixedDeltaTime : 0f;
            hoodAngle = Mathf.MoveTowards(hoodAngle, targetHood, hoodDegreesPerSecond * Time.fixedDeltaTime);
            PoseHood();
            SetMotorSound(flywheelAudio, firing ? 0.21f : 0f, firing ? 0.75f + 0.55f * rpm / maxShotRpm : 0.65f);
            bool feeding = firing && (passing || aligned) && spinTime >= spinUpSeconds &&
                           Mathf.Abs(hoodAngle - targetHood) < 1f;
            return (firing, feeding, rpm);
        }

        private void ApplyRollers(bool collecting, bool reverse, bool lifting, bool feeding)
        {
            SetMotorSound(intakeAudio, collecting || reverse ? 0.26f : 0f, reverse ? 0.85f : 1f);
            intake.SetIntakePosition(lifting
                ? IntakePosition.Shooting
                : intakeDeployed
                ? IntakePosition.Deployed
                : IntakePosition.Retracted);
            intake.SetIntakeRollerState(reverse ? IntakeRollerState.Reverse
                : collecting ? IntakeRollerState.Intake
                : IntakeRollerState.Off);
            intake.SetConveyorState(reverse ? ConveyorState.Reverse
                : collecting && !feeding ? ConveyorState.Intake
                : ConveyorState.Off);
            indexer.SetRpm(reverse ? -indexerRpm : feeding ? indexerRpm : 0f);
        }

        private bool PlanShot(Vector3 exit, Vector3 target, bool zonePass, out float rpm, out float angle)
        {
            rpm = angle = 0f;
            float gravity = -Physics.gravity.y;
            if (target == Vector3.zero) return false;
            // Pass markers sit at hub height. Keep that arc but land the ball at
            // the marker's ground position instead of carrying past the zone.
            float apex = target.y + arcClearance;
            if (zonePass) target.y = transform.position.y + 0.075f;
            var delta = target - exit;
            float rise = apex - exit.y;
            float drop = apex - target.y;
            if (gravity <= 0f || rise <= 0f || drop <= 0f) return false;
            float up = Mathf.Sqrt(2f * gravity * rise);
            float time = up / gravity + Mathf.Sqrt(2f * drop / gravity);
            delta.y = 0f;
            float horizontal = delta.magnitude / time;
            // PhysX integrates gravity before advancing the position.
            up += gravity * Time.fixedDeltaTime * 0.5f;
            angle = Mathf.Atan2(horizontal, up) * Mathf.Rad2Deg;
            rpm = new Vector2(horizontal, up).magnitude * 1000f / speedPerThousandRpm;
            return rpm <= maxShotRpm && angle < 70f;
        }

        private void QueueFuelByLane()
        {
            // Keep the rear gate closed and meter the bottom row into the hood.
            int count = Physics.OverlapBoxNonAlloc(transform.TransformPoint(0f, 0.365f, 0.22f),
                new Vector3(0.28f, 0.05f, 0.36f), fuel, transform.rotation, fuelMask,
                QueryTriggerInteraction.Ignore);
            for (int lane = 0; lane < LaneCount; lane++)
            {
                queued[lane] = null;
                nearest[lane] = forwardShot ? 0.05f : 0.135f;
            }
            for (int i = 0; i < count; i++)
            {
                var ball = fuel[i].attachedRigidbody;
                if (!ball || ball.isKinematic || !ball.detectCollisions || !ball.CompareTag("Fuel")) continue;
                var local = transform.InverseTransformPoint(ball.position);
                if (Mathf.Abs(local.x) > 0.28f || local.z < -0.14f || local.z > intake.HopperFront ||
                    local.y < 0.29f || local.y > 0.46f) continue;
                if (!forwardShot && (local.z < NetGateFace || local.y > 0.405f)) continue;
                int lane = 0;
                while (lane + 1 < LaneCount && local.x > (laneX[lane] + laneX[lane + 1]) * 0.5f)
                    lane++;
                if (local.z < nearest[lane])
                {
                    queued[lane] = ball;
                    nearest[lane] = local.z;
                }
                float speed = Vector3.Dot(ball.velocity - chassis.GetPointVelocity(ball.position), transform.forward);
                ball.AddForce(-transform.forward * Mathf.Clamp(speed + 1f, 0f, 18f * Time.fixedDeltaTime),
                    ForceMode.VelocityChange);
            }
        }

        private Vector3 LaunchDirection(float tilt)
        {
            var heading = Vector3.ProjectOnPlane(forwardShot ? transform.forward : -transform.forward, Vector3.up).normalized;
            return Vector3.up * Mathf.Cos(tilt) + heading * Mathf.Sin(tilt);
        }

        private void FeedAimedShot(Vector3 exit, float rpm, bool aimed, Vector3 target, bool zonePass)
        {
            QueueFuelByLane();
            float tilt = hoodAngle * Mathf.Deg2Rad;
            var direction = LaunchDirection(tilt);
            // Parallel lanes preserve the CAD spread. A blocked exit only stops its own lane.
            for (int lane = 0; lane < LaneCount; lane++)
            {
                var ball = queued[lane];
                if (!ball || transfers[lane].ball || Time.fixedTime < nextShot[lane]) continue;
                var origin = exit + transform.right * laneX[lane];
                if (Physics.CheckCapsule(origin, origin + direction * 0.25f, 0.08f, fuelMask,
                    QueryTriggerInteraction.Ignore)) continue;
                intake.ReleaseCompression(ball);
                // Only the metered ball passes through the solid hopper guard.
                // Its rigidbody travels through the lane over many physics steps.
                transfers[lane] = new Transfer {
                    ball = ball, start = transform.InverseTransformPoint(ball.position),
                    speed = rpm * speedPerThousandRpm / 1000f, tilt = tilt,
                    aimed = aimed, target = target, zonePass = zonePass
                };
                ball.detectCollisions = false;
                nextShot[lane] = Time.fixedTime + shotInterval;
            }
        }

        private void AdvanceTransfers(Vector3 exit, bool running)
        {
            float feedTime = forwardShot ? 0.085f : 0.105f;
            const float riseTime = 0.065f;
            // Use the same rounded endpoint for clamping and release on Mono.
            float duration = forwardShot ? 0.15f : 0.17f;
            for (int lane = 0; lane < LaneCount; lane++)
            {
                ref var shot = ref transfers[lane];
                var ball = shot.ball;
                if (!ball) continue;
                if (!running || ball.isKinematic || !ball.gameObject.activeInHierarchy ||
                    (ball.position - transform.position).sqrMagnitude > 1f ||
                    shot.elapsed >= duration)
                {
                    ball.detectCollisions = true;
                    if (!ball.isKinematic && ball.gameObject.activeInHierarchy &&
                        (ball.position - transform.position).sqrMagnitude <= 1f)
                    {
                        ball.velocity = running ? ReleaseVelocity(shot, exit) : Vector3.zero;
                        // Four simultaneous exits share one transient to avoid clipping.
                        if (running && shotClip && Time.fixedTime >= nextShotSound)
                        {
                            shotAudio.PlayOneShot(shotClip);
                            nextShotSound = Time.fixedTime + 0.05f;
                        }
                    }
                    shot = default;
                    continue;
                }
                // Once gripped, finish the current feed even on trigger release.
                shot.elapsed = Mathf.Min(shot.elapsed + Time.fixedDeltaTime, duration);
                var muzzle = transform.InverseTransformPoint(exit);
                muzzle.x = laneX[lane];
                Vector3 point;
                if (!forwardShot)
                    point = UnderIndexer(shot.start, muzzle, shot.elapsed, feedTime, riseTime);
                else
                {
                    var throat = new Vector3(muzzle.x, 0.36f, -0.145f);
                    if (shot.elapsed <= feedTime)
                        point = Vector3.Lerp(shot.start, throat, shot.elapsed / feedTime);
                    else
                    {
                        float t = (shot.elapsed - feedTime) / riseTime;
                        var guide = new Vector3(muzzle.x, 0.63f, -0.19f);
                        point = Vector3.Lerp(Vector3.Lerp(throat, guide, t), Vector3.Lerp(guide, muzzle, t), t);
                    }
                }
                ball.velocity = (transform.TransformPoint(point) - ball.position) / Time.fixedDeltaTime
                    + chassis.GetPointVelocity(ball.position) - Physics.gravity * Time.fixedDeltaTime;
            }
        }

        // The robot keeps moving during the feed, so aim from where it is and
        // where it faces at release rather than when the feed began.
        private Vector3 ReleaseVelocity(Transfer shot, Vector3 exit)
        {
            float speed = shot.speed, tilt = shot.tilt;
            if (shot.aimed && PlanShot(exit, shot.target, shot.zonePass, out float rpm, out float angle))
            {
                speed = rpm * speedPerThousandRpm / 1000f;
                tilt = angle * Mathf.Deg2Rad;
            }
            return LaunchDirection(tilt) * speed;
        }

        private static Vector3 UnderIndexer(Vector3 start, Vector3 muzzle, float elapsed,
            float feedTime, float riseTime)
        {
            // V4 rollers sit at (y,z) = (.382,-.004) and (.343,-.062).
            // Drop ahead of the idle roller, clear the driven roller with a
            // 75 mm radius ball, then turn up between the hood and flywheel.
            var entry = new Vector3(muzzle.x, 0.245f, 0.061f);
            var bend = new Vector3(muzzle.x, 0.245f, -0.158f);
            float t = elapsed / feedTime;
            if (t < 0.38f) return Vector3.Lerp(start, entry, t / 0.38f);
            if (t < 1f) return Vector3.Lerp(entry, bend, (t - 0.38f) / 0.62f);
            t = (elapsed - feedTime) / riseTime;
            // Stay between the two rollers until the ball clears the wheel.
            var channel = new Vector3(muzzle.x, 0.495f, -0.15f);
            if (t < 0.62f) return Vector3.Lerp(bend, channel, t / 0.62f);
            t = (t - 0.62f) / 0.38f;
            var guide = new Vector3(muzzle.x, 0.59f, -0.157f);
            return Vector3.Lerp(Vector3.Lerp(channel, guide, t), Vector3.Lerp(guide, muzzle, t), t);
        }

        private void OnDisable()
        {
            if (drive) drive.Firing = UndertowDriveController.Shot.None;
            AdvanceTransfers(Vector3.zero, false);
            if (intakeAudio) intakeAudio.Stop();
            if (flywheelAudio) flywheelAudio.Stop();
            if (shotAudio) shotAudio.Stop();
            hoodAngle = spinTime = shootingTime = 0f;
            if (hood && chassis) PoseHood();
        }

        private bool Pressed(string action) => input.currentActionMap?.FindAction(action)?.IsPressed() == true;

    }
}
