# Pit info: impeccable critique

⚠ DEGRADED: single-context (impeccable isn't installed here and its detector only reads web pages). I followed the rubric by hand from the skill's `critique.md`, `critique-rubric.md` and `craft-floor.md` (pbakaus/impeccable, main), applied to the source and to live captures. Mode: Operate.

Written 2026-11-29. Scope: the pit information RelativePlus draws, and nothing that belongs to iRacing:

- the **rejoin panel** in the event strip (`src/Ui/EventStrip.cs` `UpdatePit`, data from `src/Ui/Events/StripEvents.cs`)
- the **pit exit map** (`src/Ui/PitMapWindow.cs`)
- the **PIT and STOP row columns** (`src/Ui/Rendering/RowPainter.cs`)

Captures, all taken in the pit lane during a practice session:

| Rejoin panel | Pit map | Row columns (edit-mode sample rows) |
|---|---|---|
| ![](img/pit-critique-strip.png) | ![](img/pit-critique-map.png) | ![](img/pit-critique-rows-edit.png) |

User and task: a driver in the pit lane at the limiter, glancing at the screen from 1 to 1.5 m away. They want three answers: **where do I come out, is it clear, and how long a stop can I afford.** On track, the rows answer a fourth question: **who has pitted and how fresh are their tyres.**

---

## Design Health Score

| # | Heuristic | Score | Key issue |
|---|---|---|---|
| 1 | Visibility of system status | 2 | `--` doesn't say whether it means "nobody near" or "no estimate yet". The panel and the map can disagree. |
| 2 | Match with the real world | 2 | `track after 1 clean lap`, `loss`, and `~` for unlearned figures are developer vocabulary. `+906.6` is a gap no driver thinks in. |
| 3 | User control and freedom | n/a | Read-only overlay. Edit mode covers placement. |
| 4 | Consistency and standards | 1 | Panel order is BEHIND then AHEAD, but the map is ahead then behind. Green means five different things. Magenta is used for both our car and our predicted exit. |
| 5 | Error prevention | 2 | A tight gap turns orange, but the verdict doesn't say which side is the threat. The map's figures are never tied to the 2.5 s traffic rule. |
| 6 | Recognition over recall | 2 | Red step rings carry bare numbers (`10`, `1:00`), so you have to remember they're total pit seconds. `L12` has to be learned. |
| 7 | Flexibility and efficiency | 3 | The map has three styles, its colours are configurable, and it hides itself after rejoining. Good. |
| 8 | Aesthetic and minimalist | 3 | The strip is restrained and the verdict pill is the clear hero. The map label's second line is noise while driving. |
| 9 | Recognise and recover from errors | 2 | When the estimate is bad (`+906.6`) it's shown as fact, with no "unknown" state. |
| 10 | Help and documentation | n/a | An overlay. Nothing to read while driving. |
| | **Total** | **17 / 32 (53%)** | **Acceptable**, near the bottom of the band. |

Cognitive load: 3 of 8 checks fail (one thing at a time, single focus, consistent pattern). **Moderate.** The pit panel and the map compete for the same question in two places with two layouts.

## Design specificity verdict (start here)

**Specific, not generic.** Nothing here could be lifted into another product unchanged. The verdict pill, the class-coloured map dots and the pit-time step rings are domain-shaped. None of the craft-floor slop tells apply: no card grid, hero-metric template, gradient text or glass. Two items sit close to the line. The edit frame's rounded box uses both a border and a fill (fine, since it's edit-only). And the map has no panel, relying on text halos over scenery. That's a deliberate trade-off, but it costs readability (issue 4).

## Overall impression

The rejoin panel is the strongest piece. One big verdict word in a coloured pill, readable at a glance, which is exactly right for Operate mode. Most of the weakness is **between** the pieces: the panel and the map answer the same question with different numbers, different order and different colour meanings. Within the rows, green is overloaded until it stops carrying information.

## What's working

1. **The verdict pill (`CLEAR` / `INTO TRAFFIC`).** It's the single largest element and has one job. The green and orange are distinguishable without reading the word. Motion happens only on arrival (a 150 ms slide), which matches the skill's "one authored moment" rule.
2. **The stop clock's state colours in the rows.** Amber and bold while the car is stationary (live), green on the out-lap (final), and dimmed grey once stale. Three states, separated by both colour and weight, and they fade out after 3 laps without being told to.
3. **The map stays cheap and disappears.** It's one draw pass at 15 Hz, shows only with the relative, and auto-hides a few seconds after rejoining.

## Priority issues

