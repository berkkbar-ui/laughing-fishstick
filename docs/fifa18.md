# FIFA 18 as the benchmark

What FIFA 18 does, what our game does at 69a3a76, and which gaps are worth closing. Read in December 2026 from the official
manual [1], EA's own talk on its motion system [2], patch notes [3-6], reviews [7-11] and guides [12-16]. Videos could not be
watched, so everything about how motion looks is taken from written accounts. We learn from how it plays and copy no assets,
text, names or branding. The last section lists what could not be confirmed.

## The gaps, most noticeable first

| # | Gap | Target we can measure |
|---|---|---|
| 1 | Joints jerk, and nobody has a clip for starting, stopping or turning | 10 jerks or fewer per player per minute (now about 43); clips for all three; planted feet do not slide |
| 2 | One slide, one lunge, one fall, one stumble; celebrations differ only by arms | three variations each of shots, tackles, falls, celebrations; the same one never twice running |
| 3 | Faces and collars break in close-ups | 20 random close-ups without a fault |
| 4 | Nobody comments on the match | every goal, card, save and miss is spoken about; no line heard twice in one match |
| 5 | Players are alike: hidden random abilities, no names behind the numbers | permanent stats; the four clubs play differently (`docs/fc27.md`) |
| 6 | A goal is one man running to a corner. The crowd only rises, all together | team-mates reach and join him; the nearest fans surge; replays start after both |
| 7 | One crowd recording for everything | chant, groan, jeer and roar are separate and follow the match |
| 8 | One match camera, not adjustable | several cameras plus height and zoom, chosen in the settings |
| 9 | Between moments the picture stays in the stand; half-time and full time are one wide shot | close-ups at stoppages, best moments at half-time and full time |
| 10 | Power shot is a faster normal shot; no help with aiming set pieces | ball 15% faster, markers, see PROGRESS.md T1-T8 |
| 11 | 1.4 corners per match with 4-minute halves | more blocked crosses and shots go behind; goals within 10% of today |
| 12 | Nothing suggests a level, and the steps between levels are not measured | each level scores clearly more against the one below, in even steps |

All twelve are closed as far as their target goes; PROGRESS.md has the measurements. What the numbers cannot tell, such as whether the
commentary is pleasant to hear or a turn feels heavy, needs people who play.

Presentation gaps for checklist V1 are the five highest of these that concern presentation: **4, 6, 7, 8 and 9**.

## Animation
| FIFA 18 | Ours | Worth closing? |
|---|---|---|
| Picks a pose from its captured motion every frame; FIFA 17 played one clip per step [7, 12]. A search compares the wanted path and the present pose (joint positions, speeds, turning) with a database, sorted into starts, stops, cycles, sharp turns and changes of facing [2] | Gaits blended by stride with key-posed actions on top, joined by offsets that fade | Yes, first. The same idea at our size: clips for starts, stops and turns, chosen by the wanted path and matching feet |
| Reaching a target such as a ball bends the clip in time and space to meet it [2] | Boot and hands are pulled to the ball at contact, exact to centimetres | Keep ours |
| Turns begin without waiting for the step to finish [7]. Reviewers disagree on how it feels: more responsive [8], more fluid [9], hard to tell apart and still slow [7] | The body turns at once and the feet follow, which is what slides | Yes, but the simulation never waits for a clip |
| A jog breaking into a sprint leans visibly into the push. Better dribblers' touches play slightly faster [7] | Lean follows acceleration; touches all alike | Yes, from the stats |
| Six builds (short, medium, tall by slim, medium, stocky). Tall men take fewer, longer strides [7, 12] | Heights and builds differ, stride length follows the leg | Partly there. Add carriage of arms and trunk |
| Shoulders and upper body work in standing tackles [13]; holding the button lunges further and harder [9, 10] | One lunge and one slide; players push apart as circles | Yes |

## Gameplay
| FIFA 18 | Ours | Worth closing? |
|---|---|---|
| Slower than FIFA 17; more grass friction, so passes need more power [7] | Friction and drag as measured on real balls | No |
| Slow and no-touch dribbling, quicker exits [1, 14] | Shield, jockey, knock-on; touch length follows speed | Later, after the stats |
| Crosses: high, driven or low, aimed near, centre or far [10, 13] | High, low and ground, aimed by stick | Closed |
| Volleys retuned for spectacular hits [7]. Reviews found strikers too strong and keepers too weak [7, 8]; patch 1.03 lowered shot accuracy and quickened keepers [3] | Goals 1.35 per match of 2 x 4 minutes, 1.4 for each expected goal | Chances should be worth more, not shots luckier |
| Free kicks: about two bars of power, bent with the stick in the run-up [15] | The same, without any aiming help | Yes, item 10 |
| Patches stopped keepers staying down too long, ignoring back-passes and needless clearances [4, 5] | All get up after every save in our tests | Keep the tests |
| Patches made blind passes weaker and tightened defences after kick-off [5, 6] | Error grows with the angle to the body | Closed |

