# Real football and FIFA 18 against ours

What real life measures, what FIFA 18 shows and what our game does, read on 26 December 2026. Only official documents, papers, league statistics, EA's own pages
and known publications count here. It replaces `fifa18.md`, half of whose sources were fan sites and patch lists that nobody could check. No footage could be
watched. What is said about the looks of FIFA 18's menus and match display comes from pictures in published reviews, which were looked at and are not in this
repository, everything else from its makers' and reviewers' words.

## The gaps, by what a player notices first
| # | | Real life | FIFA 18 | Ours before | Ours now | Still open |
|---|---|---|---|---|---|---|
| 1 | Faces | Measured heads, below | Star players from scans, the others made by hand | Twelve variations of the scan of one man, with one skin for all | 33 men with skin and hair from photographs, on necks and shoulders at measured heights | Fewer faces than FIFA, and nobody known |
| 2 | Match camera | Exactly on the halfway line, 12 to 15° above the centre spot, it only turns [1] | Broadcast cameras | 18.7° high, slid along the pitch with the play | It travels along the pitch with the play and keeps the ball and the nearest players in sight, because the owner found the fixed one bad at following. "Television" in the settings is still the fixed one | |
| 3 | Light in the shade | A lit pitch throws light back up | Cinematic grading, true positions of the sun [2] | A fixed colour, at night a third of what a lit pitch returns | Worked out from what falls on the grass | No light that bounces between the stands |
| 4 | Movement | Push-off 7.4 to 7.8 N/kg | A pose from motion capture chosen for every frame [3] | Captured gaits, blended, with key poses on top | Livelier captured walks and runs, four ways of carrying oneself, gestures, six celebrations | The largest gap left: FIFA's data base is far larger |
| 5 | Mirror images | Ball, boots and eyes show the lit stands | yes | Only the sky | The stadium from the middle of the pitch | People are not in it |
| 6 | Atmosphere | 8 microphones for the stadium, more by the pitch [4] | Chants by region, crowds in high resolution [2] | Four chants, four calls, all from the middle | From where they happen | Boot, whistle and post are made by formula, not recorded |
| 7 | Faces of the crowd | All ages | High resolution [2] | Eight drawn people on cards | Sixteen from 18 to 70, four times as sharp | Still cards: they do not turn |
| 8 | People at the line | Coaches of 40 to 60 in suits or tracksuits | yes | Footballers in shorts | Tracksuits, grey hair, folded arms | Their faces are those of players |

## Heads
Distances in millimetres, mean and standard deviation. The first column decides, the others check it.

| | US men of 18 to 29 [5], spread [6] | Spaniards, 22 years [7] | Czechs, 20 to 40 [8] | Iranians, 18 to 25 [9] | Mean of the scans [10] |
|---|---|---|---|---|---|
| Root of the nose to chin | 118.2 ± 7.0 | 120.4 ± 8.2 (from the nasion) | 108.0 (to the pogonion) | 122.7 ± 10.1 | 124.2 |
| Cheekbones | 141.5 ± 6.9 | | 118.4 (other points) | 130.9 ± 4.4 | 144.1 |
| Jaw corners | 119.2 ± 10.4 | 113.5 ± 6.2 | | 111.9 ± 6.7 | 122.8 |
| Width of the nose | 34.3 ± 4.1 | 36.6 ± 3.3 | 34.7 | 33.1 ± 4.9 | 41.5 |
| Length of the nose | 50.5 ± 4.1 | 56.9 ± 4.5 | 53.9 | 47.4 ± 9.8 | 56.8 |
| Mouth | 48.6 ± 4.2 | 51.1 ± 4.8 | 51.3 | 44.3 ± 11.3 | 50.7 |
| Lips, height | | 13.1 ± 3.8 | 14.7 | | 19.2 |
| Between the pupils | 62.9 ± 3.6 | | | | 63.9 |

- African-American men differ from white ones by 7.6 mm more nose, 3.7 mm more mouth and 3.4 mm more between the pupils [5].
- **What makes a face 23 and not 15 or 40** [8]: from the teens to the twenties a man's nose grows by 3 mm and his face by 2 mm, his chin and brow stand out furthest between 20
  and 40, his lips lose a millimetre and a half, and the opening of his eyes shrinks from 10.4 to 9.8 mm. After 40 the nose widens, the lips thin out and the jaw line breaks up.
  The definitive male shape is there after puberty [11].
- **For us:** the heads are 33 men: 21 of Microsoft's Rocketbox library (MIT), which its makers modelled as different people, and 12 mixed from them. Earlier heads were computed from the table above: from the
  mean of scans, then from one man's scan pulled to these distances. Each number was right and the men still looked like relatives, so the table only checks now.
  Measured at the same places of all sheets, the library's cheeks and jaws were 12 to 17 mm too wide and its noses 8 mm too long. `NARROW` and `SHORT` in `heads.py` take off
  the same share from everybody: cheekbones 148 mm, jaws 131, noses 55, the width of the nose 34, mouths 49. The lids open 11 mm instead of 11.9.

## Neck and shoulders
Heights above the ground in centimetres, for men of the US army with a mean height of 175.6 [22], brought to the 181.8 of our first body.

| | Measured | For 181.8 | Ours |
|---|---|---|---|
| Chin | 152.4 | 157.8 | 157 to 158 |
| Seventh vertebra of the neck | 151.9 | 157.2 | covered by the collar |
| Top of the shoulder | 144.3 | 149.4 | 150.2 |
| Upper end of the breastbone | 143 | 148.0 | covered by the collar |

