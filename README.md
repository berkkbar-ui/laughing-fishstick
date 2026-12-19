# Football Kick Off v2

A Godot 4.4.1 .NET 3D exhibition match for one player against the CPU or two local players. Choose teams and 4-3-3, 4-4-2 or 3-5-2. Three-minute or regulation halves include added time, extra time and shootouts.

## Windows x64

Get the Windows ZIP from [Releases](https://github.com/berkkbar-ui/laughing-fishstick/releases). Extract the entire archive and run **FootballKickOff.exe** with its PCK and data folder alongside it. No editor is required.

## Play

Use arrows or the D-pad to select and change settings. Enter or A confirms the selected row. Click a setting to cycle forward, right-click to cycle backward. Start launches a match directly. C or the controller Back button cycles Broadcast, Wide, Tele and Pro. Esc or Start pauses and resumes.

| Action | Home | Away | Gamepad |
|---|---|---|---|
| Move and aim | WASD | Arrows | Left stick |
| Pass / shoot / through | J / K / L | Num 1 / 2 / 3 | A / B / Y |
| Loft / cross | U / Shift+U | Num 4 / Num 0+4 | X / RT+X |
| Tackle / switch | I / O | Num 5 / 6 | RB / LB |
| Sprint / jockey | Shift / Ctrl | Num 0 / decimal | RT / LT |

Hold shoot to charge the segmented meter, then release to strike. The shot releases automatically at full power. Sprint for a longer touch, or release sprint before a tight turn. A ring marks the selected player and a smaller ring previews the pass target. The HUD tracks stamina and shows all 22 players on the radar. A three-second half-speed replay follows each goal.

In local versus a single gamepad controls away. With two controllers the first controls home. Enable Num Lock for the away keypad. Aim up or down for penalty placement and goalkeeper dives.

## Build and verify

Install the .NET 8 SDK and Godot 4.4.1 **.NET** with matching Mono export templates. Run these commands from the repository root with the .NET editor on PATH as `godot`.

```sh
dotnet build -c Release
dotnet test -c Release --logger "console;verbosity=detailed"
dotnet build godot/FootballKickOff.csproj -c Debug
godot --headless --path godot --import
godot --headless --path godot -- --smoke
godot --path godot
```

To export locally, create `build/windows` and run

```sh
godot --headless --path godot --export-release "Windows Desktop" ../build/windows/FootballKickOff.exe
```

The Windows Kick Off workflow tests, exports and publishes the full ZIP on pushes to main or a manual dispatch. It limits each archive to under 100 MB and retains the two newest automated builds. Manual releases are excluded from cleanup.

The smoke test runs a sprint, a buffered pass and a staged shot into the net. It checks boot displacement using skin weights on the dummy renderer or the baked mesh on a graphical display. It also verifies that a 360-tick replay runs without advancing the simulation.

## Layout

- `godot/` holds the C# presentation and four GLBs (footballers are built in code). The game references the existing 120 Hz simulation directly. Pitch X maps to world X and pitch Y to negative Z.
- `src/` holds the simulation, close-control tests and match telemetry. The test suite still expects legacy file locations. `Directory.Build.targets` links the original network code from `tools/network` and copies the models under the isolated test output. Gameplay is offline.
- `tools/blender/generate_all.py` regenerates the models with `blender --background --python tools/blender/generate_all.py`.
