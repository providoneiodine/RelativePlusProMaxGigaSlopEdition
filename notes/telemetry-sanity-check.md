# Telemetry backend sanity check (2026-11-27)

Cross-checked against irdashies (`RelativeGapProcessor.ts`, `createStandings.ts`, its native YAML reader and real session dumps in `test-data/`).

## Fixed
1. **Relative gaps used the wrong lap base.** `CarIdxEstTime` runs on each car's `CarClassEstLapTime`, but the line-crossing unwrap used our own best lap (or 90s). Cross-line gaps were off by the difference, and multiclass gaps were wrong outright. Now parses `CarClassEstLapTime` per driver, converts between classes, and times the gap for the car behind (same as irdashies).
2. **iRating prediction mixed classes.** iRacing scores each class as its own race. Now predicted per `CarClassID`.
3. **Starting grid off by one.** `QualifyResultsInfo.Results` is 0-based in real YAML (confirmed in irdashies test data), so the pole sitter was dropped from the race-story column and everyone else read one place low. Test fixture corrected.
4. **Session YAML decoded as UTF-8.** iRacing writes Windows-1252, so accented names were garbled.
5. **Lap/pit time rounding.** 59.996 printed as "60.00" / "1:60.00", and 59.96s pit time as "60.0". Now rounds before splitting minutes.
6. **Timed-race laps remaining used the whole field's median.** In multiclass that's another class's pace. Now uses our class, falling back to the field.
7. **Cars not in the world** (`CarIdxLapDistPct` < 0, e.g. mid-tow) were placed on the relative. Now skipped.

All telemetry suites pass (PitTracking, LapFormatting, IRatingPrediction, SessionParsing, TyreLife, GripCoefficient), built with mono in the cloud; new checks added for 1, 5 and 6 where testable.

## Uncertain, not changed
- **Tow rejection doesn't really work.** It treats a stop under 0.3s as a tow, but a towed car sits in its box until driven out, so tows count as stops. Probably fine (tyres can be changed), but tyre age resets.
- **Tyre age counts from pit entry lap.** If the box is past the start/finish line, the out lap reads L1 instead of L0. Counting from the exit lap would be more consistent.
- **Pit time is pit-lane time** (entry to exit on `CarIdxOnPitRoad`), not stationary time. Fine if that's the intent; the pit-exit predictor will want stationary time separately.
- **Laps remaining in timed races** is `ceil(time / our pace)`. The race actually ends when the overall leader crosses after zero, so it can be off by one when we're lapped or in a slower class.
- **iRating** ignores disconnected cars (they still count in the real calc) and the formula is the community reconstruction. Direction and rough size only.
- **Wind direction** assumes `WindDir` is the direction the wind blows *from*. Not verified in the sim.
- **Grip and tyre-life models** are heuristics with made-up constants (as their own comments say). Nothing to validate against.
