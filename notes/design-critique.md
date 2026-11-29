# RelativePlus design notes and critique

Scope: only what RelativePlus draws on top of, or beside, the iRacing black box. That means the injected row columns (car icon, LAST, PIT state, stop clock, race story / iRating delta), the conditions info bar, the pit exit map, and the edit-mode chrome (hint window, column handles). iRacing's own relative, its fonts, colours and layout are out of scope and should not be critiqued.

Written 2026-11-27. Method: the rubric from the `impeccable` skill (pbakaus/impeccable, critique + operate mode), applied by hand from the source because the skill isn't installed in this environment and there are no screenshots of RelativePlus itself yet (the five in `reference_screenshots/` are stock iRacing only).

---

## 1. Wind glyph (decided)

![current vs proposed, near and simulated-distance](img/wind-glyph-compare.png)

Top two rows at 2x, bottom two simulated at roughly arm's-length-plus viewing distance.

**Problem.** The current glyph is a 7x9 px notched dart. Its only front/back cue is the notch, which disappears once the glyph is a few pixels tall on a far monitor, so it reads as a yellow blob with no clear direction.

**Proposal.** A block arrow: a wide triangular head over a straight, thick shaft, in a 16 px slot.

```
M 8,1.5 L 13.5,7.5 L 9.75,7.5 L 9.75,14.5 L 6.25,14.5 L 6.25,7.5 L 2.5,7.5 Z   (11x13 glyph centred in a 16 px square)
```

- The head is about 3x wider than the shaft, so the direction survives blur. This is the shape people already read on road signs.
- Meaning stays the same: screen-up is the car's nose, and the arrow points the way the wind pushes the car. 0 rad (headwind) points down the screen.
- Same accent yellow, same rotate-in-a-fixed-slot approach. The slot goes from 14 to 16 px, which still fits the 17 px info bar.
- A ring-and-car "compass" variant was tested and rejected. At 16 px the ring, the car marker and the wedge merge into noise (see the earlier test renders in the thread).

**Fix alongside.** `InfoBar` mutes the arrow below 0.3 m/s, but `GripModel` says "the info bar already mutes its arrow" below 2.0 m/s (`WindCalmMs`). Pick one threshold (2.0 m/s, about 7 km/h, is the more honest "no meaningful direction" point) and share the constant.

Optional, not planned: tint the arrow amber when the crosswind/tailwind part is big enough to cost grip, reusing `GripModel.WindFactor`. Only worth it if the grip number alone turns out not to be enough.

---

## 2. Allo font (plan)

**Source.** Allo 1.1.0 by Josh Puckett, derived from Inter. SIL Open Font License 1.1, no Reserved Font Name. https://github.com/joshpuckett/allo

**Files to ship** (staged in the project files under `wind-font/assets/fonts/`): Regular, SemiBold, Bold, SemiBoldOblique, plus `OFL.txt`. Those are the only weight/style combinations the code uses (italic only shows on SemiBold LAST deltas). The four files add about 480 KB to the exe if embedded as WPF resources. WPF can't use the variable font properly, so use the static OTFs.

**Licence obligations.** Ship `OFL.txt` next to the exe and in the release zip, and add a "Third-party" section to the README with the copyright lines (Josh Puckett 2026, The Inter Project Authors 2016). Bundling with software is allowed. Selling the font on its own isn't.

**Metrics vs Segoe UI, and what they mean for layout.**

| | Segoe UI | Allo |
|---|---|---|
| x-height (em) | ~0.50 | 0.546 |
| Line height (em) | ~1.33 | 1.21 |
| Digits by default | tabular | **proportional** |
| SemiBold tabular digit (em) | ~0.56 | 0.629 |

