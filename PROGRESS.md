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
- **Faces:** they should look like FIFA 21's made-up players, from pictures found on the web that never go into the repository. No model or texture of EA, no copy of one face.
  About half soft and youthful, half balanced, **none rugged**: a gentle brow, a slim jaw, a relaxed mouth, a bit of cheekbone, a clear chin, natural skulls of
  different length and width, short athletic necks. They differ by eyes, nose, lips, length, skin tone, freckles or moles, brows, hair and beard, not by heavy bones.
  Eyes: the lower lid touches the iris, the upper covers a little of it, calm whites. Beards of fine hairs over a soft shadow, soft hairlines, brows in the hair's colour.
- **M1 in this order, with Godot 4.8:** vibration of the controller for shots, tackles, the post and goals, with a setting to turn it off; bounced light; contact shadows under feet
  and ball; the stadium in the reflections of ball and boots; calmer edges on hair, nets and lines (TAA or FSR 2, no trail behind the ball); sound from where it happens;
  light beams and haze at night. Add what else brings it closer to FIFA 18, leave out what does not, blurs the ball or costs too much, and say why. Expensive ones only on High,
  Low no slower, results unchanged. Pictures before and after: match camera, close-up, night.

**Order:** heads (G) → W → M1 → M3 → M2 with Y16 → L.

## Half done
- **G** Heads are built from bone points (`POINTS` and `BONES` in `footballer.py`) on a softened MakeHuman head, eyes from the opening of the lids, looks of each player
  in `Looks` (`Athlete.cs`). The eyes' vertical axis was upside down (gaze, shadow of the lids, lower teeth): mended in `eye.gdshader`. Still to do: the new skull shapes on all
  twelve, long hair up close, gaze at low and high balls and blinking in a match, all twelve in kit, a match picture and a replay close-up for the owner, then a trial of a
  sharper texture for the face, G3, G5, G7, G8 and the cost of a picture on Low and High.
  Last round for the faces: shorter, faded sides and different haircuts, thicker and slightly lower brows, upper lids a little lower (face 1 above all), a wider beard that
  fades out on the cheeks and joins the sideburns, no lumps on the ginger player's cheek and no dark specks at his mouth, none rugged. If nothing is clearly broken
  in the match pictures after that, the faces are finished.
  **Very last points for the faces** (then match pictures: normal camera, replay close-up, night, and they are finished): thicker, darker brows in the own hair's
  colour, never reddish on black hair; the lean of jaw and mouth halved and to different sides; no smudges under the hairline of face 10; dark beards that stay dark to the
  chin (7, 11, 9); no dark specks at the mouth, no white ones under the eyes; thinner lips on four.
- **W** Built, but never looked at or tested: coaches and substitutes beside the pitch, supporters who react, goals and replays told differently, facts during play.
  To do: pictures, smoke test, scenarios, cost, clips of before and after.

## Not done

**G Player models, W Broadcast feeling, M1 Picture.** Quality of FIFA 21's generic players on PC. No asset of EA, no real face, only free tools and sources that may be
distributed. Compare 20 close-ups and 10 full bodies, day and night, with 904f03b, name what is still missing, send the pictures.
- [x] G2 At least **10 clearly different faces** (nose, lips, eyes, jaw, cheeks, brow, age), **no two starters of a team share one**
- [ ] G3 Skin with pores, colour variation, subsurface scattering, sweat that builds up. No plastic shine
- [x] G4 At least **8 hair styles** without flat strokes or scales from the front, side or above, lower and thicker eyebrows
- [ ] G5 Wet eyes, natural blinking and gaze, clearly different neutral, effort, joy and frustration
- [x] G6 At least **4 builds** with believable muscles, knees and hands
- [ ] G7 Fabric, folds that move with the body, clean hems, boots with studs, laces and stitching
- [ ] G8 The three worst moments of the animation on film mended
- [ ] W Watch a few full matches, pick the five things that bring it closest to a real broadcast in FIFA 21, tell the owner which and why, build them, send clips of before
  and after. They do not slow the game, get in the way or change results
- [ ] M1 The seven points above, each in the game or with a short reason why not, one picture before and after and its cost
- [ ] No errors at 30, 60 and 120 fps. **Low no slower than now**, High at most **15% slower**

