# Progress towards 0.4.0 (beta)

Written so that a fresh session can go on from this file and AGENTS.md alone. Targets are never lowered. Evidence is in the commits, the tests and the runs on GitHub.

## The owner's latest decisions (the newest wins)
- Everything stays in 0.4.0, but without over-engineering: the rest in **2.5 to 5 hours of work from 16:50 UTC on 25 December**, spent on what a player sees or feels.
- While working, run only the tests of what changed. Everything (tests, all systems, packaged games) once per finished area and once before the release.
- New tests only for online play, saved data, match results or a bug that could come back. Looks, menus and models need a quick look at pictures.
- Measure once with enough matches. Work side by side, never wait for a run on GitHub. Models and presentation: research briefly, build, look, mend, go on.
- M2 and M3 only the biggest wins, and no restructuring of what works. Two things are never cut: **online matches stay in sync, and the final build passes everything**.
- Squads are edited only while a match is set up (Kick Off, or the break online), never from the main menu, and are kept for the club.
- Commit and push working steps often. **Never run a git command that can discard changes without committing first.**
- Do not publish until 0.4.0 is finished and the final build has passed everything. Then it may go out as a beta: the public repository and its token are there and checked.
- Taste in faces: attractive, neither too masculine nor childish, eyes not deep-set, forehead not too bare, eyebrows low and thick, good noses, cheeks, chins and mouths.

**Order:** online play and H to their end → X4 → G, M1 and W as one job → M3 → M2 with Y16 → L.

## Half done
- **O2, P2, X2** The packaged games play each other over Epic with Windows as host (run 51824197816, with four matches through the new break) and as guest (51824199960).
  Both must end with exit code 0. Online play is tried once more on the final build, because X4 changes the match.
- **H** Built, and the build with it is green (51823154126). Still to do: H6 a last look at keyboard, controller and contrast, H7 send the pictures of the looks,
  the home screen and each step online. The still `room:7` (rematch) used to stop in the shoot-out: mended in `Checks.cs`, look at it once.
- **X4** On the branch `claude/great-newton-i2a0lu` only (fea9b87), not on main: its golden hashes are the old ones. Defenders and keepers share `Awareness`
  (0.30 s down to 0.18 s by level), and a kicker's body misleads them (`KickFeint`). Goals hold (1.27 → 1.20 to 1.26 a match), but fouls fall from 1.47 to .7, penalties from
  .07 to .01 and yellow cards from .53 to .37, because most fouls came from slides that knew the kick too early. Diving in more often, or sooner, and more last-ditch slides
  do not bring them back. Next: mistimed standing tackles. Then measure S9, S11, S12, S13, T2, T6 and T7 once with `lab.yml`, set new golden hashes, merge, and tell the owner.
- **G** All ten footballers rebuilt: no hair outside the head, relaxed thumbs, no body through the shirt, a keeper's number that can be read. Seen in close-ups by day:
  eyebrows too thin, eyes too pale, the light-skinned faces (0, 2, 4, 6, 8) too much alike, eight bodies for ten outfield players so that two share a face, curls that look like scales.
  **Beards are not broken**: mask, shader and choice are those of 904f03b. One in nine has a short beard (3, 12 and 21 of 0 to 21), two in nine have stubble so faint
  that only a close picture shows it. It is only painted on, so it needs hairs and more strength.

## Not done
- [ ] O2 Players on different systems can invite, join and finish a match, on poor connections and when someone drops out
- [ ] P2 Everything tested on Windows and Linux runners, with full online matches between systems
- [ ] X2 The packaged game closes cleanly on Windows after online play
- [ ] H5 Ready, taking it back, both editing at once, leaving in the break, edits kept after a restart: tested, to be ticked with the packaged games
- [ ] H6 Every screen on keyboard and controller, colour-blind safe and readable, all menu tests pass
- [ ] H7 Pictures sent
- [ ] X4 Defenders react like people: reaction time and an error in reading a kick, by level. The targets for goals and clubs hold
- [ ] T6 Power shots from 18 m score within **5 points** of normal shots, counted over 4000 of each (200 are only good to 4 points). Last: 22.8% and 22.5%

