# MoSimulator Public Repository
Welcome to the official repository for the public release of the MoSimulator source code. This source code will allow you to get started on building your first robot mod. For more information, please visit the [MoSim Website](https://mosimulator.com/).

## Repository layout

This is a Unity project. Keep project settings in `ProjectSettings`, package
dependencies in `Packages`, and game content in `Assets`. First-party code is
organized under `Assets/Scripts`, editor tools under `Assets/Editor`, and
robot-specific mod content under
`Assets/Prefabs/Games/<Game>/Robots/Mods/<Modpack>/<Robot>/`.

Robot development proceeds one robot at a time. See the
[robot development workflow](docs/robot-development-workflow.md) for the
checkpoints and the current Undertow kickoff checklist.

The [starter team workflow](docs/starter-role-workflow.md) defines the project
lead plus the three delivery roles. The implementation role uses each robot's
Java code as the behavior contract; QA checks the completed mod against the
MoSimulator modding documentation.

## Modding Documentation
All of the modding documentation is located on the website here: [Modding Documentation](https://docs.mosimulator.com/).

<br>
Note: MoSimulator's source code is protected by a custom proprietary license. By downloading or interacting with this repository, you agree to the terms outlined in the LICENSE file.