## AI
| FIFA 18 | Ours | Worth closing? |
|---|---|---|
| Team-mates give more width, run off markers and diagonally into space [7] | Runs into the largest hole, overlaps, short options, box arrivals | Roles make it visible (item 5) |
| Team styles such as short passing or high press, and opponents that feel different from club to club [10, 13] | Four plans from the D-pad, none belongs to a club | Yes, with the clubs' line-ups |
| A first match suggests a level, and later matches adjust the suggestion [1] | Four levels, no suggestion | Suggest one from recent results, cheaply |

## Controls
The manual's full lists [1] against our README: passing, shooting, crossing, defending, set pieces and calls to team-mates are
covered. Missing are slow dribbling, second and third free-kick takers, the stutter step and most of about forty skill moves
[14]; ours has seven. Worth closing: aiming help at set pieces. Not worth it: more moves than a player will remember. Every move
in our README has to work on both devices first (checklist C1).

## Presentation
| FIFA 18 | Ours | Worth closing? |
|---|---|---|
| Two commentators, criticised for repeating long stories and for remarks that do not fit the match [9] | None | Yes: fewer lines, never repeated in a match |
| Fans nearest the goal rush to the front, players celebrate with them and each other [7, 10] | Scorer runs, team-mates gather, crowd bounces | Yes |
| Sounds, flags and dress differ by region [7, 10] | One recording, one crowd | Different chants by club |
| Nine cameras with settings [1] | One | Yes, four are enough |
| Short scenes before, during and after the match [10] | Fly-over, walk-out, line-ups, bookings, reactions, two replays per goal | Fill stoppages and both intervals |
| Warmer light, graded picture, worn pitch [8, 10] | Three times of day, long shadows, mowing stripes | Wear in the goalmouths, low priority |
| Substitutions suggested while play goes on [1, 10] | No substitutions | No, out of scope |

## What people disliked, and what we avoid
- Commentary that repeats itself or does not fit what happens [9]: a line is used once a match, and only about what the match reports.
- Strikers carving through defenders while the keeper acts "half asleep" [8]: goals per match are held within 10%.
- Passing help that picks the receiver itself [10]: three levels of help, one of them none.
- Defending made easier by a patch, so that skill counted for less [16]: the human tackles; the computer only holds shape beside him.
- Slow turns that feel like input lag [11]: a command acts in the tick it arrives, whatever the clip shows.
- Fans dancing in step, which FIFA 18 set out to end [7]: each seat keeps its own phase.

## Not confirmed
No video was watched. Times to turn or to reach full speed, average goals and shots per match, the order and length of replays,
and what a difficulty level changes inside are not in any source found. GameSpot, Operation Sports and Twinfinite refuse
automated reading, so [11] is known from search excerpts only.

## Sources
1. [Official manual, Xbox One](https://www.fifauteam.com/images/fifa18/manual/xb1-en.pdf), Electronic Arts, 2017
2. [Motion matching in EA's football games](https://media.gdcvault.com/gdc2023/Slides/Motion+Matching+at+EA_Delannoy_JC.pdf), D. Delannoy, GDC 2023. Later than FIFA 18, by the same makers on the same approach
3. [Patch 1.03](https://www.pushsquare.com/news/2017/10/fifa_18_ps4_patch_1_03_out_now_buffs_keepers_reduces_shot_accuracy)
4. [Title update, 23 November 2017](https://www.fifplay.com/fifa-18-title-update-nov-23/)
5. [Title update 6](https://www.fifa-infinity.com/fifa-18/fifa-18-title-update-6-released/), January 2018
6. [All title updates](https://www.fifplay.com/fifa-18-title-update-history/)
7. [VideoGamer, hands-on](https://www.videogamer.com/previews/fifa-18-preview-whats-old-is-new-again/)
8. [TechRadar, review](https://www.techradar.com/news/fifa-18-review)
9. [Push Square, review](https://www.pushsquare.com/reviews/ps4/fifa_18)
10. [Gamereactor, review](https://www.gamereactor.eu/fifa-18-review/) and [first look](https://www.gamereactor.eu/fifa-18-first-look/)
11. [GameSpot, report](https://www.gamespot.com/articles/fifa-18-continues-to-strive-for-realism-but-at-a-c/1100-6450687/)
12. [FIFPlay, the motion system](https://www.fifplay.com/fifa-18-real-player-motion-technology/), after EA's announcement
13. [FIFA U Team, new features](https://fifauteam.com/new-fifa-18-gameplay-features-explained/) and [controls](https://fifauteam.com/fifa-18-controls/)
14. [FIFPlay, controls](https://www.fifplay.com/fifa-18-control-guide/) and [skill moves](https://www.fifplay.com/fifa-18-skill-moves/)
15. [Goal, free kicks](https://www.goal.com/en/news/how-to-take-free-kicks-in-fifa-18/4xzjtuxsp18m1i9v34qodmcrg)
16. [Goal, reactions to the patch](https://www.goal.com/en/news/fifa-18-patch-new-updates-reaction-ea-sports/conus0qsz5wr1fyk8z40i2h8y)
