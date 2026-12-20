# Football Kick Off changelog

## 0.1.0-alpha

First semantic release after Windows build 8.1 (696b44d). Existing releases retain their original identifiers.

### Match engine
- Separated short-game decision times, wide overlaps, support runs, defensive line and finishing from regulation tuning. Added pressure-sensitive challenges and independent keeper reactions by difficulty.
- Made pass preview read-only, aligned uncharged pass scoring, and removed shared preview history from prediction. Adjusted through-ball lead, pass velocity, dribbling turns and shot lift.
- Added CPU slide decisions, one attempt per slide, contact cooldown through recovery, a short advantage window, cautions, second cautions and an in-match penalty phase with live save rebounds.
- Tracked offside candidates on passes including unintended receivers, with direct throw, corner and goal-kick exceptions. Protected manual switches for two seconds. Distinguished scoring side from last touch.
- Required human shootout input and corrected extra-time captions. Standardized replay speed at 0.6×, guarded the last frame, and added skip.

### Presentation
- Replaced separate rigid player parts with four Blender profiles sharing a weighted skeleton. Added head shapes and hair silhouettes, name lettering, kit trim, a crest and an updated pose driver with stance locking, falls and goalkeeper movement.
- Adjusted the single broadcast camera, long-ball lead and zoom. Added patterned turf wear, new lighting, round goal frames, net spans, animated crowd sections, railings and pitch-side signs.
- Added a licensed match recording, a second time-offset crowd layer, event effects and independent crowd, effects and referee levels. Added three graphics presets, keyboard action rebinding, rematch and fuller match statistics.
- Replaced per-player scratch arrays with stack storage and cached switch candidates per frame.

### Engineering
- Added 14 regression cases, a 200-game simulation harness, Windows artifact smoke testing, semantic packaging and a graphical survey mode. Includes editable Blender sources. Development builds no longer delete earlier tags.