- At the same pixel size Allo looks about 9% bigger and runs wider. Taller text isn't a problem because the line box is shorter.
- **Digits must be forced tabular** (`Typography.NumeralAlignment = Tabular` on every numeric TextBlock). If they aren't, lap times and clocks will jitter sideways every tick. Allo has `tnum`, and WPF applies it to TextBlock. `FormattedText` in the pit map can't take OpenType features, but that text barely changes, so it's acceptable.
- Row columns are fine. At the shipped config (600 px wide, font 13) the worst cases are: LAST "1:31.51" tabular SemiBold ≈ 49 px in a 60 px column; PIT "OUT" Bold 11 px ≈ 24 px of 36; stop "1:02" ≈ 22 px of 36; story "▲ 18" ≈ 24 px of 30. Every glyph used (▲ ▼ – ° ~) is present in Allo.
- **The info bar is the risk.** A worst-case bar ("34.5°C / 22.1°C / 12.3 km/h / 55% / ~12 / Damp 40% rain / TYRE 100% / GRIP 100%") measures about 690 px in Allo against 580 px available. It probably overflows in Segoe UI too, at around 630 px. See critique item C3 for the fix.
- One shared `UiFont` (a `FontFamily` with a pack URI to the embedded Allo and `Segoe UI` as fallback) should replace the 15 hard-coded `new FontFamily("Segoe UI")` sites.
- Add a deterministic fit test (`tests/FontFit.cs`) that measures each column's worst-case string with `FormattedText` and asserts it fits at the default config, and does the same for the info bar total. This turns "does the font break layouts" into a check that runs on every build.

---

## 3. Critique of RelativePlus's additions

Mode: **Operate.** The user is racing and glances for about 0.3 s at 1 to 1.5 m. Familiarity, scanability and glance-speed matter more than expression.

### Priority issues

**C1. Amber carries four meanings (P1).** Amber marks a live pit stop, your own row's lap time, a hard laps-remaining count, and the wind arrow. In a glance, "amber = act now" becomes unreliable. Keep amber for *live / urgent* (in the box, your row). Show hard laps-remaining in the plain value colour (the `~` and dimming already mark an estimate). The wind arrow can stay accent-coloured, since it lives in a different region.

**C2. Faster/slower is colour-only in LAST (P1).** With `show_minutes=true` (the shipped default), green vs red is the only cue, and red/green is the most common colour-vision deficiency, which is common among male players. Add a redundant cue: a small ▲/▼ prefix like the story column uses, or a shape/weight change, or shift the pair to blue/orange. The story column already does this right with arrow plus colour.

**C3. The info bar is overloaded and can overflow (P1).** Eight cells are well past the four-item chunk limit, and the worst case runs about 110 px wider than the bar. Proposal:
- Group as [TRACK AIR WIND] · [RH sky/rain] · [TO GO] … [TYRE GRIP], with a slightly wider gap between groups than inside them.
- Set units (km/h, °C) at label size and colour, not value size.
- Collapse by priority when the measured width overflows: drop sky text first, then RH, never TRACK, WIND, TYRE or GRIP.
- The free-text conditions cell ("Damp 40% rain") is the only unlabelled cell. Either label it or let its colour (already blue when wet) carry it.

**C4. Three near-identical greens (P2).** `Green` (120,230,130), `FastGreen` (90,225,110) and `GripGood` (90,210,110) are too close to tell apart and too far apart to be one token. Merge them into one "good" token. Do the same for amber (250,205,60 vs 250,200,60 in the edit chrome) and red (240,95,95 vs 235,80,70). A single `Palette` shared by `RowPalette` and `InfoBar` fixes both.

**C5. Small, dim secondary text (P2).** The stale stop time is Regular weight at font-2 (11 px) and 65% alpha over a translucent box on a live game background. Its contrast probably falls below 4.5:1 whenever the scene behind it is bright. Allo's larger x-height helps. Consider SemiBold for it and keep the dimming in colour instead of alpha.

**C6. Hidden meaning in the dimmed iRating delta (P3).** Opacity 0.55 means "practice estimate, not a race prediction", but nothing explains that. It's fine for experts. Mention it in the README's legend so it's discoverable.

