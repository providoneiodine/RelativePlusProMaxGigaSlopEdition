# simthingDDU → RelativePlus candidates

Checked against irsdk_defines.h (SessionFlags bits, CarLeftRight enum, EngineWarnings bits, DisplayUnits all match the SDK).

## Data points RelativePlus lacks (ranked)

| # | Data point | Source | Recommendation |
|---|---|---|---|
| 1 | Faster-class-approaching cue (blue flag) | `CarClassEstLapTime` per driver (already parsed in SessionInfo) | **Add.** Tint or mark rows of a faster class closing from behind. Biggest multiclass win, no new telemetry. |
| 2 | Fuel: laps of fuel, laps short vs TO GO | `FuelLevel` + median burn of clean laps | **Add** as one bar cell (`FUEL 7.4`, red when short of TO GO). Pairs with existing TO GO. |
| 3 | Save-for-one-more-lap (L/lap) | `burn / (lapsExact + 1)` | **Maybe.** Formula is algebraically right. Skip DDU's "lift seconds" figure, it depends on a noisy full-throttle flow sample. |
| 4 | Incidents (session / since last stop) | `PlayerCarMyIncidentCount` (team events: `PlayerCarTeamIncidentCount`) | **Add** small bar cell. Not shown by the relative box. |
| 5 | Live class position | `CarIdxLap + CarIdxLapDistPct` ordering | **Maybe**, only to make the race-story column move mid-lap. Race sessions only; needs a little hysteresis at the line. |
| 6 | Resolved flag | `SessionFlags` | **Skip.** iRacing shows flags itself; RP already reads it for pit map. |
| 7 | Live delta, stint pace, TC/ABS/bias, revs, spotter | various | **Skip.** Dash data, not relative data. |

## QoL to carry over

1. **Track temp colour.** DDU: blue below 20°C, red above 40°C, default ink between. Suggest keying it to GripModel's own band (22–34°C) instead, so TRACK turns colour exactly when GRIP starts dropping and the two never disagree.
2. **Change pulse.** One short colour flash when a figure changes: green/red on positions gained/lost (race-story column), lit background on a new incident.
3. **Announce once.** Events (new incident, flag) are timestamped on change and flash once, never pulse continuously.
4. Already in RP, no work: calm-wind muting below 2 m/s, units from `DisplayUnits`, wet-track blue.
