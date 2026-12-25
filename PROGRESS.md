# Progress towards 0.4.0 (beta)

**Nothing after 79ffa62 (main) has been through Build, the full test suite, the smoke test or packaging.**

Written so that a fresh session can go on from this file and AGENTS.md alone. Targets are never lowered. Evidence is in the commits, the tests and the runs on GitHub.

## The owner's direction (26 December 2026, 00:31 in Istanbul; wins over everything below)
**The goal is real-life realism.** It should look, move, sound and play like real football on television. FIFA 18 is the benchmark for the whole game, faces and TV
presentation included; this replaces FIFA 21 in the older notes. Real life decides what is right: faces, bodies, movement, ball flight, light, sound, tactics. FIFA 18 decides
the level to reach and how it should feel to play. "Good for a small project" is not enough. Say honestly where the game is still below it.

**Research in detail before building.** Not from memory, no guessed numbers. For each area several good sources, compared, with the link, the finding and what it means here. Say
what could not be found, and which blocked site to allow.
- Faces: real proportions of men aged 19 to 26, front, three-quarter and side; what makes a face look 23 and not 14 or 40 (jaw, chin, cheeks, brow, eyes, skin); then how
  FIFA 18's ordinary players without a face scan look close up and from the match camera.
- Skin, eyes, hair: how real-time games render them, and what Godot 4.8 can do.
- Movement: how real footballers sprint, brake, turn, shoot, tackle, fall and celebrate, and how FIFA 18 shows it.
- Ball and play: real speeds, spin, bounce, shots, passes and goals per match, against ours.
- Broadcast: real footage and FIFA 18: camera height and angle, cuts, replays, graphics, crowd, stadium light by day and at night.
- Sound: crowd, ball, whistle, timing of the commentary.
- `docs/fifa18.md` is the old research: check it, correct it, do not rely on it.
- Then one short list: real life, FIFA 18, ours, how big the gap is, ranked by what a player notices most. Fix from the top. Research deeply, but build only what can be seen,
  heard or felt.

**How to judge the work.** Side by side with real photos or footage and FIFA 18, same angle and similar light; faces also three-quarter, in the match and in a replay, never only
from the front. Would someone take this for a real person, or a real match, at first glance? If not, say why and what changes. "Better than before" is not enough. If an approach
fails twice, change the approach, not the numbers. Show pictures or clips before a change is carried over to everything.

**Still off limits.** Learn from FIFA and real people, but copy no EA assets, no real player's face, no real clubs or brands. Reference pictures never go in the repository. Match
results stay deterministic, online matches stay in sync, Low gets no slower.

**First answer, before building:** what was checked and what was false, the ranked list, whether the MakeHuman heads stay or what replaces them, what to cut from 0.4.0, what is
needed from the owner. That the four newest faces are too childish and their proportions about right is only the last session's opinion: judge them anew from new pictures.

## The owner's earlier decisions (the newest wins, where the direction above does not say otherwise)
- Everything stays in 0.4.0, but without over-engineering: the rest in **2.5 to 5 hours of work from 16:50 UTC on 25 December**, spent on what a player sees or feels.
- While working, run only the tests of what changed. Everything (tests, all systems, packaged games) once per finished area and once before the release.
- New tests only for online play, saved data, match results or a bug that could come back. Looks, menus and models need a quick look at pictures.
- Measure once with enough matches. Work side by side, never wait for a run on GitHub. Models and presentation: research briefly, build, look, mend, go on.
- M2 and M3 only the biggest wins, and no restructuring of what works. Two things are never cut: **online matches stay in sync, and the final build passes everything**.
- Squads are edited only while a match is set up (Kick Off, or the break online), never from the main menu, and are kept for the club.
- Commit and push working steps often. **Never run a git command that can discard changes without committing first.**
- Do not publish until 0.4.0 is finished and the final build has passed everything. Then it may go out as a beta: the public repository and its token are there and checked.
- **Faces (21:35 UTC, replaces everything before).** The new skin, eyes, hair and shaved head stay, they are the best so far. The faces became **too long**:
  about the length and width of "soft" (9fac439), measured on the same three-quarter picture, with the bigger eyes. Shorter between nose and chin above all: a shorter upper lip
  and a lower, smaller chin. Hairline to brows, brows to nose and nose to chin about equal. Rounder and more compact, not wide and blocky, and the skull not tall and narrow.
  Most medium, some short and round, only one or two slightly long. **Young again, 19 to 26:** the fold beside the nose almost gone at rest and only there when they smile or
  shout, fuller and smoother cheeks, no hollows under the eyes or beside the mouth. Ginger player: a soft, even blush and his freckles back.
  Still valid: features larger than in soft, jaw and ear closer to the front, soft cheekbone, pores, lips that blend in and differ in size, no hard edge from ear to jaw,
  a small natural expression each, friendly flat brows, jaws not all leaning to one side. Nobody rugged. No asset of EA, no copy of one real face.
  **Show soft, new and fixed of four players (6, 1, 0, 9), front and three-quarter, before the other eight.**
