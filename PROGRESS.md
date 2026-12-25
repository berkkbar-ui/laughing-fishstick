# Progress towards 0.4.0 (beta)

Done, not done, and why. Targets are never lowered. Evidence is in the commits, the tests and the runs on GitHub. While working, only the tests of what changed are
run; everything (tests, all systems, packaged games) once per finished area and once before the release.

**Order now:** H with online play → X4 → G, M1 and W as one job → M3 → M2 with Y16 → L.

## Not done
### Online play
- [ ] O2 Players on different systems can invite, join and finish a match, on poor connections and when someone drops out
- [ ] O3 **20 full matches in a row between Windows and Linux on ARM64** without a desync, also on poor connections
- [ ] P2 Everything tested on Windows and Linux runners, with full online matches between systems
- [ ] X2 The packaged game closes cleanly on Windows after online play (the cause is mended, the package still to be tried)

### H Home screen, and playing a friend online
- [x] H1 Three looks tried: the club's sash and crest, tiles, a ball in a studio. The sash is in: it is the only one that is about the player's own club
- [x] H2 A home screen of its own with Kick Off, Play online and Settings. Players stand in a studio at the choice of teams
- [x] H3 Open a match, share the code, a break in which both edit their squads, ready, rematch or back
- [x] H4 A mode more is one line more. All art is ours
- [ ] H5 Squads can be edited only while a match is set up: at Kick Off, or in the break once both are there. Ready locks the squad and can be taken back until the other
  is ready. Each sees whether the other is editing or ready. Edits are kept for the club, online and offline, also after a restart. Both machines start with the same squads
- [ ] H6 Every screen on keyboard and controller, colour-blind safe and readable (U1, U2), all menu tests pass
- [ ] H7 Pictures sent: the looks, the home screen, each step of online play

### X4 Defenders react like people (changes match results on purpose)
- [ ] `Smothers()` uses the direction of a kick as soon as the wind-up starts. Reaction time and an error in reading it, by level. Then S9, S11, S12, S13, T2, T6 and T7 again
- [ ] T6 Power shots from 18 m score within **5 points** of normal shots. Counted over 4000 of each, because 200 are only good to 4 points. Last: 22.8% and 22.5%

### G Player models, W Broadcast feeling, M1 Picture: one job, one set of pictures
Quality of FIFA 21's generic players on PC. No asset of EA, no real face, only free tools and sources that may be distributed.
- [ ] G2 At least **10 clearly different faces**, **no two starters of a team share one**
- [ ] G3 Skin with pores, colour variation, subsurface scattering, sweat that builds up. No plastic shine
- [ ] G4 At least **8 hair styles** without flat strokes or scales, lower and thicker eyebrows
- [ ] G5 Wet eyes, natural blinking and gaze, different neutral, effort, joy and frustration
- [ ] G6 At least **4 builds** with believable muscles, knees and hands
- [ ] G7 Fabric, folds, clean hems, boots with studs, laces and stitching
- [ ] G8 The three worst moments of the animation on film mended
- [ ] W The five things that bring it closest to a real broadcast, chosen by watching. They do not slow the game, get in the way or change results
- [ ] M1 Each with one picture before and after, its cost and a decision: indirect light (SDFGI, lightmaps, SSIL), reflection probes, TAA and FSR 2 against MSAA + SMAA,
  volumetric fog at night, subsurface scattering, anything else new in Godot 4.7 or 4.8
- [ ] No errors at 30, 60 and 120 fps. **Low no slower than now**, High at most **15% slower**
- [ ] Pictures and clips sent

### M3 and M2, only the biggest wins
- [ ] M3 The one or two largest costs of a picture, the start or the package
- [ ] M2 The tuning numbers of the computer player named or explained, overloaded lines split. **Match checksums identical before and after**
- [ ] Y16 The tests of the simulation, `tools/Lab` and the scripts looked through once for shortcuts

### L Release
- [ ] L3 Releases, a short README and the credits in the public repository (it exists)
- [ ] L9 0.4.0 published as a beta once the final build has passed everything. The notes say what was never tried on a real machine: the Mac above all

## Done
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
Ask before anything that costs money, submits to a store, deletes branches or changes who can see a repository. Keys never in the repository or the chat. Learn from how
FIFA plays and feels, copy nothing of it. The simulation stays deterministic. A tested number that moves on purpose is measured anew and named.

Baseline (69a3a76), 400 matches with 4-minute halves: goals 1.35, xG 0.96, shots 9.86, corners 1.45, fouls 1.53, penalties .07. Goals of the old rules with today's
generator: 0.99, 1.32, 1.72, 2.05 at 3, 4, 5 and 6 minutes a half.