**[P0] The map shows a garbage gap as fact: `P2 #2 +906.6`.**
*What:* In the live capture the map label reads `+906.6` for the car ahead, while the panel shows `AHEAD --` for the same moment. *Why it matters:* when the estimate is broken, the driver can't tell. A 15-minute gap reads as "the road is clear", which is the dangerous direction to be wrong in. *Fix:* treat a gap above about half a lap (or one that isn't finite) as unknown, and render `—`. Also feed the map and the panel the same ahead/behind source (the panel uses `TrafficAhead*`, the map uses `Ahead*`). *Command:* `impeccable harden`.

**[P1] The panel and the map disagree in content and order.**
*What:* The panel shows BEHIND then AHEAD and drops the position in practice. The map shows `P2` then ahead then behind, always. *Why:* the eye learns one layout. With two, it rereads both in the pit lane, which is exactly when attention is scarce. *Fix:* one ordering everywhere, matching the direction you'll drive (ahead on the right, as the panel already does in space). Show the same position rule in both, or drop the map's label line 1 when the panel is up, since the panel already answers it bigger. *Command:* `impeccable distill`.

**[P1] Green carries five meanings.**
*What:* `CLEAR` (verdict), `OUT` (out-lap), `L2` (fresh tyres), the out-lap stop time, and slower lap times in LAST are all green. Two slightly different greens are used too (`Good` 90,210,110 and `Green` 120,230,130). *Why:* colour stops being a signal. On a 3-car relative like the capture, a green `1:26.43` and a green `CLEAR` read as related. *Fix:* keep green for "safe / good for us" (verdict, slower car). Move out-lap and fresh-tyre state to the label text plus weight, or to one dedicated "pit state" hue such as cool cyan. Merge the two greens into one token. *Command:* `impeccable colorize`.

**[P1] Our car and our predicted exit share magenta.**
*What:* the self dot and the prediction dot are both the ring colour, separated only by a white versus black outline at about 4 px radius. In the live capture they sit next to each other at the top of the circle. *Why:* at 1.5 m the outline difference disappears, so "where am I" and "where will I be" merge. *Fix:* keep magenta for the prediction (it's the answer), and draw self as a white dot with a dark halo, or as a triangle pointing in the direction of travel. *Command:* `impeccable clarify`.

**[P2] The step rings are red, and their labels need recall.**
*What:* six hollow red rings labelled `10, 20, 30, 40, 50, 1:00`. *Why:* red reads as danger or penalty, but these are neutral "if you stop this long" markers. The bare numbers don't say they're seconds of total pit time. Red also clashes with the red kerbs and markings that sit behind a panel-less map. *Fix:* neutral white or grey rings at reduced opacity, with the unit on the first label only (`10s`). Keep the full-strength colour for the ring nearest the current service estimate. *Command:* `impeccable quieter`.

## Persona red flags

- **Casey, distracted (glancing in pit lane):** `--` under both BEHIND and AHEAD reads as "no data", not "no one within 2.5 s". The two dots at 12 o'clock blur together. The map's second line at 11 px is unreadable at distance.
- **Jordan, first-timer:** `track after 1 clean lap`, `loss 2.7s`, `stop ~0.0s` and `L12` are all unexplained. The `~` meaning "not learned yet" is invisible convention.
- **Alex, power user:** wants the map figure and the panel figure to be the same number. Right now they come from different predictions, so trust erodes after the first mismatch.

## Minor observations

- `stop ~0.0s` before any service is learned reads as "zero-second stop". Show `stop —` until there's a value.
- The rejoin panel's `P` pit glyph sits next to the word REJOIN and, in a race, next to `P12`. Two P's an inch apart. Consider dropping the glyph in race mode.
- The BEHIND/AHEAD labels are about 10 px. Fine up close, below a comfortable glance size at 1.5 m. The label = value−3 step from the design notes would put them at about 11–12.
- The map's `caution` state only lowers the prediction dot's alpha to 110. A dimmer magenta over sky is easy to miss. A word on the verdict, or a dashed ring, would carry it better.
- In the rows, `PIT` (amber, bold) and a running stop time (amber, bold) sit side by side, which is double-signalling the same fact. One could be regular weight.

## Questions to consider

1. **Should the map's label exist when the rejoin panel is visible?**
   a) Drop label line 1 while the panel is up, and keep only loss/stop. b) Keep both, but fed from the same numbers and in the same order. c) Drop the map label entirely and let the panel own the numbers.
2. **What should green mean?**
   a) Only "safe / good for us" (verdict, slower cars), with pit state moved to a separate hue. b) Keep green for fresh tyres and out-lap, and make the verdict a different colour. c) Leave colours, and differentiate by weight and position only.
3. **How should our own car look on the map?**
   a) White dot with a halo. b) A direction-of-travel triangle. c) Keep magenta but make the prediction a ring rather than a dot.

---

Next step once these are answered: `impeccable polish` on the chosen fixes.
