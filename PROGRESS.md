# Progress towards 0.4.0 (beta)

What has been asked for, with its exact targets, and where each item stands. An item is ticked only when it meets its
target. Targets are never lowered and their measurement never changed. If an approach fails twice, find out why and try a
different one. Stop only for something that cannot be done without the owner, and then say exactly what is needed.

Order of work: **S (stats) → A (animation) → T (shooting) → O (online) → everything else → L, release**.

## Checklist

### R Research
- [x] R1 `docs/fifa18.md`, before any change to gameplay or animation. Short, with sources (official manual, EA's articles and patch notes,
  reviews, guides). Covers animation, gameplay and its patches, AI, controls with skill moves and set pieces, presentation, criticism.
  Each point: what FIFA 18 does, what ours does, whether closing the gap is worth it. Gaps ranked by how much a player notices,
  with measurable numbers where possible, and what could not be confirmed.
- [x] R2 Work through that ranking from the top.
- [x] R3 One page on how EA Sports FC 27 handles stats, positions, overalls and roles, with sources (official pages and guides). Before S1.

### S Permanent stats, overalls and positions (before any balance work)
Copy how the system works, not EA's names, branding, card designs or real players.
- [x] S1 Stats 1-99 for all 44 players in one readable data file. Six main stats: pace, shooting, passing, dribbling, defending, physical.
  Goalkeepers: diving, handling, kicking, reflexes, speed, positioning. Each made of 2 to 6 detailed ones, every one of which changes something in the match.
- [x] S2 Positions GK CB LB RB LWB RWB CDM CM CAM LM RM LW RW ST. One main and up to two others per player. The three formations use them.
- [x] S3 An overall per position, weighted by what it needs. Out of position: lower overall, and stands and moves less well for the role.
- [x] S4 Two or three roles per position group, with visibly different movement.
- [x] S5 Up to two special strengths per player, with our own names and a clear effect.
- [x] S6 Positions and overalls in the line-ups. A squad screen that shows every stat, swaps two players' positions and chooses roles, on keyboard and controller.
- [x] S7 Deterministic; stats and line-up are part of the match setup that online players share; protocol number raised.