### What already works

- Fixed slots for rotating and changing elements, so nothing reflows mid-race.
- The pit lifecycle (PIT amber → OUT green → L# fading to worn grey) is a clear, learnable sequence.
- The `~` plus dimming on estimated laps is honest and readable.
- Italic for a delta versus a lap time is a nice touch. Keep it with Allo's true oblique.
- Edit-mode handles get distinct colours and labels, and only show in edit mode, so their clash with runtime semantics is harmless.

### Rough heuristic scores (only the relevant ones, 0–4)

| Heuristic | Score | Note |
|---|---|---|
| Visibility of system status | 3 | Pit states and estimates are well signalled |
| Consistency and standards | 2 | C1, C4 |
| Recognition rather than recall | 2 | C6, unlabelled condition cell |
| Aesthetic and minimalist | 2 | C3 |
| Accessibility (colour) | 1 | C2 |

---

## 4. How to run `impeccable` on this in future

impeccable is built for web pages. For a WPF overlay it needs three things passed to it by hand:

1. **Install.** It isn't installed here. Install it as a Claude Code plugin (marketplace `pbakaus/impeccable`, e.g. `/plugin marketplace add pbakaus/impeccable` then `/plugin install impeccable`; check the repo README for the current command).
2. **Context files.** impeccable's setup reads `PRODUCT.md` and `DESIGN.md` from the project root. Write those with:
   - PRODUCT.md: who (sim racers, glance at speed, 1–1.5 m away, often on a dark cockpit scene), mode = Operate, and a **"Not ours — do not critique"** section naming iRacing's black box, its title bar, licence pills, iRating badges, delta numbers and footer.
   - DESIGN.md: the palette tokens (once C4 is done), Allo with tabular figures, the font-size steps (value, value-2, label = value-3), and the 16 px wind glyph spec above.
3. **Visual input that isolates our layer.** Give it pairs of captures of the same frame, overlay on and overlay off, at native resolution, plus a close crop of the box. Edit mode with sample rows (`SampleRows.cs`) gives every pit state in one frame, so capture that too. Then name the target explicitly, e.g. `/impeccable critique RelativePlus overlay layer only (see PRODUCT.md "Not ours")`.

Re-run it after the C1–C4 fixes. `tools\preview` (below) now produces the overlay-only renders it needs.

---

## 5. Checked against rendered previews (2026-11-27, after the Allo swap)

`tools\preview\Preview.exe <repo root>` (build: `dotnet build tools\preview\Preview.csproj -o %TEMP%\rp-preview`) finds the box in each reference screenshot, draws RelativePlus's layer from `SampleRows` with the real RowPainter, LayoutCalculator and InfoBar, and writes `notes\preview\*_overlay.png`, `*_crop.png` and `wind_headings.png`. Use those crops as impeccable's visual input.

Confirmed from the renders:
- Allo resolves for every weight (FontFit test), and every row column fits with room to spare.
- **C3 is real:** the bar needs about 690 px of 580. GRIP is clipped to "GRIP 7" and TYRE is pushed off entirely. The DDU thread owns the priority collapse. Showing wind as whole km/h and dropping sky text when the track is wet save the most.
- **C2 is real:** in the crops, red and green lap times are the only faster/slower cue.
- New, **P1: LAST overlaps long driver names.** The game draws names up to about 45% of the width, and LAST starts at 43% (`pit_left_frac`), so "Full Send SimSport #327…" runs under the lap time. Either clip at the name's end (RowGrid already knows the row) or move LAST to start after the longest name the box shows.
- New, P2: the story arrow butts against the game's delta column with no gap, and the manufacturer icon touches 2-digit car numbers. Both are column-fraction tweaks.
- The wind arrow was rendering 2 px left of its slot. This is now fixed: the margin moved to the host, and the glyph is centred exactly.
