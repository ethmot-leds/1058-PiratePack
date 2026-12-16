# One robot at a time

This repository is a Unity project for MoSimulator. Robot work stays inside the
Unity project so scenes, prefabs, scripts, and imported assets keep their Unity
references. Work on one robot from inventory through in-game verification before
starting another.

## Current queue

1. **Undertow** — active
2. Other robots — not started

The role ownership and handoffs for this queue are in the
[starter team workflow](starter-role-workflow.md).

Undertow is not currently present by name under `Assets`. Do not create a second
copy or guess its game/framework. Start by locating its model, scripts, reference
project, and intended MoSimulator game/modpack. Record those decisions before
creating or moving Unity assets.

## Per-robot workflow

### 1. Identify and inventory

- Record robot display name, team number, game/year, modpack, author, and source
  of the model and code.
- Find any existing robot scripts, model files, prefabs, textures, setpoints,
  input mappings, and reference behavior.
- Note the intended robot base class and the game-specific script template.
- Check the current worktree before editing. Keep unrelated and user changes
  intact.

**Gate:** the target game, source assets, and existing implementation are known.

### 2. Establish the Unity asset home

- Use `Tools > Modding > Create Modpack Folder` when a new modpack is needed.
- Keep the robot's scripts and robot-specific assets together in the generated
  robot folder under `Assets/Prefabs/Games/<Game>/Robots/Mods/<Modpack>/`.
- Keep shared game/framework code in `Assets/Scripts`; keep reusable editor
  tooling in `Assets/Editor`.
- Keep imported source media in `Assets/Imports` until it is intentionally
  prepared for use. Avoid moving existing Unity assets outside Unity; use the
  Project window or `AssetDatabase` so `.meta` GUID references are preserved.
- Do not create parallel `src`, `assets`, or `robots` roots outside Unity's
  project layout.

**Gate:** one canonical robot folder exists and Unity has imported its assets.

### 3. Implement the robot

Work in small slices, in this order:

1. Compile the generated game-specific script scaffold and attach it to the
   canonical robot prefab.
2. Add serialized references for the actual model, joints, motors, sensors,
   colliders, and other mechanisms.
3. Implement and tune mechanism behavior and robot states.
4. Implement game-piece intake, storage, and scoring interactions.
5. Wire controls, audio, and any robot-specific UI or tutorial content.
6. Configure metadata, menu/spawn prefabs, setpoint assets, and modpack
   registration.

Keep robot-specific behavior in that robot's folder. Promote code to
`Assets/Scripts` only when a second robot needs the same behavior and the shared
contract is clear. Avoid adding Unity `Start`, `Update`, or `FixedUpdate` methods
when the selected robot framework expects its scheduler callbacks.

**Gate:** the robot compiles, its required references are assigned, and it is
registered in the intended modpack.

### 4. Verify in Unity

- Open the project in the pinned Unity version from
  `ProjectSettings/ProjectVersion.txt`.
- Resolve compile errors and missing references before gameplay checks.
- Verify menu selection, spawn selection, controls, movement, each mechanism,
  game-piece interactions, scoring, and reset behavior relevant to this robot.
- Build and load the mod through the normal MoSimulator mod workflow.
- Record known limitations and the exact steps/results for any failed check.

**Gate:** the robot can be selected, spawned, and exercised in its intended
game without missing assets or blocking errors.

### 5. Close out before the next robot

- Review the diff for accidental edits to unrelated robots and shared assets.
- Keep Unity `.meta` files paired with their assets and preserve existing GUIDs.
- Update this workflow's queue: mark the robot complete with a short note and
  name the next robot only after the current gate passes.

## Undertow kickoff checklist

- [ ] Locate Undertow's source model, scripts, and any reference implementation.
- [ ] Identify its MoSimulator game/year and intended modpack.
- [ ] Determine whether an Undertow folder or prefab already exists under a
      different name.
- [ ] Confirm the robot base class and template for that game.
- [ ] Inventory mechanisms, controls, game-piece interactions, and tuning data.
- [ ] Establish one canonical Unity robot folder, then begin implementation.
