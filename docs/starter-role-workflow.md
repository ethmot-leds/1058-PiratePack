# Starter team workflow

Use these four roles for one robot at a time. Undertow is the first active
robot. You communicate goals and decisions to the project lead. The project
lead coordinates the other three roles, keeps their work scoped, and reports
the result back to you.

## 1. Project lead

**Purpose:** turn your goals into clear, ordered work and keep the robot
pipeline moving without overlapping changes.

### Work

1. Maintain the current robot queue. Only one robot may be in implementation
   and QA at a time unless you explicitly approve parallel work.
2. Break your request into tasks for robot implementation, Unity integration,
   and QA. Each task states its goal, asset/script scope, required inputs,
   expected output, and exit gate.
3. Give the implementation role the robot's Java source location and require a
   Java-to-Unity parity checklist before it starts implementation.
4. Route requests that change shared systems to Unity integration. Keep
   robot-specific work in the canonical robot folder.
5. Send completed implementation and integration work to QA with the parity
   checklist, expected controls, modpack selection path, and known deliberate
   differences.
6. Review QA's evidence. Return failed checks to the role that owns the issue;
   declare a robot complete only after QA passes its functional and modding
   documentation checks.
7. Report concise status to you: active robot, current stage, completed work,
   blockers, and decisions that require your direction.

### Authority boundaries

The project lead coordinates and reviews work. It does not approve its own
implementation, conceal failed QA checks, or make a behavioral departure from
the Java code on its own. Escalate these decisions to you:

- the intended game/year or modpack is unknown;
- a Java behavior will be omitted or materially changed;
- a shared framework change changes another robot's contract;
- QA finds conflicting guidance or a release-blocking result.

### Exit gate

The next robot begins only after the lead has a QA approval record and updates
the queue.

## 2. Robot implementation

**Purpose:** reproduce the behavior of the robot's Java code in Unity.

### Inputs

- The robot's Java project, including subsystems, commands, constants, and
  controller bindings.
- The source model and robot-specific assets.
- The target MoSimulator game and the generated Unity robot scaffold.

### Work

1. Create a behavior inventory from the Java source before writing Unity code:
   each subsystem/mechanism, motor or motor group, sensor, state, command,
   control binding, default behavior, and safety limit.
2. Map every Java item to its Unity equivalent: prefab component, serialized
   reference, C# method/state, input action, and tuning/setpoint asset.
3. Implement the mapping in the canonical robot folder under
   `Assets/Prefabs/Games/<Game>/Robots/Mods/<Modpack>/<Robot>/`.
4. Maintain a parity checklist. Every mechanism, function, button binding, and
   motor must be marked implemented, intentionally unsupported with a reason,
   or still pending.
5. Give Unity integration a focused request when the implementation needs a
   shared framework capability. Do not alter shared code directly.

### Handoff

Provide the Unity integration and QA roles with the Java-to-Unity parity
checklist, the robot asset path, required game states, and known gaps.

**Exit gate:** the prefab has all robot-specific references assigned and the
parity checklist has no unreviewed items.

## 3. Unity integration

**Purpose:** make the robot work cleanly with the shared MoSimulator project.

### Work

1. Review the implementation role's integration request and decide whether the
   capability belongs in the robot or in a shared framework.
2. Make shared changes only when they serve a stable, reusable contract for
   more than one robot. Keep the change narrow and document the contract.
3. Wire the robot into its modpack, metadata, menu prefab, spawn-selection
   prefab, setpoints, and game-specific registration.
4. Preserve Unity references: make asset moves in the Unity Project window or
   with `AssetDatabase`, and retain every paired `.meta` file.
5. Confirm that shared code, the modpack assembly definition, and the
   robot-specific assembly compile together.

### Handoff

Provide QA with the final Unity asset paths, modpack selection path, expected
controls, framework dependencies, and any deliberate behavior differences from
the Java implementation.

**Exit gate:** Undertow can be selected and spawned through the intended
MoSimulator flow with no missing-reference or registration errors.

## 4. QA and modding compliance

**Purpose:** verify functional parity and check the project against MoSimulator
modding recommendations.

### Required reference

QA uses the [MoSimulator Modding Documentation](https://docs.mosimulator.com/)
as a release checklist. Review the guidance applicable to the target game,
modpack structure, asset setup, script requirements, build/package process,
and any current compatibility requirements before approving a robot.

### Work

1. Compare the Java-to-Unity parity checklist against the robot in Unity.
   Exercise every mechanism, function, button binding, motor response, sensor
   behavior, interlock, and default state that has a Java counterpart.
2. Run the normal player flow: choose the modpack, select the robot, spawn it,
   drive it, use each control, interact with relevant game pieces, score, and
   reset it.
3. Check the implementation against the applicable MoSimulator documentation:
   folder/modpack layout, metadata, prefab references, assembly definitions,
   required assets, and mod build/loading instructions.
4. Record each result as pass, fail, or intentionally different. A deliberate
   difference requires its reason and approval from the implementation and
   integration roles.
5. Report blockers with reproduction steps, the affected Java behavior or
   documentation guidance, and the Unity asset/script path.

**Exit gate:** all required tests pass, all documentation checks pass, and every
Java behavior is either matched or recorded as an approved intentional
difference.

## Task and handoff sequence

For each robot, the project lead creates and closes tasks in this order:

| Stage | Owner | Required result | Next owner |
|---|---|---|---|
| Intake | Project lead | Java source location, target game, source assets, and behavior inventory requested | Robot implementation |
| Parity plan | Robot implementation | Java-to-Unity mapping for mechanisms, functions, bindings, motors, sensors, and states | Unity integration |
| Project integration | Unity integration | Compiling robot, modpack registration, and player selection/spawn wiring | QA |
| Validation | QA | Functional test record and MoSimulator documentation compliance record | Project lead |
| Completion | Project lead | QA result reviewed, queue updated, concise report to you | Next robot or issue owner |

If QA reports a robot-specific defect, the lead returns it to robot
implementation. If QA reports a shared integration defect, the lead returns it
to Unity integration. After a fix, QA repeats the affected checks.

```mermaid
flowchart LR
    U[You] --> L[Project lead]
    L --> R[Robot implementation]
    R --> P[Java to Unity parity checklist]
    P --> I[Unity integration]
    I --> Q[QA and documentation review]
    Q -->|approved| L
    Q -->|robot issue| R
    Q -->|shared issue| I
    L -->|status and decisions| U
    L -->|next approved robot| N[Next robot]
```

## Undertow start package

Before Undertow implementation starts, collect:

- Its Java repository or local source folder.
- The target game/year and intended MoSimulator modpack.
- CAD/model, textures, audio, and controller layout.
- A list of expected mechanisms, motors, sensors, button bindings, autonomous
  behavior if applicable, and safety limits.

No Undertow Java files are currently present in this Unity repository. Add the
source location to the robot's work record before implementation begins.