Done when:
- [x] S8 a player has the same stats in 100 matches with different seeds
- [x] S9 for every detailed stat, a test shows 90 clearly beating 60 at what it controls
- [x] S10 centre-backs average higher defending and physical than wingers, wingers higher pace and dribbling
- [x] S11 the four clubs play differently, but over 400 matches per pairing each scores 45% to 55% of the goals
- [x] S12 a team rated 85 scores 60% to 75% of the goals against one rated 75
- [x] S13 goals per match stay within 10% of the baseline below at every half length (3, 4, 5, 6 minutes)
- [x] S14 online matches still agree on every platform, and all tests pass (Windows and Linux on x64 and ARM64; Apple's processors no longer asked for)
- [x] S15 pictures sent: line-up, squad screen, one full player profile
- [x] S16 when every point is met: report to the owner, then go on with the rest of this list without waiting

### A Animation (first priority of what players see)
- [x] A1 Joint jerks from about 43 to **10 or fewer** per player per minute, measured as `Scenarios.Everyone()` does today, by fixing the causes
- [x] A2 No visible foot sliding
- [x] A3 At least **three variations each** of shots, tackles, falls and celebrations
- [x] A4 New clips for starting, stopping and sharp turns
- [x] A5 Weight and momentum in starting, stopping, turning, dribbling, first touches, passing and shooting; players do not all run alike
- [x] A6 Believable shoulder challenges, tackles, stumbles, falls and getting up
- [x] A7 Better goalkeeper dives, catches and recoveries
- [x] A8 Judged from rendered frames as well as numbers: before and after, match camera and close up, at 30, 60 and 120 fps,
  until the clips could be shown to a FIFA 18 player. Best clips sent.

### F Players' looks
- [x] F1 No broken faces or clipping kits in **20 random close-ups**, including celebrations

### V Presentation
- [x] V1 The **five most noticeable** presentation gaps from R1 closed

### C Controls
- [x] C1 **Every move in the README** works on keyboard and on controller, checked by automated tests

### T Shooting
- [x] T1 Low finesse removed: RB + B, then B gives a normal low shot
- [x] T2 Power shot: longer wind-up than a normal shot, ball at least **15% faster**, less accurate, can be blocked during the wind-up;
  heavier swing, its own sound, short camera shake that can be turned off in the settings
- [x] T3 Free kicks: aiming marker that grows with power, and the **first third** of the ball's path
- [x] T4 Penalties: aiming marker for the shooter only, growing with power and with holding too long; hidden from both in local two-player matches
- [x] T5 Each change has a test and all existing tests pass
- [ ] T6 Over **200 staged shots from 18 m**, power shots score within **5 percentage points** of normal shots
- [x] T7 Computer-taken penalties score **70% to 85%**
- [x] T8 One clip each sent: power shot, free kick, penalty

### O Online play, cross-play over Epic Online Services
- [x] O1 Same match on x64 and ARM64 (Apple Silicon no longer asked for)
- [ ] O2 Players on different systems can invite, join and finish a match, on poor connections and when someone drops out
- [ ] O3 **20 full matches in a row between Windows and Linux on ARM64** without a desync, including on poor connections (was Windows and Mac)

### P Pipeline and performance
- [x] P1 Builds, tests and packages for Windows, macOS and Linux (the Mac package is built, but never tried on a Mac: the notes say so)
- [ ] P2 Everything tested on Windows and Linux runners, including full online matches between systems if the pipeline can run them
- [x] P3 Stays within the free minutes of a private repo: macOS only when needed
- [x] P4 No errors at **30, 60 and 120 fps**, and a measured frame time on the best hardware available

### U Menus and screens
Like FIFA 18 in structure (tabs, tiles, teams side by side, button hints), with our own look, names and graphics.
- [x] U1 Text stands out from what is behind it by **4.5 : 1** or more, everywhere
- [x] U2 The two teams, the keepers and good and bad stay apart for people with each kind of colour blindness, and nothing is told by colour alone
- [x] U3 Every row of every page can be reached with keyboard, controller and mouse

### G Models, textures and animation
- [x] G1 Faces: straight noses, cheekbones, balanced chins and jaws, mouths that close, drawn eyebrows, eyes that lie less deep, lower hairlines, hair in locks. Neither hard nor childish
- [ ] G2 Hands, skin, shirts, boots and grass hold up close to the camera
- [ ] G3 Animation looked at again on film, close up and from the television camera, and its worst three moments mended

### M Modernisation
"Nothing from before 2026": every tool, library and technique of 2026. Older recordings and drawings are replaced where something free and newer is
as good, and otherwise listed as exceptions.
- [ ] M1 The picture: light, shade, stands and tunnel by day, in the evening and at night
- [ ] M2 The code: `godot` sorted into folders by subject, build settings in one place with warnings as errors, no method longer than a screen or two
- [ ] M3 Speed: a tick, a picture, the start and the package are measured before and after, and none is slower or larger
- [ ] M4 The list of exceptions

### L Release
- [x] L1 First launch, settings, controllers, crash handling, credits and privacy information good enough for a polished game
- [x] L2 Asset licences checked, CMU motion capture above all; only invented clubs, players and brands
- [ ] L3 Release tool, workflows and links moved to a separate public repo holding only releases, a short README and the credits
- [x] L4 This repo marked all rights reserved
- [x] L5 Free, legitimate code signing looked for; otherwise unsigned with clear install steps for the Windows and macOS warnings
- [x] L6 Measurements and pictures before and after show clear improvement in gameplay, animation and visuals
- [ ] L7 Owner told that everything is ready for the switch. The owner creates the public repo and makes this one private.
- [ ] L8 Findings, plan and the decisions and accounts needed, sent in one message
- [ ] L9 0.4.0 published as a **beta** once every item above is met; the notes say plainly what was never tried on real machines

### Standing rules
- No tournament, career or other new mode. No transfers, player growth, card packs or substitutes.
- Ask before anything that costs money, submits to a store, deletes branches or changes who can see the repo. Keys never in the repo or chat.
- Learn from how FIFA 18 plays and feels; copy none of its assets, text, names or branding.
- Any repo rule, test setup or workflow that slows the work down may be changed or removed.
- Fix causes. The simulation stays deterministic and independent of Godot. When an intended change moves a tested number, measure it anew and say so.
- Small tested commits to main. At each milestone: what changed, the evidence, what could not be tested, what is needed.
  After each area's improvement, push it and send clips or numbers.
- Only as much store, legal and business work as a safe free release needs.

## Conflicts between requests, and what applies
| Earlier | Later, applies |
|---|---|
| Sold, with store and price to decide | Free. No stores, no pricing, Epic for online services only |
| Quality "for a paid game" | Same quality bar, for a free game |
| Published in this repo's releases | Published in a separate public repo; this one goes private |
| The owner plays and approves the builds, with checklists for it | The owner tests nothing; everything is tested here and the gaps are named in the notes |
| At least 7/10 in each area, lowest first | The checklist above |
| Three rounds per area, then list what fell short and release | No limit; released when every item is met |
| First work: ARM64, exports, online | The stats come right after the research, ahead of these |
| Proven on Apple's processors, 20 matches between Windows and Mac | Nothing has to be proven on Apple's processors. The 20 matches are played between Windows and Linux on ARM64 |
| Work from the top of the FIFA 18 ranking | Nothing that changes the balance before the stats are finished |
| Goals 40% above expected goals and 1.4 corners are weak spots (no target given) | Goals stay within 10% of today's, so the gap to expected goals has to close from the chances, not by cutting goals |

Tensions inside the newest requests, and how they are read:
- "All existing tests pass" against removing low finesse: the two tests that ask for low finesse change to expect the normal low shot. No other test is touched for it.
- "Marker to the shooter only" against "hidden from both": the second is the exception for two players on one screen.
- FIFA 18 stays the benchmark for play, animation and presentation; FC 27 is the model for the stats only.

## Baseline (69a3a76, before any change to gameplay)
400 matches with 4-minute halves: goals 1.35, xG 0.96, shots 9.86, on target 49%, corners 1.45, passes 79% of 165, fouls 1.53,
penalties .07. Computers play in 12.0 µs a tick. Joint jerks about 43 per player per minute.
The generator that chance comes from gave poor numbers for neighbouring seeds. It was replaced before any balancing, and these are the
goals per match of the old rules with the new generator, 2000 matches each: 0.99 (3 minutes a half), 1.32 (4), 1.72 (5), 2.05 (6).

## Results
Stats, over 400 matches for each pairing of clubs and 2000 for each half length:
| Target | Result |
|---|---|
| S11 each club 45% to 55% of the goals | 45.9% to 54.1% in all six pairings at all four half lengths |
| S12 85 against 75: 60% to 75% | 70.9% over 1200 matches |
| S13 goals within 10% of the baseline | 0.94, 1.24, 1.58, 1.90 over 1600 to 2400 matches each: 5% to 8% below |
| Levels (gap 12): each clearly beats the one below, in even steps | 60%, 59% and 60% of the goals over 2400 matches each |
| Corners (gap 11) | 1.45 → 1.9 a match with 4-minute halves |
| S9 90 beats 60 | 41 of 41 detailed stats |

Animation, by `Scenarios.Everyone()`, half a minute of a match, before → now:
| Target | Result |
|---|---|
| A1 joint jerks, 10 per player per minute or fewer | 49 → 9, on average 8.4 over eight matches |
| A2 boots that slide over 8 cm while they should stand, per player per minute | 6.9 → 0.9 |
| A2 slip of a standing boot under a runner | 0.29 → 0.13 m/s |
| A3 forms of shots, tackles, falls, celebrations | at least three each; celebrations: four |
| F1 20 random close-ups without a fault | 20 of 20, from five matches in three lights, ten of them after goals. An earlier set had shown skin through one player's short hair, which is mended |
| Three team-mates with the scorer before the replays | 75% of the goals → 99% |

Shooting, by `Shooting.cs`, `SetPieces.cs` and the scenario `Markers`:
| Target | Result |
|---|---|
| T2 ball at least 15% faster, less accurate, stoppable | 21% to 31% faster, strays 2.6 instead of 1.9 m from 20 m, wind-up 60 instead of 30 ticks. With a defender near, 34 of 60 power shots and 0 of 60 normal shots were stopped in the wind-up |
| T3, T4 markers | about 94% of the balls end inside. It grows by half with power, and by half again when held too long |
| T6 from 18 m, power within 5 points of normal | 22.8% normal against 22.5% power over 4000 shots each. In single runs of 200, 13 of 20 end within 5 points: see Questions |
| T7 computers score 70% to 85% of penalties | 78.1% of 2000. With the real clubs 77.7% of 4800 in play and 76.3% of 26,000 in shoot-outs |

Pipeline and performance:
| Target | Result |
|---|---|
| P3 within the free minutes of a private repo | A push to main counts as about 27 minutes, and as up to 50 on the slower machines that private repos get. 2000 are free each month, so at least 40 pushes. Mac and Epic runs start only by hand |
| P4 no errors at 30, 60 and 120 fps | None. The processor needs 3.1, 2.0 and 1.6 ms a picture. No machine within reach has a graphics card, so the time that one needs is not known |

Goals above expected goals (a weak spot named at the start, without a target): 1.24 against 0.88 with 4-minute halves. The goals are where
they should be; the expectation was too low. Over 16,700 shots it was right close to goal, but gave 6% to shots from 16 to 22 m that
went in 11% of the time. `CountShot` now counts what such shots are worth. The number is only for measuring: the game never shows it, and the
computer still decides by the old one, so play has not changed. Checked over 200 other matches: 261 goals against 252 expected.

## Done
- Code signing (L5): none is free for this game. SignPath signs open source only, Microsoft's Artifact Signing costs 9.99 dollars a month and
  Apple's programme has a yearly fee. The packages stay unsigned, and the guide shows the steps past both warnings.
- Determinism proven bit for bit on x64 Linux and Windows and on ARM64 Linux and Windows, with people's commands, penalties and netplay.
- Review of the whole code: real problems fixed, nothing rewritten that worked.

## Questions to the owner
- T6 asks for a run of 200 shots within 5 points. With 200 shots chance alone moves the gap by 4 points or so, so even two identical shots
  fail one run in five. Suggested: count 4000 shots of each kind instead, which measures to within 1 point. Not changed without an answer.

## Needs the owner
- Epic: all six secrets are set and the token reads the repo eos-sdk (run 51702866533), but release v1 there is still a draft, which a
  read-only token cannot see. Publish it: Releases, v1, Edit, "Publish release". Sign-in, lobby and data are checked right after.
- The public repo for releases, for L3 and L9.