## Skin
Light passes the epidermis, whose melanin absorbs it (1.3 to 6 % of its volume in light skin, 18 to 43 % in dark), is scattered in the dermis, whose blood absorbs green and blue
(0.2 to 7 %), and comes back [12] [13] [14]. That gives .30 and .05 at 550 nm for light and dark skin. The painted skins of the heads run from about .08 to .34 in green.

## Ball and play
| | Real life | Ours |
|---|---|---|
| Hardest instep shots | 18 to 35 m/s [15] | power shots inside that range |
| Curled free kicks | 24 m/s with 106 rad/s of spin [16] | lift and drag from filmed free kicks |
| Drag | drops to about a third between 10 and 18 m/s | the same |
| Passes that arrive | 78.9 % (2016/17) to 83.7 % (2024/25) in the Premier League [17] | 78 % |
| Passes in a match | 880 to 945 in some 56 minutes of play [17] [18], 16 a minute | 24 a minute, because eight minutes stand for ninety |

## Television
- 42 cameras at the World Cup of 2022, eight of them for slow and four for very slow motion [4] [19]. The director of its final wants fewer cuts away from the main camera, because
  the picture is sharp enough to see the players, and often one slow replay is enough [20]. Ours cuts only when play stops.
- Floodlights: 4200 to 6200 K [21], and the cameras are balanced to them. Ours are white for that reason; they were bluish.

## What could not be found
How FIFA 18's ordinary players look close up, in numbers: only words. Lengths and order of FIFA 18's replays. Measured spectra of referees' whistles. A free recording of a boot
on a ball from an official source: the known archives are blocked from here.

## Sources
1. UEFA, [Regulations of the Champions League 2025/26, E.2.1](https://documents.uefa.com/r/Regulations-of-the-UEFA-Champions-League-2025/26/E.2.1-Main-cameras-Online). FIFA asks for the halfway line too: [Stadium guidelines 6.2](https://publications.fifa.com/fr/football-stadiums-guidelines/technical-guideline/main-user-groups/media-and-broadcast/)
2. EA, [FIFA 18 Immersive Atmospheres](https://ea.com/games/fifa/news/fifa-18-immersive-atmospheres)
3. EA, [Real Player Motion Technology](https://ea.com/games/fifa/news/fifa-18-real-player-motion-technology); [Gamereactor, first look](https://www.gamereactor.eu/fifa-18-first-look/)
4. Sports Video Group, [World Cup 2022 coverage](https://www.sportsvideo.org/2022/11/18/fifa-world-cup-2022-overview-of-fifa-world-cup-match-coverage-plans)
5. Zhuang et al., Ann. Occup. Hyg. 54 (2010) 391, [CDC](https://stacks.cdc.gov/view/cdc/187926)
6. Zhuang and Bradtmiller, [Survey of US respirator users](https://nap.nationalacademies.org/resource/11815/Anthrotech_report.pdf), 2005, table 8
7. Menéndez López-Mateos et al., BMC Oral Health 2019, [PMC6714104](https://pmc.ncbi.nlm.nih.gov/articles/PMC6714104)
8. Sci. Rep. 12 (2022) 21821, [PMC9759541](https://pmc.ncbi.nlm.nih.gov/articles/PMC9759541)
9. Iranian students, [PMC5878156](https://pmc.ncbi.nlm.nih.gov/articles/PMC5878156). Some of its values contradict each other, so it only serves as a check
10. University of Southern California, [ICT-FaceKit](https://github.com/USC-ICT/ICT-FaceKit), measured on the mean head
11. 1555 people of 3 to 25 years, [PMC4841054](https://pmc.ncbi.nlm.nih.gov/articles/PMC4841054)
12. S. L. Jacques, [Skin Optics](https://omlc.org/news/jan98/skinoptics.html), Oregon Medical Laser Center
13. S. Prahl, [Haemoglobin](https://omlc.org/spectra/hemoglobin/summary.html), Oregon Medical Laser Center
14. J. Biomed. Opt. 25 (2020) 085003, [PMC7443711](https://pmc.ncbi.nlm.nih.gov/articles/PMC7443711/table/t001)
15. Review of instep kicks, [PMC3786235](https://pmc.ncbi.nlm.nih.gov/articles/PMC3786235)
16. University of Sheffield, [Surface geometry and trajectories](https://eprints.whiterose.ac.uk/98036/1/J_2010_The%20effect%20of%20surface%20geometry%20on%20soccer%20ball%20trajectories%20%28accepted%20version%29.pdf)
17. Premier League with Opta, [passes by season](https://www.premierleague.com/en/news/4426039/opta-analyst-on-long-balls-long-throws-key-tactical-trends-spotted-in-2025-26-season)
18. Opta Analyst, [ball in play in the top five leagues](https://theanalyst.com/2024/10/playing-styles-top-five-european-leagues-stats)
19. FIFA, [cameras for the video referee](https://ipt.fifa.com/innovation/world-cup-2022/video-assistant-referee-var)
20. SVG Europe, [Laurent Lachand on directing the final](https://www.sportsvideo.org/2022/12/15/live-from-fifa-world-cup-in-conversation-with-world-cup-final-director-laurent-lachand/)
21. UEFA, [Stadium Lighting Guide 2023, colour temperature](https://documents.uefa.com/r/UEFA-Stadium-Lighting-Guide-2023-2023/Colour-temperature-Online)
22. Gordon et al., 2012 Anthropometric Survey of U.S. Army Personnel, NATICK/TR-15/007, 2014: men