- **M1 in this order, with Godot 4.8:** vibration of the controller for shots, tackles, the post and goals, with a setting to turn it off; bounced light; contact shadows under feet
  and ball; the stadium in the reflections of ball and boots; calmer edges on hair, nets and lines (TAA or FSR 2, no trail behind the ball); sound from where it happens;
  light beams and haze at night. Add what else brings it closer to FIFA 18, leave out what does not, blurs the ball or costs too much, and say why. Expensive ones only on High,
  Low no slower, results unchanged. Pictures before and after: match camera, close-up, night.

**Order:** heads (G) → W → M1 → M3 → M2 with Y16 → L.

## Half done
- **G** Faces 6, 1, 0 and 9 (players 5, 7, 10, 11) are rebuilt: shorter, with even thirds and without folds. The owner has not seen them yet. By the last session's own judgement
  they are now too childish: heavy lower cheeks, a vague jaw and chin, a big forehead. The other eight models come from an older script but already use the new skin, so the set
  does not match. Numbers tuned on a MakeHuman head mended one thing and broke another every round, so ask first whether that way can work at all. Where: `POINTS`, `BONES`,
  `SHORTER` and `gather` in `footballer.py`, `Looks` in `Athlete.cs`. Afterwards: gaze at low and high balls and blinking in a match, G3, G5, G7, G8, the cost on Low and High.
- **W** Built: coaches and substitutes beside the pitch, supporters who react, goals and replays told differently, facts during play. The scenarios Networked, Highlights, Fouled
  and Replays passed while it was built, on older commits. To do: smoke test, pictures, cost, clips of before and after.
- **M1** Built, but never tested or listened to: vibration of the controller with its setting (`Rumble.cs`), sound from where it happens (`StadiumAudio.cs`, `Crowd.cs`). Contact
  shadows were there already (`Shade.cs`). The other four points are not begun.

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
- [x] The last replay of a goal did not show it. The reel keeps its pictures now, and the scenario Replays compares them with what was live (e1f0007)
- [ ] **With W:** a clip of one goal with all three replays for the owner
- [ ] The game can hang when it is closed, seen often with `--stills`. Start at `Closing` in `Game.cs`. Suspected, not proven: it quits while shaders still compile
- [ ] **With W:** measure what coaches and substitutes cost on Medium and High, and show fewer if it is too much
- [x] `Netplay.Protocol` raised to 8, because the penalty changes matches
- [ ] Goals and balance of the clubs measured again: the figures below are older than the penalty
- [ ] Epic run again on the final build: see O2

**L Release**
- [ ] L3 Releases, a short README and the credits in the public repository
- [ ] L9 Published with the workflow `publish.yml` (`run` is the final Build, `publish` last). The notes (`releases/v0.4.0.md`) say what was never tried on a real machine:
  the Mac above all

## Done
- **O3** (before X4 and the penalty changed the match): 20 full matches in a row between Windows and Linux on ARM64 over Epic, 5 of them on a poor line, every checksum the same on both (run 51815171305).
- **H1 to H4**: three looks tried, and the sash with the crest is in, because it alone is about the player's own club. Home screen, studio at the choice of teams,
  code, break, ready, rematch. A mode more is one line more.
- **O2, P2, X2, H5 to H7**: the packaged games played each other over Epic with Windows as host and as guest, four matches with the squad break stayed the same on both, and
  every game ended with exit code 0. **Run 51824199960 passed, but run 51824197816 failed:** its packaged games passed, while the test program crashed on Linux, because it ended
  itself while Epic's service was running. The mend (37dbbe9) has never been tried over Epic, so this counts only once a run on the final build is green.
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
