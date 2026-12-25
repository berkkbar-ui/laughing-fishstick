# Football Kick Off

Football Kick Off is an 11-a-side football game for Windows with the controls and the presentation of a television match: walk-out, line-ups, replays from several angles, cards, statistics and a stadium that reacts. Play the computer at four levels or a friend on the same machine, over halves of 3, 4, 5 or 6 minutes. Under the picture runs a deterministic simulation at 120 steps a second, in which every pass, shot, tackle and save is a timed physical contact with a ball that drags, spins, bounces and rolls as measured ones do.

[Download the latest release](https://github.com/berkkbar-ui/laughing-fishstick/releases)

![A match in progress](https://raw.githubusercontent.com/berkkbar-ui/laughing-fishstick/main/docs/match.jpg)

Extract the whole ZIP to a writable folder and start FootballKickOff.exe. It needs the files next to it. The executable is not signed, so Windows may ask before it starts.

## Controls

The gamepad layout is that of the FC and FIFA series. The keyboard has the same buttons. Every key can be changed in the settings.

| Button | In possession | Defending | Player 1 | Player 2 |
|---|---|---|---|---|
| Left stick | Move and aim | Move | W A S D | Arrows |
| A | Pass | Contain | K | Num 2 |
| B | Shoot | Tackle | L | Num 6 |
| X | Lob, cross when wide | Slide tackle | J | Num 4 |
| Y | Through ball | Keeper comes out | I | Num 8 |
| LB | Send a team-mate on a run | Change player | U | Num 7 |
| RB | Finesse and driven kicks | Second man presses | O | Num 9 |
| RT | Sprint | Sprint | Shift | Num 0 |
| LT | Shield the ball | Jockey | Space | Num . |
| Right stick | Skill moves | Change player that way | T F G H | Home Del End PgDn |
| D-pad left, right | More cautious, more attacking | The same | 2, 4 | Num * and + |
| D-pad up, down | Quick tactics | The same | 1, 3 | Num / and - |

Hold a kick longer for more power. A kick pressed before the ball arrives is played first time.

| Combination | Result |
|---|---|
| LB + A | Pass and go |
| RB + A, RB + X, RB + Y | Driven pass, bouncing lob, threaded through ball |
| LB + X, LB + Y | Early cross, lofted through ball |
| X twice, three times | Low cross, cross along the ground |
| RB + B, LB + B | Finesse shot, chip |
| LB + RB + B | Power shot: a longer backswing, in which the ball can be taken away, then much faster and less exact |
| B then B | Low shot, with RB as well |
| B then A, X then A | Fake shot, fake cross |
| Right stick flicked sideways, held sideways, up, down | Feint, ball roll, stepover, drag back |
| LB + right stick, RT + right stick | Spin, long touch that way |
| RB tapped, RB held as the ball arrives | A team-mate comes short, the ball runs through |
| Tackle held, slide tackle again | Pull the shirt, get up early |

| Set piece | Controls |
|---|---|
| Free kick and corner | The left stick aims and the right stick moves the start of the run-up. B shoots, LB + B shoots hard, X crosses, A plays it short. LT calls a man short and LB takes over a man in the box. During the run-up the left stick bends the ball. A marker on the goal line and dots along the first third of the way show where it is heading, and the marker is as wide as the ball may stray: the harder, the wider. |
| Wall | Y jumps, A sends a man out, RB creeps forward, LT and RT move it sideways. |
| Penalty | The right stick chooses the run-up. Left stick forward starts it and then aims, LT slows it, RT speeds it up, B shoots: held longer it goes harder and higher, held too long the aim suffers. The marker shows both. It is hidden when two play at one screen. The keeper moves with the left stick and dives with the right one. |

D-pad up offers the offside trap, wingers swapping sides, a team press and a centre-back going forward. D-pad down offers counter-attack, possession, high pressure and long ball. The next press on the D-pad picks one.

A skips scenes and replays. Start or Escape pauses. With one gamepad in a two-player match, player 2 holds it. The number pad needs Num Lock.

## Online

Play online leads to a match against somebody on another machine, whatever system either of you has. Choose your club and squad. Then one opens a match and passes on the code, and the other enters or pastes it. Both need the same version of the game.

The bars at the top right show the time a button takes to the other side and back. The menu does not stop an online match, and a scene is skipped when both press A. If the other one leaves or his line fails for six seconds, the computer plays on for him.

Online play runs over Epic Online Services. Epic sees your internet address and a number that it makes up for your device. The game sends no name, and the other player does not see your address.

## Players

Every player has the same stats in every match: 29 of them from 1 to 99 behind six main ones, or 12 for a goalkeeper, one to three positions with an overall for each, a role and up to two special strengths. The squad screen, reached from the menu, shows them all. Enter or A picks two players who change places, and left and right change a role. Out of position a player is worth less and strays from where he should be. Stats set how far, how fast and how exactly he does things. They never decide the outcome of a duel by themselves.

The clubs are in src/FootballSim.Core/Squads.txt, which explains itself.

## Development

You need the .NET SDK 11.0.101, Godot 4.8 .NET and, to export, its Mono templates.

~~~sh
dotnet test --project src/FootballSim.Tests -c Release
dotnet build godot/FootballKickOff.csproj
godot --headless --path godot --import
godot --path godot
~~~

AGENTS.md describes the layout, the rules of the code, the checks and the asset pipeline. docs/multiplayer.md describes online play. It needs Epic's SDK and keys, without which the game builds all the same.

## Releases

Use the same process for every version. The Windows Kick Off workflow builds, tests and packages the Windows ZIP on every push to main. Only the verified release workflow publishes to GitHub Releases, and it publishes that CI build, never a local one.

1. Set application/config/version in godot/project.godot to the new semantic version. Update the changelog, test the game and push the tested commit to main. Wait for Windows Kick Off to pass on it.
2. Download the FootballKickOff-VERSION-win64 artifact from that run and test the extracted build. Prepare FootballKickOff-VERSION-source.zip and FootballKickOff-VERSION-QA.zip in one directory. Include editable assets in the source and the verification report, screenshots and test logs in QA.
3. At that tested commit, run `python tools/publish.py stage DIRECTORY` with an authenticated GitHub CLI. The tool downloads the Windows ZIP of the successful run into DIRECTORY and records the run and its SHA-256. It refuses a different Windows ZIP already there. It stages the source and QA ZIPs as Git blobs without committing binaries into source history. Merge the publishing files promptly because unattached staging blobs are temporary and workflow artifacts expire after 90 days.
4. Write releases/vVERSION.md with sections named ## Changelog, ## Benchmarks and ## Known limitations. Include units, test conditions, checksums and limitations. Review the generated releases/publish.json and commit the two release files. Keep the tested source unchanged. Run `python tools/publish.py check` to try everything short of publishing.
5. Merge to main. The publishing workflow checks that the Windows ZIP comes from a run that passed every test on the tested commit, checks sizes, SHA-256 and ZIP integrity, checks the game files against the tested commit, tags the publishing commit on main and publishes all three files. Semver suffixes such as -alpha become prereleases. It verifies the published archives over anonymous HTTPS. Never move published tags, replace older releases or reuse a version. Confirm the action summary and public release before announcing it.

Run `python tools/test_publish.py` after changing the tool. It uses a fake GitHub CLI and publishes nothing.

CREDITS.txt lists outside sources and their licences.
