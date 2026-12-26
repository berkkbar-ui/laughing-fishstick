# Football Kick Off

An 11-a-side football game: a deterministic simulation in C# (.NET 11) and a Godot 4.8 .NET front end. Real football decides what is right. FIFA 18 is the level to reach in look, feel and presentation, FIFA 13 the least that will do. This file replaces every older set of instructions. PROGRESS.md says where the work stands.

## What the owner wants kept
- No money and no paid or larger runners.
- No force-push, no deleted branches, no uncommitted work thrown away, no change to who can see the repository.
- No test loosened, skipped or deleted, and no target lowered. When an intended change moves a measured value, measure it anew and say so.
- Online matches stay in sync. Say so whenever match results change.
- No keys and nothing of Epic's SDK in the repository, in public files or in a chat.
- No EA assets, no real clubs, brands or players' faces, no reference pictures in the repository. Only free sources that allow passing on. Each one goes into CREDITS.txt, and its licence into the packages (`tools/package.py`).
- No frame rate claimed for a real PC: the machines here have no graphics card.
- What is refused stays refused. Nobody works around it.
- Short, plain messages that say what failed and what was not tried. The owner plays on a Windows laptop with a keyboard.

## Judging pictures
Tests cannot see. After every change that shows, draw it, look at it close up and next to what it was, and be harder on it than the owner would be.
- **Faces**: grown men who differ as people do, good-looking, of natural length. Not squashed, childish, waxy or related to each other. If a face is wrong, look for the cause in its base and not in its details.
- **Bodies**: necks and shoulders as they are measured on people: chin to collarbone about 5.5 % of a man's height, the shoulders 82 % of it above the ground. No hand inside another hand, an arm or a chest: `--scenarios=Arms` measures it.
- **Menus and match display**: they look like FIFA 18, made anew and without anything of EA's. A stadium at night out of focus, narrow tall type with headings in capitals, tabs in a row, white rows by turns, dark panels without their upper right corner, plates with leaning ends. What is chosen is lime on navy. In a match: clock, clubs and score on one dark plate at the upper left, name plates in the lower corners, the radar between them.
- **Movement**: weight on a foot that stays where it stands, no deep squats at speed, no limp hands. Judge it by a film and not by a still.

