# Kick Off

11v11 exhibition football with four original teams. Play against the CPU or a second local player. Choose 4-3-3, 4-4-2 or 3-5-2 and three or 45 minutes per half. Draws go to extra time and a shootout.

## Open in Unity

Install and activate Unity **6000.3 LTS** with desktop build support. Run from this repository root. Set `UNITY` to your Editor executable, for example on Linux with Hub's default install directory.

```bash
export UNITY="$HOME/Unity/Hub/Editor/6000.3.0f1/Editor/Unity"
"$UNITY" -projectPath "$PWD/unity"
```

First launch needs the Unity package registry. `PackageSetup` installs Input System, Cinemachine, URP, glTFast and the local Core package. After recompilation the builder creates and opens `Assets/Generated/KickOff.unity`. Press Play. Use **Football → Build Complete KickOff Scene** to regenerate. This replaces the generated scene, prefabs and build scene list. For a command-line rebuild **after first import**, close the Editor and run

```bash
"$UNITY" -batchmode -quit -projectPath "$PWD/unity" -executeMethod KickOffSceneBuilder.Build -logFile -
```

For a desktop executable use File → Build Profiles → Build for your installed platform.

## Controls

Click the setup rows to cycle choices. Enter starts a match. Esc pauses, C cycles Broadcast, Tele and Pro. Movement is pitch-relative. Aim up or down for placement on shots and penalties.

| Action | Home | Away | Gamepad |
|---|---|---|---|
| Move | WASD | Arrows | Left stick |
| Sprint / jockey | Left Shift / Ctrl | Right Shift / Ctrl | RT / LT |
| Pass / shoot / through | J K L | Num 1 2 3 | South / East / North |
| Loft / cross | U / Shift+U | Num 4 / Shift+Num 4 | West / RT+West |
| Tackle / switch | I O | Num 5 6 | RB / LB |

With one pad in local versus, the keyboard controls home and the pad controls away. With two pads the first controls home.

## Headless verification

Use .NET 8 and NuGet. Core targets .NET Standard 2.1. No Unity installation is required for these commands.

```bash
dotnet build -c Release
dotnet test -c Release --no-build --logger "console;verbosity=detailed"
blender --background --python tools/blender/generate_all.py
```

The Blender step is optional. Five exported GLBs are included. Tests run four uncompressed regulation matches plus isolated scenarios. Tick timing is elapsed simulation time divided by ticks, including restarts. Possession credits the last touching side during live play. Completion means the next contact is by a teammate. Save percentage uses saves divided by saves plus goals conceded. xG is an experimental angle, pressure and composure estimate. Replay checks cover the same runtime and architecture.

## Integration boundaries

`src/FootballSim.Core` uses metres, seconds and a seeded 120 Hz step. X runs goal to goal. The second planar coordinate maps to Unity Z. The original Godot match format, ball constants and analytic rolling model informed this implementation. Unity handles presentation and input only.

`IEosLobby`, `IEosSession` and `KickOff.Connect` define a host-authoritative integration point with predicted inputs and snapshot replay. The repository includes no EOS SDK, credentials, lobby service or wire serializer. Live online play is unavailable. The mannequin motion and sound effects are procedural. Refereeing is simplified, including receiver-only offside and no disciplinary system.
