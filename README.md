# RelativePlus

> [!WARNING]
> ## ⚠️ This project is vibecoded
>
> **Almost all of the code in this repository was written by an AI coding assistant**, directed through prompts rather than typed by hand. Treat it as experimental software: expect rough edges, and review anything before you reuse it.
>
> ### AI disclosure rating: **AI-dev-B**
>
> Rated on the scale proposed by Benn Jordan in [*We Should Standardize Vibe Coding Ethics*](https://www.bennjordan.com/blog/we-should-standardize-vibe-coding-ethics). **AI-dev-B** means AI-written code is used throughout the software, including in areas that an experienced developer could not fully verify or understand.
>
> | Rating | Meaning (summarised) |
> |---|---|
> | NoAI | No AI used at all |
> | AI-aux | AI used only for auxiliary tasks (workflow, tooling); no AI-written code |
> | AI-UI | AI-written code limited to the UI or graphics |
> | AI-dev-A | AI-written code throughout, verified and understood by an experienced developer |
> | **AI-dev-B** ◀ | **AI-written code throughout, including parts the developer can't fully verify** |
> | AI-dev-C | Mostly AI-written, supervised by a novice developer |
> | AI-V | Entirely AI-written; support depends on AI |


An iRacing overlay that adds the information the stock **Relative** black box leaves
out. It draws transparent columns straight onto the box's own row grid, so the two read
as one panel, plus a conditions bar underneath and a pit exit map when you pit.

![RelativePlus over the stock Relative box](docs/demo.png)

## What it shows

**Per-row columns**

| Column | Shows |
| --- | --- |
| Car icon | Manufacturer logo |
| Pit state | `PIT` on pit road (amber), `OUT` on the out lap (green), then tyre age as `L12` (green while fresh) |
| Stop clock | Pit stop time, live while stopped, then held for five laps |
| Last lap | Red if faster than your reference lap (a threat), green if slower |
| Race story | Places gained or lost since the start, flashing on each change. Set `show_irating=true` to show the predicted iRating change instead |
| Blue bar | A faster class within `faster_class_window` seconds behind you |

The reference lap is your own last lap, or the field's median lap until you have one.
Cars on pit road are dimmed and your row is amber. Pit history resets with each session.

**Conditions bar**

| Cell | Shows |
| --- | --- |
| `TRACK` / `AIR` | Temperatures. Track turns blue below 22°C and red above 34°C |
| `WIND` | Speed and direction relative to your car's nose |
| `RH` | Humidity |
| `TO GO` | Laps left. Prefixed `~` when estimated from the clock in a timed race |
| `FUEL` | Laps of fuel from your last five clean laps. Red with the per-lap saving needed when it won't reach the end |
| `INC` | Incidents, with the count since your last stop |
| Sky / wetness | Track wetness and sky, blue when wet |
| `TYRE` | Estimated grip left in your tyres, from laps on the set and the class |
| `GRIP` | Track grip against ideal conditions. Reads 100% across the normal window |

Cells drop in a fixed order when the bar is too narrow. Units follow the sim's setting.

**Pit exit map**

Appears when you enter pit road and hides a few seconds after you rejoin. It shows every
car on a track outline (or a circle or line), with a ring where you will rejoin and your
own car in the same purple. The rejoin uses the pit lane loss learned per track from
every car's stops and your stop length from the pit service settings.

## Install and run

Unzip a release anywhere and run `RelativePlus.exe`. It needs the
[.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0) (x64).

On first run, click anywhere on the Relative box. The overlay measures the box, its rows
and its title from the screen, so resolution, HUD scale and opacity don't matter. After
that it follows the box on its own: it hides when another black box is open or your row
is scrolled out of view, and finds the box again if it moves.

A green plus in the tray shows it is running. Double-click it for edit mode, or
right-click for *Edit alignment*, *Align to box*, *Debug draw* (draw regardless of
detection) and *Exit*.

### Edit mode

Drag to move, use the corner grips to resize. The pit map is placed the same way, and
right-clicking it changes its style.

| Key | Action |
| --- | --- |
| **S** | Align to the box (click on it) |
| Arrows | Move 1px, **Shift** for 5px |
| **Tab** / `]`, `[` | Next / previous parameter |
| `,` / `.` | Decrease / increase it, **Shift** for five steps |
| **Esc** | Leave edit mode |

The keys only work while the overlay has focus in edit mode, so nothing fires while you
drive or type in chat.

## Configuration

Settings live in `RelativePlus.cfg` beside the exe as `key=value`. Most are set by
alignment and edit mode. The ones worth knowing:

| Key | Default | Notes |
| --- | --- | --- |
| `show_minutes` | true | Full lap times. `false` shows seconds only, falling back to a delta across a minute boundary |
| `show_race_story` / `show_irating` | true / false | What the shared column shows |
| `show_car_icon`, `show_info_bar`, `show_fuel`, `show_incidents`, `show_grip`, `show_tyre_life` | true | Toggle each element |
| `tyre_life_scale` | 1.0 | Stretch expected tyre life for longer or shorter stints |
| `faster_class_window` | 3 | Seconds for the blue bar. 0 turns it off |
| `opacity` | 1.0 | Locked-mode opacity |
| `pitmap_mode` | track | `track`, `circle` or `line` |
| `pitmap_hide_delay` | 8 | Seconds the map stays up after rejoining |
| `pitmap_ring_color` | `#FF3B3B` | Rejoin rings on the ribbon and map |
| `pit_service_time` | 0 | Fixed stop length. 0 estimates it from the pit service settings |

## Accuracy

Predicted iRating, `GRIP` and `TYRE` are estimates. iRacing publishes no formula for
iRating and no grip or live wear data, so read them as trends, not exact figures. The
iRating model follows the community reconstruction used by open-source calculators.
The grip and tyre constants are at the top of `GripModel.cs` and `TyreModel.cs`.

## Building

Needs the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```powershell
.\build.ps1             # bin\RelativePlus.exe
.\tests\run.ps1         # test suites, no sim needed
.\release.ps1 -Version 1.2.0   # zip in dist\
```

`tests\live.ps1` runs probes against a live sim session. The screenshot alignment tests
read `tests\fixtures`, which is kept local, and are skipped without it.

Telemetry is read directly from iRacing's shared memory, and screen capture uses DXGI
desktop duplication.

## Third-party

- [Allo](https://github.com/joshpuckett/allo) by Josh Puckett, derived from Inter.
  Copyright 2026 Josh Puckett, copyright 2016 The Inter Project Authors. Embedded in the
  exe under the SIL Open Font License 1.1, shipped beside it as `Allo-OFL.txt`.
- [Vortice.Windows](https://github.com/amerkoleci/Vortice.Windows) (MIT) for DXGI capture.