**G Player models, W Broadcast feeling, M1 Picture.** Quality of FIFA 21's generic players on PC. No asset of EA, no real face, only free tools and sources that may be
distributed. Compare 20 close-ups and 10 full bodies, day and night, with 904f03b, name what is still missing, send the pictures.
- [ ] G2 At least **10 clearly different faces** (nose, lips, eyes, jaw, cheeks, brow, age), **no two starters of a team share one**
- [ ] G3 Skin with pores, colour variation, subsurface scattering, sweat that builds up. No plastic shine
- [ ] G4 At least **8 hair styles** without flat strokes or scales from the front, side or above, lower and thicker eyebrows
- [ ] G5 Wet eyes, natural blinking and gaze, clearly different neutral, effort, joy and frustration
- [ ] G6 At least **4 builds** with believable muscles, knees and hands
- [ ] G7 Fabric, folds that move with the body, clean hems, boots with studs, laces and stitching
- [ ] G8 The three worst moments of the animation on film mended
- [ ] W Watch a few full matches, pick the five things that bring it closest to a real broadcast in FIFA 21, tell the owner which and why, build them, send clips of before
  and after. They do not slow the game, get in the way or change results
- [ ] M1 Each with one picture before and after, its cost and a decision: indirect light (SDFGI, lightmaps, SSIL), reflection probes, TAA and FSR 2 against MSAA + SMAA,
  volumetric fog at night, subsurface scattering, anything else new in Godot 4.7 or 4.8
- [ ] No errors at 30, 60 and 120 fps. **Low no slower than now**, High at most **15% slower**

**M3 and M2, only the biggest wins**
- [ ] M3 The one or two largest costs of a picture, the start or the package
- [ ] M2 The tuning numbers of the computer player named or explained, overloaded lines split. **Match checksums identical before and after**
- [ ] Y16 The tests of the simulation, `tools/Lab` and the scripts looked through once for shortcuts

**L Release**
- [ ] L3 Releases, a short README and the credits in the public repository
- [ ] L9 Published with the workflow `publish.yml` (`run` is the final Build, `publish` last). The notes (`releases/v0.4.0.md`) say what was never tried on a real machine:
  the Mac above all

## Done
- **O3**: 20 full matches in a row between Windows and Linux on ARM64 over Epic, 5 of them on a poor line, every checksum the same on both (run 51815171305).
- **H1 to H4**: three looks tried, and the sash with the crest is in, because it alone is about the player's own club. Home screen, studio at the choice of teams,
  code, break, ready, rematch. A mode more is one line more.
- **Research**: FIFA 18 (`docs/fifa18.md`) and how FC 27 handles stats.
- **S Stats**: 44 players with permanent stats, positions, roles and strengths. Clubs even to within 46 to 54%, 85 against 75 scores 71%, goals within 5 to 8% of the baseline.
- **A Animation**: joint jerks 49 → 9 per player per minute, feet that slide 6.9 → 0.9, at least three forms of shots, tackles, falls and celebrations.
- **F, V, C**: 20 of 20 random close-ups without a fault, the five largest gaps in presentation closed, every move in the guide tested on keyboard and controller.
- **T Shooting**: power shot, free-kick and penalty markers, computers score 78% of penalties. Open: T6 after X4.
- **U Menus**: contrast 4.5 : 1, colours for colour blindness, every row with keyboard, controller and mouse.
- **P Pipeline**: Windows, macOS and Linux packages, within the free minutes of a private repository, no errors at 30, 60 and 120 fps.
- **Y Shortcuts**: checks that could pass on failure, swallowed errors and forced exits are gone, and two bugs behind them mended. What stays, and why, is said where it stands
  in the code (`Settings.Tested`, `Controls.Pretended`, `Foresight.Blind`).
- **X Code review**: late answers from Epic (X1), a file for a match that came apart (X3), pinned images and actions (X5).
- **Security**: false clocks in packets and a host who sends another match than the agreed one are refused, and whoever does not take a kick within 15 seconds has it taken by
  the computer, each with a test. The build fails if a token gets into a package. No key or token in the repository, its history or
  the logs. The game itself holds Epic's client keys, as Epic intends, and they allow no more than a player needs.
- **L**: licences, credits, privacy, first launch, no free code signing to be had.

## Left out, and why
- M4 (new voices, fonts, recordings) and "nothing from before 2026": dropped by the owner.
- Proof on Apple's processors: not asked for any more. The Mac package is built and named as untested.
- Tournament, career, transfers, player growth, card packs, substitutes: not wanted.

## Rules
Ask before anything that costs money, submits to a store, deletes branches or changes who can see a repository. Keys never in the repository or the chat. Epic's SDK never in
the repository or a public artifact. Learn from how FIFA plays and feels, copy nothing of it. The simulation stays deterministic. A tested number that moves on purpose is
measured anew and named. If a target looks wrong, say why and propose a better one, but do not change it without asking.

Baseline (69a3a76), 400 matches with 4-minute halves: goals 1.35, xG 0.96, shots 9.86, corners 1.45, fouls 1.53, penalties .07. Goals of the old rules with today's
generator: 0.99, 1.32, 1.72, 2.05 at 3, 4, 5 and 6 minutes a half.
