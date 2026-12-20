# Football Kick Off

Extract the entire Windows ZIP to a writable folder. Launch FootballKickOff.exe alongside its PCK and data directory. The executable is unsigned. The version appears on the setup screen and in the executable properties.

## Play

Arrows select and change setup rows. Enter confirms. Escape pauses. F1 opens settings in setup or pause. Use the arrows to change graphics and mix levels. Tab switches the player whose action keys you want to edit. Press Enter and then a key. Settings persist locally. Press R on the results screen for a rematch. Enter or gamepad A skips replays.

| Action | Home | Away | Gamepad |
|---|---|---|---|
| Move and aim | WASD | Arrows | Left stick |
| Pass / through / loft | J / L / U | Num 1 / 3 / 4 | A / Y / X |
| Charge and release shot | K | Num 2 | B |
| Sprint / jockey | Shift / Ctrl | Num 0 / decimal | RT / LT |
| Tackle / switch | I / O | Num 5 / 6 | RB / LB |

Tap a kick button for a short action or hold to add power. Release to start the swing. Pass assistance is adjustable in settings. For a give-and-go, hold jockey while releasing pass or through. Switch calls a teammate forward while you have possession. Take kickoff with a kick before running.

Sprint into a tackle to slide. Sprint with loft for a cross. Aim up or down on a penalty and press then release shoot. The defending player can choose a side. Enable Num Lock for away keyboard play. A single local gamepad controls away in two-player matches. Two controllers assign home first.

## Development

Install .NET 10 and .NET 8, Godot 4.8 .NET and its matching Mono export templates. Run from the root.

~~~sh
dotnet build -c Release
dotnet test -c Release
dotnet build godot/FootballKickOff.csproj
godot --headless --path godot --import
godot --headless --path godot -- --scenarios
godot --headless --path godot --fixed-fps 60 -- --smoke
godot --path godot
~~~

Run pwsh -File tools/Balance.ps1 with PowerShell 7.7 to simulate 200 short matches. The first 100 use seeds 1–100 on Professional. Each additional block uses the same 25 other seeds and rotating formations and teams. For the automated graphical check use --disable-vsync --fixed-fps 60 -- --survey --seed=1. It runs CPU play, saves benchmark PNGs in the Godot user data folder, inspects setup and the rig, then exits.

The 120 Hz simulation lives in src/FootballSim.Core. The Godot project imports five skinned profiles. Run `blender --background --python tools/blender/generate_all.py` for the pitch, goals, ball and stadium. Run `blender --background --factory-startup --python tools/blender/footballer.py -- squad` to rebuild the five editable Blender files, the GLBs and godot/Moves.cs from the same keys. The Blender action editor holds the named clips. Back up hand edits before regeneration. Use `-- reference` in place of `-- squad` for the bent-pose render.

For comparable six-minute CPU matches, run `pwsh -File tools/Paired.ps1 . 20401 100` with each source checkout as the first argument in a separate process. This counts normal time only. To capture the match, keeper and shot sequence, use `--fixed-fps 60 -- --survey --seed=1` in the game. Images go to the Godot user data directory.

## Releases

Use the same process for every version. The build workflow produces a Windows artifact on main. Only the verified release workflow publishes to GitHub Releases.

1. Set application/config/version in godot/project.godot to the new semantic version. Update the changelog, test the game and push the tested commit.
2. Prepare FootballKickOff-VERSION-win64.zip, FootballKickOff-VERSION-source.zip and FootballKickOff-VERSION-QA.zip. Include editable assets in the source and the verification report, screenshots and test logs in QA. Test the extracted build.
3. At that tested commit, run `python tools/publish.py stage DIRECTORY` with an authenticated GitHub CLI. The tool stages the ZIPs as Git blobs without committing binaries into source history. Merge the publishing files promptly because unattached staging blobs are temporary.
4. Write releases/vVERSION.md with sections named ## Changelog, ## Benchmarks and ## Known limitations. Include units, test conditions, checksums and limitations. Review the generated releases/publish.json and commit the two release files. Keep the tested source unchanged.
5. Merge to main. The publishing workflow checks sizes, SHA-256 and ZIP integrity, checks the game files against the tested commit, tags the publishing commit on main and publishes all three files. Semver suffixes such as -alpha become prereleases. It verifies the published archives over anonymous HTTPS. Never move published tags, replace older releases or reuse a version. Confirm the action summary and public release before announcing it.

See CREDITS.txt for licensing.
