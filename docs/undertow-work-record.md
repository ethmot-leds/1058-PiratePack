# Undertow robot work record

**Status:** drivetrain script prepared; prefab wiring and Play Mode validation pending  
**Current role:** robot implementation  
**Java project:** `C:\Users\ethmo\Repos\Overboard`  
**Primary source:** `src/main/java/frc/robot/`  
**Target game:** 2026 Rebuilt (confirmed by the Overboard README, `RobotConfig`, and 2026 Rebuilt field layout)  
**Canonical Unity robot folder:** `Assets/Prefabs/Games/Rebuilt/Robots/Mods/Pirate Pack/Undertow/`

## Identity and source inventory

| Item | Finding |
| --- | --- |
| Robot | Undertow (`RobotConfig.getUndertowConfig`) |
| Team number | Not specified in the source inspected so far |
| Intended MoSimulator modpack | PiratePack |
| Source model/CAD | The supplied `undertow.zip` contains the Onshape assembly GLB, a STEP file, and separate hood, intake, and hopper exports. |
| Controller layout | Java uses driver and operator Xbox controllers; bindings below |
| Reference implementation | `Overboard/src/main/java/frc/robot/` |
| Framework base class | Unity target should use `Games.Rebuilt.Robots.RebuiltRobotBase`; the prefab is not yet established |
| Unity robot-specific assets | Drive and mechanism scripts are in `../Undertow Scripts/`. The optimized assembly is in [Models/Undertow.fbx](../Assets/Prefabs/Games/Rebuilt/Robots/Mods/Pirate%20Pack/Undertow/Models/Undertow.fbx). The mod references `Undertow.prefab`. |

## Java-to-Unity parity checklist

| Java behavior | Java source | Unity mapping / parity status |
| --- | --- | --- |
| Swerve drivetrain, hub lock, trench lock, feed heading lock, brake, slow mode, heading reset | `subsystems/PVCDrivetrain.java`, `commands/PVCBindings.java` | `UndertowDriveController` implements field-centric driving, 70% normal, 25% held slow, 2.8 m/s bump slow, heading locks, and perspective reset through `DriveController`. Input-action references and `RebuiltAutoAimController` still need prefab assignment. Brake holds a zero chassis command because Unity does not currently expose Java's swerve X-lock. Chassis: four modules, 26 in square, intake offset 180 degrees. |
| Intake pivot | `subsystems/Intake/IntakeV2.java` | `UndertowIntakeHopperController` provides configurable retracted, middle, deployed, bump, and continuous normalized-height targets for a `GenericJoint`. Assign/tune the model's joint axis and Unity angles after prefab construction. Java source values: deploy 0.778, middle 0.482, retract 0.400, bump 0.650, unstick 0.350; PID 2/0/0.05. |
| Intake rollers | `subsystems/IntakeRollers/IntakeRollersV3.java` | `RollerGroup`; primary plus inverted follower in Java. INTAKE runs 65% output, REVERSE -75%, IDLE zero, OFF stop. Stalled rollers reverse at -75%; Java stall detection is >75 A and <30 velocity for 0.15 s. |
| Hopper | `subsystems/Hopper/HopperV3.java` | `UndertowIntakeHopperController` provides a configurable `RollerGroup` conveyor with intake, feed, reverse, and off states. Tune Unity RPM values after the conveyor model and rollers are assigned. Java behavior: INTAKE 0% output, FEED 100%, REVERSE -20%, IDLE zero, OFF stop. |
| Indexer | `subsystems/Indexer/IndexerV2.java` | `RollerGroup`; LAUNCH 100%, REVERSE -100%, IDLE zero, OFF stop. After the indexer has run for 0.75 s during launch/feed, Java retracts the intake while firing, then releases that retract request when the indexer stops. |
| Four-wheel cannon | `subsystems/Cannon/CannonV3.java` | Four `RollerGroup` motors. PREP uses distance targeting; FEED uses feed distance; REVERSE target -20 RPS; OFF stops. Two of four motors must pass the Java readiness threshold to be ready. |
| Hood | `subsystems/Hood/HoodV3.java` | `GenericJoint` plus hub/pass interpolation and auto-aim. Feed target is 33 degrees; hub shot table uses 15–33 degree hood rows and 45–85 RPS flywheel columns. Java override setpoints are 65 RPS (normal) and 80 RPS (far/feed). Calibration and game-specific Unity target maps remain to be configured. |
| Robot state combinations | `RobotState.java` | Pending robot state dispatch implementation; source states include intake/store, prep, launch, instant intake launch, neutral feed, reverse, bump, initial/off, and subsystem-only test states. |
| Driver controls | `commands/PVCBindings.java` | Left stick drive/strafe, right stick turn, LT slow, LB brake, RT hub lock, B/X trench lock variants, Y/A bump slow on/off, Start heading reset, RB feed heading, POV-Up path-to-hub, Start+Back controller swap. |
| Operator controls | `commands/PVCBindings.java` | A intake/store; Y prepare then shoot; RT shoot with instant intake; RB feed; LB feed without intake (Java state currently still requests intake); X reverse; B bump and double-press unstick; Start off; POV-Down manual deploy; POV-Left cannon/hood override on; POV-Right override off. |
| Autonomous and named states | `RobotContainer.java`, `commands/PVCBindings.java`, `src/main/deploy/pathplanner/` | Java defines PathPlanner autos and Prep/Fire/Intake/Bump/Feed named commands. Unity equivalent is pending; exact parity requires an explicit behavior decision because the robot frameworks differ. |
| Vision | `RobotConfig.java`, `subsystems/VisionSubsystem.java` | Four PhotonVision camera transforms exist in Java. Unity vision/camera behavior is not established and needs an explicit parity decision. |
| LED status | `subsystems/Leds.java` | Cannon LED strip, port 0, length 15. No robot-specific Unity LED asset/reference exists. |
| CAD, joints, colliders, prefab references | Onshape assembly from `undertow.zip` | FBX reimported in Blender at 406,840 triangles across 1,259 mesh objects, down from 51,374,702 triangles. Assembly hierarchy and original numbered bumper fabric retained. A visual preview and prefab exist; gameplay wiring and calibration are pending. |
| Tuning and shot setpoints | `RobotConfig.java`, `Field/TargetingService.java` | Java numeric configuration inventoried; convert and tune Unity equivalents after model/joint axes and setpoint assets are available. |