## Layout
- `src/FootballSim.Core`: the match, in metres and seconds at 120 ticks a second. `Match` is one partial class with one file per subject: Match (state and tick), Rules, Physics, Kicking, Assistance (what helps a person's passes to arrive), Contacts, Tackles, Control, Skills, Keeper, Vision, Tactics, Coaching (orders and changes during a match), Decisions, Restarts, SetPieces, Penalties, State (copies and checksums). `Netplay` plays a match over a network, `Recording` keeps one that came apart, `Lobby` and `Room` bring two people and their teams together, `Wan` is a bad line for tests. `Ratings` says what a player is, `Squads` reads the clubs from `Squads.txt`. Grep for `Stat.Name` to see what a stat does.
- `src/FootballSim.Tests`: tests by subject, `Scenes.cs` sets up situations. `new Match(seed)` plays with men who are 75 at everything, so that a test measures the game and not one player.
- `src/FootballSim.Online`: Epic Online Services. Needs Epic's SDK (`tools/sdk.py`). `tools/Online` and the workflow `epic.yml` try it between two machines.
- `godot`: what is seen and heard, and the buttons.
  - `Game.cs` runs the stages, `Controls.cs` reads the buttons, `Online.cs` leads from the menu to a match against another machine.
  - `Footballers`: Athlete is one man, one file per subject: Look (who he is, body, head and kit), Frame (one tick of the match as he needs it), Pose (the order in which a pose comes about), Gait, Moves, Balance, Reach, Feet, Company, Signs, Face, Readings. Rig puts the pose on the skeleton, Motion reads the clips, Cast holds all the men, Officials the referees, Touchline the benches.
  - `Broadcast`: Tape records what is shown, Director and BroadcastCamera choose the pictures, Reel the replays, Foresight plays a copy of the match a moment ahead so that bodies can prepare, Sight draws where a set piece is heading, Studio is where teams are chosen.
  - `Interface`: Palette holds all colours and Painter all shapes and type. Menu draws rows and pages, with one file per page in `Screens`. Hud is the match display: HudPlay for what stays on, HudStory for what comes and goes.
  - `Ground` is the stadium and its crowd, `Sound` what is heard, `Checks` the runs that test the game.
- `tools/blender` makes every model, texture and clip, `tools/fonts.py` the fonts, `tools/Lab` measures matches, `tools/package.py` and `tools/publish.py` pack and publish.
- `docs`: `guide.md` goes to the players, `multiplayer.md` explains online play, `realism.md` holds the measurements of real football with their sources.

## Rules of the simulation
- Core never refers to Godot. Presentation reads a match and writes to it only through `Command`. An online match goes back a few ticks many times a second, so whatever remembers something from tick to tick must follow `Tape.Rewind`.
- The same `MatchSetup` and commands give the same match on every processor: `DetMath` and `MathGame`, never `MathF.Sin`, `Vector2.Lerp` and the like, and chance only from the match's own generator.
- A tick allocates nothing. New state in `Match`, `Player`, `TeamState` or `TeamStats` must be copied by `Snapshot` and `Restore`.
- The computer plays through the same kicks, contacts and limits as a person. Difficulty changes its reactions and judgement, not physics.
- After any change to gameplay, packets, `Command` or `Squads.txt`, raise `Netplay.Protocol`. Replace the golden hashes in `Determinism.cs` only for an intended change to gameplay.
- Targets, by the Lab: 0.94, 1.22, 1.61 and 1.90 goals a match at 3, 4, 5 and 6 minutes a half, every club with 45 to 55 % of the goals, a team rated 85 with 60 to 75 % of them against one rated 75. At whatever a stat controls, 90 clearly beats 60.

## Code
One subject per file, one fact in one place, no dead code, no duplicates, no error swallowed. A constant says its unit and where it comes from, or that it was tuned by feel. A comment says why, in plain words. A change that only tidies keeps every checksum and every picture.

## Checks
~~~sh
dotnet test --project src/FootballSim.Tests -c Release --output Detailed      # --filter-class "*Tackling" for one subject
dotnet build godot/FootballKickOff.csproj
godot --headless --path godot --import
godot --headless --fixed-fps 30 --path godot -- --smoke
godot --headless --path godot -- --scenarios                                  # --scenarios=Everyone,Tackles for some of them
~~~
- While working, run what a change touches. Before a merge, run everything. The scenarios can be shared out among several processes.
- Whatever the engine or the game reports as an error fails a check (`Errors` in `Checks/Checks.cs`), and `tools/test_publish.py` keeps commands out of the workflows that would hide a failure.
- `godot --path godot -- --stills=live:900,goal:200 --seed=5` saves pictures to the user data folder; `Checks/Stills.cs` lists the views and options. `--flat` draws only the interface and `--studio` only the men, both far quicker than the whole stadium.
- `--film=turn:1,shot:2` saves every picture of such a move (`Checks/Film.cs`). It takes 4 GB of memory, so run two at most.
- `dotnet run -c Release --project tools/Lab -- play 200 240` reports goals, shots and passes, `-- clubs` every pairing of clubs, `-- rated 85 75` the weight of ratings, `-- speed` the cost of a tick, `-- passes 20 0` what becomes of a person's passes with the eight directions of a keyboard, to open, marked and hidden men (`-- passes 20 10` with a stick). With 40 matches goals are only good to a fifth; expected goals settle sooner. The workflow `lab.yml` does several runs at once.
- `threading/worker_pool/max_threads` in `project.godot` stays at 4 or more: with fewer, Godot 4.8 can wait for itself for ever, at the first picture or while closing.

## Assets
Run `python tools/blender/sources.py` once, then the script of the asset (Python 3.13 with `bpy`, `numpy`, `scipy` and `pillow`). Each script's docstring says what it reads and writes.
- **Heads** (`heads.py`): 28 heads cut from Microsoft's Rocketbox men, with eyes made anew, four expressions, and textures for skin, relief and hair. `MEN` in `sources.py` lists them.
- **Bodies** (`footballer.py`): ten bodies in kit, two of them goalkeepers. All have the first body's neck, so that every head fits every body. `mesh.py` holds what both scripts use. A change to the collar means building bodies first and heads after.
- `kit.py` holds the layout of the kit sheet, which `cloth.gdshader` repeats. `textures.py` draws the kits, `folds.py` simulates their folds, `crowd.py` makes the spectators, `venue.py` and `grass.py` the ground, `backdrop.py` the stadium behind the menus.
- Clips are edited in `Motions.blend` and written by `motions.py -- export`.
- Instance uniforms share one table for all materials of a mesh: give each name its own `instance_index`.
- Commit the `.import` and `.uid` files, not `.godot`, `.build` or `build`. Clubs, players, sponsors and badges are invented.

## Branches
Work on a branch. `build.yml` tests, exports and tries every push to main and can be started by hand on a branch. Merging into main and publishing need the owner's word. No pull request unless the owner asks for one. README.md describes how to release.