**M3 and M2, only the biggest wins**
- [ ] M3 The one or two largest costs of a picture, the start or the package
- [ ] M2 The tuning numbers of the computer player named or explained, overloaded lines split. **Match checksums identical before and after**
- [ ] Y16 The tests of the simulation, `tools/Lab` and the scripts looked through once for shortcuts

**Bugs**
- [x] A penalty taken by the computer for somebody who waits 15 seconds kept none of its aim: the idle stick pulled it back to the middle. Mended, with a test
- [ ] **With W:** the last replay of every goal does not show the goal. `Tape` keeps 1440 ticks, `LowReplay` starts some 1610 after the goal and goes back to 97 before it, and the
  second half of `ShotReplay` is missing too. Keep the pictures of the goal, or record long enough, whichever is simpler without much more memory. It has to work online and for
  goals from penalties and free kicks. A small test that every replay really has its pictures. Then a clip of one goal with all three replays for the owner
- [ ] **With W:** measure what coaches and substitutes cost on Medium and High, and show fewer if it is too much
- [ ] Raise `Netplay.Protocol` once before the final build: the penalty changes matches

**L Release**
- [ ] L3 Releases, a short README and the credits in the public repository
- [ ] L9 Published with the workflow `publish.yml` (`run` is the final Build, `publish` last). The notes (`releases/v0.4.0.md`) say what was never tried on a real machine:
  the Mac above all

## Done
- **O3**: 20 full matches in a row between Windows and Linux on ARM64 over Epic, 5 of them on a poor line, every checksum the same on both (run 51815171305).
- **H1 to H4**: three looks tried, and the sash with the crest is in, because it alone is about the player's own club. Home screen, studio at the choice of teams,
  code, break, ready, rematch. A mode more is one line more.
- **O2, P2, X2, H5 to H7**: the packaged games played each other over Epic with Windows as host and as guest, four matches with the squad break stayed the same on both, and
  every game ended with exit code 0 (runs 51824197816 and 51824199960). The test program crashed once, because it ended itself while Epic's service was running: mended. The
  pictures are sent. Online play is tried once more on the final build, because X4 changed the match.
- **X4**: defenders need 0.30 s down to 0.18 s by level to see a kick, and misread some. Close to goal they guess instead. It changes match results on purpose: goals .94, 1.22,
  1.61 and 1.90 at 3 to 6 minutes a half (at most 8% under the baseline), clubs 45.1% to 50.3%, 85 against 75 72.7%, penalties 77%, fouls 1.34 instead of 1.47.
- **T6**: 23.0% of normal and 20.9% of power shots from 18 m go in, over 4000 of each.
- **Research**: FIFA 18 (`docs/fifa18.md`) and how FC 27 handles stats.
- **S Stats**: 44 players with permanent stats, positions, roles and strengths. Clubs even to within 46 to 54%, 85 against 75 scores 71%, goals within 5 to 8% of the baseline.
- **A Animation**: joint jerks 49 → 9 per player per minute, feet that slide 6.9 → 0.9, at least three forms of shots, tackles, falls and celebrations.
- **F, V, C**: 20 of 20 random close-ups without a fault, the five largest gaps in presentation closed, every move in the guide tested on keyboard and controller.
- **T Shooting**: power shot, free-kick and penalty markers, computers score 78% of penalties.
- **U Menus**: contrast 4.5 : 1, colours for colour blindness, every row with keyboard, controller and mouse.
- **P Pipeline**: Windows, macOS and Linux packages, within the free minutes of a private repository, no errors at 30, 60 and 120 fps.
- **Y Shortcuts**: checks that could pass on failure, swallowed errors and forced exits are gone, and two bugs behind them mended. What stays, and why, is said where it stands
  in the code (`Settings.Tested`, `Controls.Pretended`, `Foresight.Blind`).
- **X Code review**: late answers from Epic (X1), a file for a match that came apart (X3), pinned images and actions (X5).
- **Security**: false clocks in packets and a host who sends another match than the agreed one are refused, and whoever does not take a kick within 15 seconds has it taken by
  the computer, each with a test. The build fails if a token gets into a package. No key or token was found in the repository, its
  history or the logs of the two builds searched. The game itself holds Epic's client keys, as Epic intends, and they allow no more than a player needs.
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
