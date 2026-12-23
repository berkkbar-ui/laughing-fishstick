# Football Kick Off

Football Kick Off is a fast 11-a-side football game for Windows. Play the CPU at four difficulty levels or a friend on the same machine, with keyboard or gamepad, in three-minute or 45-minute halves. Passes, shots, tackles and saves are timed physical contacts with the ball, in a deterministic 120 Hz C# simulation that is separate from the Godot 4.8 front end.

[Download the latest release](https://github.com/berkkbar-ui/laughing-fishstick/releases)

*Screenshot placeholder: replace this line with an image of a match.*

Extract the entire Windows ZIP to a writable folder. Launch FootballKickOff.exe alongside its PCK and data directory. The executable is unsigned. The version appears on the setup screen and in the executable properties.

## Play

Arrows select and change setup rows. Enter confirms. Escape pauses. F1 or gamepad Back opens settings in setup or pause. Use the arrows or D-pad to change graphics and mix levels. Tab or LB switches the player whose keys you want to edit. Press Enter or A and then a key to rebind an action, movement, sprint or jockey. A key that either player already uses is refused. Escape or B returns. Settings persist locally. Press R on the results screen for a rematch. Enter or gamepad A skips replays.

The default controls are:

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

Install .NET SDK 11.0.101, Godot 4.8 .NET and its matching Mono export templates. Run from the root.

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

The 120 Hz simulation lives in src/FootballSim.Core. Match.cs holds the state and the tick, and each other file covers one subject: Rules, Kicking, Contacts, Tackles, Control, Keeper, Vision, Tactics and Decisions. The Godot project imports five skinned profiles. Run `blender --background --python tools/blender/generate_all.py` for the pitch, goals, ball and stadium. Run `blender --background --factory-startup --python tools/blender/footballer.py -- squad` to rebuild the five editable Blender files, the GLBs and godot/Moves.cs from the same keys. The Blender action editor holds the named clips. Back up hand edits before regeneration. Use `-- reference` in place of `-- squad` for the bent-pose render.

For comparable six-minute CPU matches, run `pwsh -File tools/Paired.ps1 . 20401 100` with each source checkout as the first argument in a separate process. This counts normal time only. To capture the match, keeper and shot sequence, use `--fixed-fps 60 -- --survey --seed=1` in the game. Images go to the Godot user data directory.

## Releases

Use the same process for every version. The Windows Kick Off workflow builds, tests and packages the Windows ZIP on every push to main. Only the verified release workflow publishes to GitHub Releases, and it publishes that CI build, never a local one.

1. Set application/config/version in godot/project.godot to the new semantic version. Update the changelog, test the game and push the tested commit to main. Wait for Windows Kick Off to pass on it.
2. Download the FootballKickOff-VERSION-win64 artifact from that run and test the extracted build. Prepare FootballKickOff-VERSION-source.zip and FootballKickOff-VERSION-QA.zip in one directory. Include editable assets in the source and the verification report, screenshots and test logs in QA.
3. At that tested commit, run `python tools/publish.py stage DIRECTORY` with an authenticated GitHub CLI. The tool downloads the Windows ZIP of the successful run into DIRECTORY and records the run and its SHA-256. It refuses a different Windows ZIP already there. It stages the source and QA ZIPs as Git blobs without committing binaries into source history. Merge the publishing files promptly because unattached staging blobs are temporary and workflow artifacts expire after 90 days.
4. Write releases/vVERSION.md with sections named ## Changelog, ## Benchmarks and ## Known limitations. Include units, test conditions, checksums and limitations. Review the generated releases/publish.json and commit the two release files. Keep the tested source unchanged. Run `python tools/publish.py check` to try everything short of publishing.
5. Merge to main. The publishing workflow first builds the game and runs every test, and publishes nothing if one fails. It then checks that the Windows ZIP comes from a successful run on the tested commit, checks sizes, SHA-256 and ZIP integrity, checks the game files against the tested commit, tags the publishing commit on main and publishes all three files. Semver suffixes such as -alpha become prereleases. It verifies the published archives over anonymous HTTPS. Never move published tags, replace older releases or reuse a version. Confirm the action summary and public release before announcing it.

Run `python tools/test_publish.py` after changing the tool. It uses a fake GitHub CLI and publishes nothing.

See CREDITS.txt for licensing.