The drivetrain code and optimized visual model are present. The Undertow robot
prefab, joints, colliders, and calibrated references still need to be set up.

## Source facts and follow-up checks

- Java config: cannon CAN IDs 17–20 (inversions true, true, false, false),
  hood 12 (inverted), hopper 4, intake rollers 3 and 2, intake pivot 6,
  indexer 13; intake pivot PID and setpoints are in `RobotConfig.java`.
- Java shot distance table and time-of-flight values are explicitly marked
  provisional/TODO in `Field/TargetingService.java`; preserve their provisional
  status in any Unity tuning asset.
- Java's intake absolute encoder has a reverse soft limit at 0.400, but its
  configured UNSTICK target is 0.350. Resolve this source-level limit mismatch
  before translating the unstick behavior.
- Unity's `RebuiltRobotBase` exposes game actions (`IntakeAction`,
  `OuttakeAction`, `AutoPass`, `ManualShoot`, `StowAction`, D-pad and robot
  special actions), not the source Xbox controller objects. Complete the
  control mapping against the target game's input action map during integration.

## Next inputs / gates

- Confirm the intended modpack (the `1058-PiratePack` project name alone does
  not prove the modpack selection).
- Set up the Undertow prefab using the optimized model and check the imported
  materials. Add robot-specific textures and audio as available.
- Confirm whether the Java path planner, PhotonVision, and LED behavior need
  Unity equivalents or documented intentional differences.
- Review the intake UNSTICK/soft-limit mismatch with the source owner.
- Then establish the canonical Unity folder, create/attach the robot prefab,
  assign every serialized reference, and close each parity row as implemented,
  intentionally unsupported with reason, or pending.

## QA: driving-mechanic slice

### Practice fuel controls

The Undertow prefab and practice scene reference the intake pivot, two intake
rollers, six hopper rollers, the indexer, four cannon rollers, and the moving
hood. The practice scene starts with loose Fuel pieces. Hold Shift to collect,
Q or K to shoot, E to feed, X to reverse, and Z to stow. The Unity roller
geometry, hood pivot, and setpoints are initial estimates from the CAD and Java
source. Verify the fuel path and tune speed, contact, and launch angles in Play
Mode before using them in a match.

### Keyboard controls

Undertow uses the existing Rebuilt bindings for translation and turning.
The extra drive keys apply to Undertow's paired keyboard during an enabled match.

