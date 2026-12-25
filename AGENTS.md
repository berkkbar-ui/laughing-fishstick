# Kick Off

An 11-a-side football game: a deterministic simulation in C# and a Godot 4.8 .NET front end. It aims at the look, the controls and the flow of a television match in the FIFA tradition, with physics that hold up to measurement. Quality comes before quantity: finish the fundamentals, leave out what does not earn its place, and delete what a change makes redundant.

## Layout
- `src/FootballSim.Core`: the match. Metres, seconds, 120 ticks a second. `Match` is one partial class, one file per subject: Match (state and tick), Rules, Physics, Kicking, Contacts, Tackles, Control, Skills, Keeper, Vision, Tactics, Coaching (orders from the touchline), Decisions, Restarts, SetPieces, Penalties, State (setup, copies, checksums). `Netplay` plays a match over a network, `Recording` keeps one that came apart, `Lobby` brings the two players together, `Room` is the break in which they choose their teams, `Wan` is a bad line and a slow service to test them with. `Ratings` says what a player is (stats, positions, roles, strengths), `Squads` reads the clubs from `Squads.txt` and holds line-ups. Grep for `Stat.Name` to see what a stat does.
- `src/FootballSim.Tests`: tests grouped by subject. `Scenes.cs` sets up situations. `new Match(seed)` plays with men who are 75 at everything, so that a test measures the game and not one player.
- `src/FootballSim.Online`: Epic Online Services: sign in, lobby, packets. Needs Epic's SDK (`tools/sdk.py`), which must never be committed or put in a public artifact on its own. `tools/Online` tries it between two machines (workflow `epic.yml`).
- `godot`: presentation, input, sound. Game runs the stages, Tape records what is shown, Director and BroadcastCamera choose the pictures, Athlete* poses footballers from motion clips (AthleteGait the running, AthletePose the rest), Foresight plays a copy of the match a moment ahead so that bodies can prepare, Sight draws where a free kick or penalty is heading, Online leads from the menu to a match against another machine, Checks and Scenarios* test the running game. `Interface` holds everything flat: Palette (all colours), Painter, Prompts (names of keys and buttons), Menu with one file per page in `Screens`, Backdrop (the home screen's sash and crest), Facts and Hud in the match. Studio is where teams are chosen.
- `tools/blender`: every model, texture and clip is made by these scripts. `tools/Lab` measures matches. `tools/package.py` packs the exports for players with docs/guide.md and all licences, `tools/publish.py` publishes.
- `docs/multiplayer.md`: how online play works.

## Rules of the simulation
- Core never refers to Godot. Presentation reads a match and never writes to it, except through `Command`. An online match goes back a few ticks many times a second: whatever remembers something from tick to tick must follow `Tape.Rewind`.
- The same `MatchSetup` and commands must give the same match on every processor: use `DetMath` and `MathGame`, never `MathF.Sin`, `Vector2.Lerp` and the like, and take chance only from the match's own generator. Multiplayer depends on it.
- A tick allocates nothing. New state in `Match`, `Player`, `TeamState` or `TeamStats` must be copied by `Snapshot` and `Restore`.
- The computer plays through the same kicks, contacts and limits as a person. Difficulty changes reactions and judgement, not physics.
- After any change to gameplay, packets, `Command` or `Squads.txt`, raise `Netplay.Protocol`.
- At whatever a stat controls 90 clearly beats 60 (`Ratings.cs`), and a team rated 85 scores 60 to 75 % of the goals against one rated 75 (`Lab -- rated 85 75`). The clubs are even to within 45 to 55 % (`Lab -- clubs`).

## Checks
`threading/worker_pool/max_threads` in `project.godot` must stay at 4 or more: Godot 4.8 compiles pipelines on the same workers that compile the shaders they wait for (`ShaderRD::version_get_shader`), and with the 2 or 3 workers of a small machine all of them can wait for each other for ever, at the first picture or while closing.

While working, run the tests of the subject at hand (`--filter-class "*Tackling"`, seconds). Before merging, run everything: tests three minutes, the game one.
~~~sh
dotnet test --project src/FootballSim.Tests -c Release --output Detailed
dotnet build godot/FootballKickOff.csproj
godot --headless --path godot --import
godot --headless --fixed-fps 30 --path godot -- --smoke
godot --headless --path godot -- --scenarios
~~~
- Whatever the engine or the game reports as an error fails a check (`Errors` in `Checks.cs`), and `test_publish.py` keeps commands out of the workflows that would hide a failure.
- The scenarios draw every tick. `--scenarios=Everyone,Tackles` plays only these (`Scenarios.cs` lists them), so that several processes can share the work. The smoke test draws 30 pictures a second, because motion has to hold at any frame rate.
- `godot --path godot -- --stills=live:900,goal:200 --seed=5` saves pictures to the user data folder. Look at them after every visual change. `Checks.cs` lists the views, among them `home`, `menu` and `room` for the menus, `model`, `head`, `profile`, `joy`, `hands`, `legs` and `rear` for one footballer up close, and `--hour`, `--clubs` and `--camera` choose the light, the kits and the camera. `--studio` leaves out the stands and `--flat` everything but the interface, which is far quicker, and `--pad` names the buttons of a gamepad.
- `--film=shot:1,fall:2,start:3` saves every picture of the first shot, the second fall and the third start of a match (`Checks.cs` lists the moves and options). Judge every change to motion by it, close up and with `--from=television`. `freekick`, `penalty` and `powershot` are taken with real key presses. A film takes 4 GB of memory, so run two at a time at most.
- `dotnet run -c Release --project tools/Lab -- play 200 240` reports goals, shots, passes and more over 200 matches with four-minute halves, `-- clubs` every pairing of clubs, and `-- speed` the cost of a tick. Run it before and after a change to gameplay. The workflow `lab.yml` does several such runs at once on GitHub's machines.
- Never loosen or delete an assertion just to pass. When an intended change moves a measured value, measure it anew and say so. A mean over few matches scatters: with 40 matches goals are only good to a fifth. Replace the golden hashes in `Determinism.cs` only for intended changes to gameplay.

## Assets
Run `python tools/blender/sources.py` once, then the script of the asset (Python 3.13 with `bpy`, `numpy` and `pillow`). Each script's docstring says what it writes. The footballers depend on each other in this order: `textures.py` (kits, brows, hairs), `skins.py` (the sheets of skin and hairline), `folds.py`, `footballer.py`. `heads.py` draws the heads from a statistical model of scanned people (ICT-FaceKit) and holds the measurements they must have, `hair.py` grows the hair, `optics.py` gives the colour of skin, whose constants `pigment.gdshaderinc` repeats, `mesh.py` holds what all of them use. `kit.py` holds the layout of the kit sheet, which `cloth.gdshader` repeats. The hairline and the beard come from `skins.py` (`HAIRLINE`, `CHEEK`, `THROAT`), and the locks of hair grow by them, so build the footballers after changing them. Instance uniforms share one table for all materials of a mesh, so give each name its own `instance_index`. Edit clips in `Motions.blend` and run `motions.py -- export`. Commit the `.import` and `.uid` files, not `.godot`, `.build` or `build`. Clubs, players, sponsors and badges are invented: never use real ones. Every outside source goes in CREDITS.txt.

## Main branch
Merge finished work into main locally and push main directly. The workflow `build.yml` then tests, exports and tries it. Do not open a pull request unless the user asks for one. README.md describes how to release.