| Key | Drive action |
| --- | --- |
| W / A / S / D | Field centric translation |
| J / L | Turn left / right |
| Left Ctrl (hold) | Slow mode |
| B (hold) | Stop commanded motion |
| N | Toggle bump speed |
| H | Reset the forward perspective |

The preview scene displays the model and the prefab for inspection. Field driving
still requires the four simulated swerve wheels and match integration.

**Status:** blocked pending the PiratePack modpack assets and Undertow driving
implementation. This checklist is the acceptance gate for the driving slice;
each item requires a Play Mode recording or screenshot with the selected input
visible, the selected robot/modpack identifiable, and the stated observable
result.

| Check | Source contract | Pass evidence |
| --- | --- | --- |
| PiratePack selection and spawn | Undertow must be registered in its confirmed Rebuilt modpack and available through the normal player flow. | Select PiratePack, select Undertow, and spawn on both alliances without missing-reference, registration, or console errors. Record the final selected robot and spawned prefab. |
| Field-centric swerve | Driver left stick commands translation and right stick commands rotation; the source uses field-centric control. | At two different robot headings, command the same field direction. The robot translates in that field direction while right-stick input rotates it independently. Confirm all four swerve modules steer and drive with no inverted diagonal or wheel slip that prevents commanded motion. |
| Normal speed | The Java `DRIVE` state limits translation and rotation to 70% of its 15.5 ft/s maximum. | With no modifier held, record a repeatable straight-line run and its observed top speed. The implemented configuration and measured result must document the Unity-equivalent 70% limit. |
| Held slow mode | Driver LT at its trigger threshold selects 25% speed while held; releasing it restores normal speed. | Hold LT through a run and show a materially lower capped speed than normal; release LT and show immediate return to normal. Record configured multiplier and measured speed for both runs. |
| Bump slow mode | Driver Y latches bump slow; A cancels it. The source targets 2.8 m/s, about 40% of the 15.5 ft/s maximum. | Press Y, release it, and show the lower cap persists. Press A and show normal speed returns. Record configured multiplier and measured speed. |
| Held brake | Driver LB holds brake; release returns to normal drive. | While translating, hold LB and show commanded motion stops with braking behavior; while held, stick input must not move the robot. Release LB and verify driving resumes. |
| Hub lock | Driver RT while held retains translation but locks heading toward the hub. | From at least two field positions, hold RT while translating. The robot turns toward and maintains hub heading; release restores right-stick rotation. Include visible field position or heading telemetry. |
| Feed lock | Driver RB while held retains translation but locks heading toward the feed target. | From at least two positions, hold RB while translating. The robot turns toward and maintains the applicable feed target; release restores right-stick rotation. |
| Trench lock: fore/aft | Driver B holds the closest operator-relative 0 or 180 degree trench heading. | Start near each fore/aft heading, hold B while translating through the trench, and show the heading remains at the nearer 0/180 degree direction. Release restores normal rotation. |
| Trench lock: lateral | Driver X holds the closest operator-relative 90 or 270 degree trench heading. | Start near each lateral heading, hold X while translating through the trench, and show the heading remains at the nearer 90/270 degree direction. Release restores normal rotation. |
| Heading reset | Driver Start resets the operator perspective to the robot's current heading. | Rotate robot away from the initial perspective, press Start, then command forward. Show the robot moves according to the new operator perspective without changing the robot's physical heading. |

### QA blockers and review inputs

- **Blocker:** no PiratePack modpack asset, Undertow prefab, spawn/menu prefabs,
  or driving script is present in the workspace at the time of this review.
  The selection-and-spawn and all Play Mode checks therefore cannot receive a
  pass or fail result yet.
- **Required implementation handoff:** canonical asset paths; the control map
  from Java bindings to MoSim actions; configured normal, slow, and bump speed
  multipliers; hub/feed target calculation; and an explicit statement of any
  intentional driving differences.
- **Required programmer handoff:** compile result, Unity console output from a
  fresh Play Mode run, and the source locations implementing each drive and
  heading-lock behavior.
- **Documentation check:** use only supported robot-mod features and follow the
  current MoSim modpack setup and release path. MoSim documents robot mods as
  the supported scope and instructs authors to use `Tools > Modding > Create
  Modpack Folder` for setup; release staging uses the Steam Workshop Uploader.
  See [MoSim Modding](https://docs.mosimulator.com/modding/intro/), [Modpack
  Setup](https://docs.mosimulator.com/modding/getting-started/foldersetup/), and
  [Mod Uploading](https://docs.mosimulator.com/modding/release-prep/moduploading/).
