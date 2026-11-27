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

An iRacing overlay that expands on the stock **Relative** black box. It shows the
same relative running order, plus the three things the built-in box leaves out:

| Column | Meaning |
| --- | --- |
| `OUT` | Driver is on an out lap - they just exited the pits, tyres are cold |
| `PIT` | Driver is on pit road right now |
| `L12` | Tyre age - 12 laps since their last stop |
| `L6` | Tyre age - laps run since their last stop, counting up |
| `12.6` | Pit stop time - live while stopped, then frozen for five laps |
| `2:03.65` | Their last lap - red if faster than your reference lap (a threat), green if slower |
| `▲ 24` | Predicted iRating change if the race ended now - green up, red down, blue dash for level |

It draws **only these extra columns**, transparent and aligned to the stock box's own
row grid, so the two read as a single panel rather than a competing overlay.

## Lap time display

Lap times show in full (`2:03.65`) by default, and the colour carries the
faster/slower signal so the minute never has to be read to make a comparison.

Setting `show_minutes=false` switches to a sub-minute reading (`03.65`). That keeps
times either side of a minute boundary directly comparable, but it is only safe while
the laps sit in the same minute - a `3:20.17` lap would render `20.17` and read as the
fastest on screen. When the minutes differ, that mode falls back to a signed delta
(`+1.50`, shown italic) so the ordering can never invert.

## Following the scroll

The Relative box can be scrolled, which moves the player off the centre row. Nothing
in telemetry reports that offset, so the overlay finds the **amber highlight** on the
player's own row by scanning a narrow strip down the left of the box, and anchors
every column to it. Scroll the box and the columns follow.

If the highlight is scrolled out of view, the overlay **stops drawing entirely**.
Once the player's row is off screen there is no way to know which driver each row
belongs to, and showing pit and lap data against the wrong names would be worse than
showing nothing. It resumes the moment the highlight is visible again.

## Pit clock and tyre age

The stop time stays on screen after the stop rather than vanishing, with tyre age
beside it, then clears once it stops being useful:

| Stage | Shows | Look |
| --- | --- | --- |
| In the pits | `PIT  12.6` | Amber, counting up live |
| Out lap | `OUT  31.2` | **Green**, with the stop time frozen |
| 1-5 laps after | `L3   24.9` | Tyre age counting up, time dimmed beside it |
| 6+ laps after | `L12` | Time cleared, age keeps counting |
| Never pitted | blank | The age of a starting set is not knowable |

### Where the columns sit

The pit state and the stop clock are **not** adjacent - they bracket the licence
and iRating badges, one in the channel between the safety rating disc and the
licence pill, the other between the iRating number and the delta column.

Those badges are hidden in a bot race, which is where the columns were originally
placed: straight across the space the badges occupy in a real session, so `PIT`
overprinted the licence letter and the stop clock overprinted iRating. Splitting
the pair around them uses the two gaps the box genuinely leaves free, in any
session type.

Keeping the time through the out lap means you can still read a rival's stop after
they rejoin - exactly when the number matters most. After five laps it is history,
so only the time clears; the age keeps counting until they pit again.

Tyre age turns green for a fresh set of 2 laps or fewer.

The lap a driver pitted on is not shown separately - it is the same information as
the age, so only one of the two earns the space.

Timing uses `SessionTime`, the sim's monotonic clock. The stop duration freezes the
moment they cross back out of the pit lane.

Pit history belongs to one session, so it is **cleared whenever the session changes**
- moving from warmup to the grid, or practice to qualifying, starts from nothing.
Without that, a warmup stop would still be showing on the race grid. Sitting in the
pit box before a session starts is likewise never counted as a stop.

## Predicted iRating

The points each driver would gain or lose if the race finished with the field in
its current order, in the gap between their iRating and the delta column.

| Shown | Meaning |
| --- | --- |
| **▲ 24** green | Would gain 24 points |
| **▼ 31** red | Would lose 31 points |
| **–** blue | Level - no change either way |

iRacing does not publish its formula, so this follows the community
reconstruction the open-source calculators use: a pairwise probability model
where every driver is scored against every other, and the change is the gap
between where they finished and where their rating said they should. It is an
estimate of a hidden algorithm - **treat the sign and rough size as meaningful
and the exact number as indicative**.

It runs **outside a race too**, dimmed. The rating only really moves on a race
result, but the question is just as reasonable in practice, and gating it to
races left the column permanently empty in the session most people sit in. What
changes is the running order: track position means nothing in practice, where
cars join at different times on unrelated laps, so the field is ranked on best
lap there - the way the sim orders a practice screen. A dimmed reading means
"ranked on pace, not on a running order".

Drivers with no rating at all - rookies, AI - are left out of both the display
and the maths, so excluding them cannot leave a hole in the order the calculation
would read as a gap. Having no lap **yet** is different: early in a practice
session most of the field has no time, usually including you, so those drivers
are kept and ranked last rather than dropped.

The prediction runs over the **whole field**, not the rows on screen: a driver's
change depends on everyone they are being scored against.

## What the colour compares against

Normally your own last lap. While you are sat in the pits with no lap of your own,
it falls back to the **median lap of the field**, so the column still means something
before you have set a time.

## Installing

Unzip anywhere and run `RelativePlus.exe`. No installer; it needs the free
[.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0) (x64), and
Windows offers to fetch it on first run if it is missing.

The zip contains the exe, its icon, this README, and a starter config with the
proportions already tuned. Window position is deliberately left out, since it
would be someone else's monitor layout.

Nothing needs calibrating: the first run asks you to click the Relative box once.

## Building

Needs the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0). The build publishes
`RelativePlus.csproj` as a single framework-dependent exe.

```powershell
.\build.ps1
```

Output: `bin\RelativePlus.exe`

## Running

```powershell
.\bin\RelativePlus.exe
```

A **green plus** appears in the notification area while it runs. In locked mode
the overlay is click-through and draws nothing at all unless the Relative box is
open, so the tray entry is the only sign it is alive - its tooltip says which:
*waiting for iRacing*, *Relative box not open*, or *active*. Double-click it to
toggle edit mode, or right-click for *Edit alignment*, *Align to box*,
*Debug draw* (see below) and *Exit*.

### No global hotkeys

The tray is the **only** way into edit mode, and the alignment keys are ordinary
key events on the overlay window rather than a global keyboard poll. Nothing this
app listens for can reach you while you are driving.

That is a deliberate reversal. A polled hotkey fires wherever you are typing, so
F8 and the nudge keys were live in the sim's own chat box and in any other window
- adjusting the overlay behind your back. Scoping them to a window that can only
hold focus while editing removes the problem rather than working around it.

The cost is that edit mode needs a click to enter. That is the right trade for a
thing done once during setup and rarely again.

The **conditions bar hides with the box**. It is fed by telemetry rather than the
screen, so it would otherwise sit over the track on its own once detection had
hidden everything else, with nothing above it to say what it belonged to.

On a **first run** the overlay starts in **edit mode**, with a yellow border,
corner grips and a guide
line on every row. The **bright** guide is your own row - the stock Relative box pins
your car to a fixed row, so lining that guide up with your highlighted row aligns
everything else automatically.

Once it has been placed it **starts locked** instead, straight onto the box. The
saved window rectangle is what decides: the shipped config carries settings but
no placement, so the frame comes up exactly when there is still aligning to do.

To realign later, use the tray: **double-click the green plus**, or right-click it
and pick *Edit alignment*. There is deliberately no hotkey for this - see below.


These keys work **only while the overlay window has focus**, which it only does in
edit mode. Nothing here is a global hotkey, so none of it can fire while you are
driving or typing in chat.

| Input | Action |
| --- | --- |
| Drag | Move the overlay |
| Corner grips | Resize |
| **S** | Align to the box - click anywhere on it |
| Arrow keys | Move the frame 1px (hold **Shift** for 5px) |
| **Tab** or `]` | Select the next parameter |
| `[` | Select the previous parameter |
| `,` / `.` | Decrease / increase the selected parameter |
| **Shift** + `,` / `.` | Same, five steps at a time |
| **Esc** | Leave edit mode (or use the tray) |

### One way to adjust everything

Rather than a separate key per value, edit mode keeps a **selected parameter**.
**Tab** cycles through them and `,` / `.` adjust whichever is selected, so every
tunable is reached the same way and adding one costs no new hotkey. The hint bar
shows the selection, its live value, and its position in the list:

```
599x275  rows 9 (auto)  pitch 25.0   ◀ pit state x 0.592  (6/12) ▶   [arrows move] ...
```

The list follows the layout mode - twelve parameters with `derive_layout=true`,
seven with the absolute layout - so it never offers a value the active mode ignores.

Every parameter is clamped to a sensible range. Sliding a column moves both its
edges together so its width is preserved, even against a bound; the matching
width entry moves only the right edge and cannot collapse or invert the column.

| Parameter | What it moves |
| --- | --- |
| `row trim` | The whole row grid up / down, for fine vertical alignment |
| `title band`, `footer band` | Height of the box's title and footer bars |
| `lap time x` / `w` | Lap time column position / width |
| `pit state x` / `w` | Pit state column position / width |
| `stop clock x` / `w` | Stop clock column position / width |
| `font size` | Row text size; headers scale with it |
| `info bar h` | Height of the conditions bar |
| `opacity` | Locked-mode opacity (edit mode always draws opaque) |

## Aligning it

On a first run the overlay asks for one thing: **click anywhere on the Relative
box**. Later, press **S** in edit mode or pick *Align to box* from the tray.
Everything else is measured from the screen:

| Measured | How |
| --- | --- |
| Box rectangle | The sim draws a faint one-pixel border round the box, brighter than both sides; over bright scenery the translucent body also darkens what is behind it. Both are voted on per pixel over five frames, and the rectangle around your click with the most complete border wins |
| Row pitch | Autocorrelation of the text profile, so touching rows and empty slots do not confuse it |
| Row count | Slots between the amber title and the amber footer, empty ones included |
| Your row | The solid amber badge behind your position |
| Box title | Captured as a text mask, for recognising the box later |

The overlay hides itself while it reads the screen, so it never measures its own
drawing. The hint bar reports the size, rows, pitch and a confidence figure.

Nothing depends on resolution, HUD zoom or box opacity. If the box sits flush
against a screen edge, or its bottom edge is lost against a black dash, that side
is taken from the screen edge or placed from the footer instead.

**Columns are not placed automatically.** The gaps between the box's own content
are drawn as cyan bars, and columns are nudged onto them with `,` / `.` or by
dragging the column bands.

### Adjusting by hand

Edit mode always shows representative sample rows, even when the sim is connected,
so every column stays visible while you position it - real rows are often blank
between sessions, with no laps set and nobody having pitted yet.

The defaults are measured from a 599x275 box and should be close already.

Because the layout is proportional, changing the black box size in iRacing only
requires resizing the frame again - the columns rescale with it.

## Following the active black box

No telemetry variable says which black box is open, and `app.ini` is only written
on exit, so the overlay reads the **title off the screen**. Alignment captures the
Relative title as a text mask; four times a second the same pixels are re-read and
compared. Your own title matches at 0.9 or above, STANDINGS scores about 0.4
against a 0.7 threshold, and a closed box scores 0. Two misses in a row hide the
overlay, so one odd frame never blinks it off.

There is no calibration step. The mask lives in `bin\relative.title` and is
replaced every time you align. Without it the overlay always draws, as if the
Relative box were open.

**When the box moves** (garage to cockpit, or a different monitor layout) the title
stops matching where it was. After a second the overlay searches the whole desktop
in the background: first for the saved title at the same size, then for the amber
self-row badge at any size, confirming each hit with a full alignment whose title
must match. Found, it realigns and saves; not found, it retries at 1, 2, 4 then
every 8 seconds, so having another black box open costs almost nothing. It only
searches while iRacing is running, never in edit mode.

If you turn on `show_header`, the header text sits in the title bar and can break
the match; leave it off with detection in use.

### Debug draw

Right-click the tray icon and pick **Debug draw** to make the overlay render regardless
of what detection can see. It is a diagnostic, and it answers the one question the normal
behaviour cannot: when nothing is on screen, is the overlay broken, or did it simply not
recognise the box? Both look identical, because both draw nothing.

With it on, every gate is bypassed - the box title need not match, the amber highlight
need not be found, and iRacing need not be running at all. If the columns appear, the
overlay is working and the problem is recognition; align again with the Relative box
open to recapture its title. If they still do not, the problem is the overlay.

The frame turns **magenta** while it is on, and the tray tooltip reads *Debug draw -
ignoring detection*. That marking is not decoration: with no live telemetry the overlay
falls back to the same invented sample rows edit mode uses, and unmarked columns of made
up names and lap times sitting over the track would be taken for real ones.

It also forces full opacity, since a diagnostic seen through a low `opacity` setting is
as hard to read as the problem it was turned on to investigate. The overlay stays
click-through throughout - debug draw is a read-only view and never starts intercepting
mouse input meant for the sim.

The mode is **not saved**. It is for answering a question, not a way to run the overlay,
so a restart always comes back in the normal detecting mode.

### What each box shows

| Box | Columns |
| --- | --- |
| Relative | Pit state / pit lap, tyre age or pit clock, and last lap time |
| Anything else | Overlay hides itself, so it never draws over the wrong panel |

## Conditions bar

A strip below the box showing what matters in the moment:

| Field | Notes |
| --- | --- |
| `TRACK` | Track surface temperature (crew-reported). Blue below 22°C and red above 34°C, the band the grip score treats as ideal, so it changes colour exactly when `GRIP` starts to drop |
| `AIR` | Air temperature |
| `WIND` | Speed plus an arrow showing wind direction **relative to your car** - up is your car's nose, the arrow points the way the wind pushes you, and it dims below about 7 km/h, where the direction stops mattering |
| `RH` | Relative humidity |
| `TO GO` | Laps left to run. Exact in a lap-limited race, `~` prefixed when estimated from the clock in a timed race, `-` outside a race |
| `FUEL` | Laps the fuel aboard covers, from the median burn of your last five clean laps. In a race it turns **red** when that will not reach the end, followed by the litres per lap to save (`6.8 -0.12L`) |
| `INC` | Your incidents this session, with the count since your last stop in brackets (`6x (2)`). Lights up red for two seconds on each new incident |
| Conditions | Track wetness plus sky state, turning blue when the track is wet |
| `TYRE` | Grip left in **your** tyres, as a share of a fresh set |
| `GRIP` | How degraded the **track** is against ideal conditions, pinned to the far right |

Units follow the sim's own setting, so metric and imperial both read correctly.

When the bar is too narrow for everything - a small box, or a wide font - it drops
cells in a fixed order rather than overflowing: the sky text first, then `RH`, then
`INC`, then `AIR`, then the conditions text while the track is dry. A wet track keeps
its warning. `TRACK`, `WIND`, `TO GO`, `FUEL`, `TYRE` and `GRIP` always stay. The sky
text is also left out whenever the track is wet, since the wetness says more.

### How FUEL is measured

Fuel is read at each crossing of the line, and a lap counts only if it was clean: no
pit road, no fuel added, and seen from its start. The median of the last five clean
laps is the burn, so a single lap behind the safety car or in traffic does not swing
it. Until one clean lap is done it shows `-`.

TO GO counts the lap in progress, so the part of it already driven is taken off before
comparing. The save figure is what each remaining lap would have to use less to finish:
`burn - fuel / laps to go`.

### How TO GO is estimated

A lap-limited race reports a real count, so it is shown as-is. A timed race gives only a
clock, so the laps left are the time remaining divided by a lap time - and *which* lap
time turns out to matter enormously.

It is the **median of the field's last laps**, cars on pit road excluded. Not our own
time, and not anyone's best:

- Our own last lap is whatever we just did. An out lap, a spin, or a stint stuck in
  traffic is not the pace the rest of the race will run at.
- A **best** lap is optimistic by definition, so it inflates the count - and because a
  best lap keeps improving while the clock runs down, the estimate could *rise* as the
  race got shorter, making the countdown lurch.
- The median ignores the tail at both ends: a flying lap at one end, a car limping to the
  pits at the other.

**Until the field has set a lap, it shows `-`.** There is no honest estimate before then,
and the previous behaviour - falling back to a default lap time - produced a confident
number with no relationship to the track. A four-hour Nordschleife race read about 122
laps against a true figure near 30.

### Grip

One number for "compared to ideal conditions, how degraded is the grip". 100% is a dry,
temperate, calm track; 0% is one nobody should be racing on. It sits apart from the rest
of the bar, hard against the right edge, because it answers a different kind of question
- a summary rather than a reading - and because pinning it there stops it drifting as the
cells beside it change width.

| Shown | Meaning |
| --- | --- |
| **100%** green | Ideal, or near enough that nothing has left the normal envelope |
| **90-99%** green | Slightly outside the window - a cool morning, a breeze |
| **70-89%** amber | Worth knowing about: a cold or baking track, a strong crosswind |
| **40-69%** amber to red | Damp, or a genuine temperature extreme |
| **under 40%** red | Treat as a warning. Standing water, or several things at once |

**The normal racing window reads a flat 100%.** Every input is scored as a plateau -
level across the conditions people actually race in, falling only once a value leaves
that band - so an ordinary dry session does not sit at some arbitrary 85% that teaches
you to ignore the number. Anything below 100% means something genuinely left the
envelope.

What it reads, and how each behaves:

| Input | Ideal | Outside it |
| --- | --- | --- |
| Track wetness | Dry | The dominant term, and the only one that can force a red reading on its own |
| Track temp | 22-34°C | Below: rubber never comes in, the surface grains. Above: greasy, shedding marbles |
| Wind | Under 2 m/s | Only the crosswind and tailwind components count - a headwind presses the car down and is never penalised |
| Humidity | Under 60% | Scaled by how cold the track already is: damp air matters over a surface too cold to burn it off, and not otherwise |
| Precipitation | None | Falling rain on top of standing water, because a drying line is still getting worse while it rains |

The factors multiply, since the failure modes genuinely compound - a wet track that is
also cold is worse than either alone. Wetness additionally acts as a **ceiling**, not
just a multiplier: without that, a warm calm soaked track would read higher than a merely
damp cold one, which is exactly backwards.

**It is a heuristic, not a measurement.** iRacing publishes no grip value, so there is
nothing to fit the model against and nothing to validate it with. The ideal bands are a
documented convention - the sim describes both temperature failure modes without ever
putting numbers to them - and every one of them is a named constant at the top of
`GripModel.cs`, so they can be argued with and changed. Read the number as a trend and a
warning, not as a reading off the track.

Turn it off with `show_grip=false`.

### Tyre life

`TYRE` sits beside `GRIP` and uses the same colour ramp, because both read as "share of
the available grip left". They are deliberately **two numbers rather than one**:

`GRIP` is a property of the world - the track everyone is sharing. `TYRE` is a property
of your car, right now. Folded together, a reading of 78% could not tell you whether the
track had gone greasy or your tyres were finished, and those call for opposite responses:
drive around it, or pit for it.

```
RH 42%  TO GO ~18  Dry Clear   TYRE 82%  GRIP 99%
```

reads as *the track is perfect, your rubber is going off* - so the answer is the pit lane,
not a change of line.

#### Why it counts laps instead of reading wear

The SDK does publish per-tyre tread percentages (`LFwearL`, `RFwearM` and so on), and they
are the obvious thing to reach for. They are unusable here for three separate reasons, any
one of which would be fatal:

1. They report the **last removed set**, not the tyres currently fitted. During a stint
   they describe rubber that is already off the car.
2. iRacing **withholds live car telemetry for 20 minutes** during race sessions. Tools
   that read wear properly work around this by swapping the driver out during a stop,
   which an overlay cannot and should not do.
3. They exist for **your car only**. There is no `CarIdx`-indexed wear array.

So the age of the set, in laps, is the only signal actually available - and even that is
inferred by watching pit-road transitions.

#### The shape

Flat while the set is still fresh, then falling away on a curve to a floor of 55%. The
plateau is deliberate: a set is not measurably worse on lap 3 than on lap 1, and a number
that ticks down from the moment you leave the pits invites pitting early for no reason.
The falloff is quadratic rather than linear because that is how a stint actually feels -
a slow drift through the middle, then falling off a cliff at the end.

A GT3 set is expected to last 30 laps, and reads:

| Lap | 0 | 4 | 8 | 12 | 16 | 20 | 24 | 28 | 30+ |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| `TYRE` | 100% | 100% | 99% | 96% | 90% | 83% | 73% | 62% | 55% |

Flat for the first six laps, about a point a lap through the teens, and roughly three a
lap by the late twenties - then held at the floor once the set is spent.

Expected life is per class, matched on the class name the sim writes (`GT3`, `LMP2`) -
**not** `CarClassID`, which is a numeric id that moves between seasons and would silently
stop matching. An unrecognised class falls back to a rate between GT3 and LMP2, so a new
car reads plausibly rather than absurdly.

**There is no public dataset of iRacing per-class degradation rates** - this was searched
for specifically and does not exist - so the table is a documented convention derived from
typical stint lengths, not a measurement. `tyre_life_scale` stretches every entry at once
for a series running longer or shorter stints than the defaults assume.

#### The first stint

The age of a starting set is not knowable - the overlay never saw you fit it - so in a
**race** the car is assumed to have started on fresh rubber and the count runs from lap 1.
That is right almost always, and wrong only if you start on a used set.

Outside a race, and before a lap is complete, `TYRE` shows `-` rather than a guess. The
`L12` column keeps the stricter rule and stays blank until a stop is actually seen:
printing `L4` there would claim a stop that never happened.

Turn it off with `show_tyre_life=false`.

## Configuration

`bin\RelativePlus.cfg` is plain `key=value`:

| Key | Default | Notes |
| --- | --- | --- |
| `left`, `top` | 200, 200 | Position in virtual-screen pixels |
| `width`, `height` | 118, 190 | Size of the column strip |
| `font_size` | 14 | Row text size |
| `rows_each_side` | 3 | Cars shown above and below you |
| `opacity` | 0.92 | Locked-mode opacity |
| `show_header` | true | Column header row |
| `show_backing` | false | Translucent backing behind the columns |
| `show_minutes` | true | Full lap times rather than sub-minute |
| `derive_layout` | true | Derive the layout from the window rect (see above) |
| `visible_rows` | 9 | Driver rows the box shows. Measured by alignment |
| `title_frac` | 0.116 | Top of the row band, as a fraction of box height. Measured by alignment |
| `footer_frac` | 0.105 | Bottom of the row band, from the bottom. Measured by alignment |
| `pit_left_frac` | 0.375 | Lap time column left edge, fraction of box width |
| `last_right_frac` | 0.558 | Lap time column right edge |
| `pit_state_left_frac` | 0.592 | Pit state column, in the gap after the safety rating disc |
| `pit_state_right_frac` | 0.670 | Its right edge, stopping short of the licence pill |
| `pit_clock_left_frac` | 0.831 | Stop clock column, in the gap after the iRating number |
| `pit_clock_right_frac` | 0.899 | Its right edge, stopping short of the delta column |
| `show_info_bar` | true | Conditions bar below the box |
| `info_bar_height` | 34 | Its height in pixels |
| `show_grip` | true | Grip reading at the right of the conditions bar |
| `show_tyre_life` | true | Tyre life reading beside it |
| `tyre_life_scale` | 1.0 | Stretches expected tyre life for every class at once |
| `show_fuel` | true | Fuel laps in the conditions bar |
| `show_incidents` | true | Incident count in the conditions bar |
| `faster_class_window` | 3 | Seconds behind you a faster-class car gets the blue bar. 0 turns it off |

With `derive_layout=false` the older absolute values apply instead:
`self_row_offset`, `row_pitch`, `pit_width`, `last_width`, `column_gap`.

## Colour key

- **Red** lap time - faster than your reference lap (a threat)
- **Green** lap time - slower
- **Amber** - your own row
- **`OUT`** green, **`PIT`** amber, tyre age green when fresh and grey once worn
- Cars on pit road are dimmed
- **Blue bar** at the left edge of a row - a faster class closing from behind, the blue flag case
- Race story flashes **green** or **red** for a moment when a place changes hands

## Design notes

### Tests

```powershell
.	ests
un.ps1
```

Nine suites. Everything covered is either unobservable while the sim is running, or
wrong in a way that still looks plausible on screen - which is the same reason it went
unnoticed in the first place.

| Suite | Covers |
| --- | --- |
| `BoxAlignment` | One-click alignment against rendered scenes and real screenshots in `tests/fixtures` |
| `LayoutMetrics` | Derived column and row geometry |
| `ConfigRoundTrip` | Every setting surviving save then load |
| `PitTracking` | Pit laps, stop durations, out-lap windows, tow rejection |
| `LapFormatting` | Lap and pit time rendering, and the timed-race lap estimate |
| `IRatingPrediction` | The prediction's properties: ordering, zero-sum, degenerate fields |
| `SessionParsing` | The hand-rolled YAML scan, including malformed and CRLF input |
| `GripCoefficient` | The grip model's shape |
| `TyreLife` | The tyre degradation model's shape, pinned the same way |

The last six test pure logic with no SDK or WPF dependency, so each compiles standalone
from its source file plus `tests\Harness.cs`.

Two things worth knowing about what these pin:

**`IRatingPrediction` pins a known quirk rather than correct behaviour.** The field's
predicted changes sum to **+1**, not 0, for any field size. The large terms cancel
exactly, so the whole residual is the positional "fudge" correction, which works out to
+1 however many cars are entered. It is left alone: one point spread over a 60-car grid
is 0.017 points each against typical swings of +/-30, and the term is part of the
community reconstruction the column follows, so removing it would drift from the formula
everyone else's numbers come from.

**`SessionParsing` fixtures start with `---`.** The scan looks for `
DriverInfo:`, so a
fixture beginning at that key has no newline before it and parses as empty. Real session
YAML always opens with the document marker.

### Source layout

`src` is grouped by what the code is for, and the folders form a strict
dependency order - nothing lower reaches upward, and there are no cycles:

| Folder | Holds | Depends on |
| --- | --- | --- |
| `Configuration/` | `RelativePlus.cfg` load and save | nothing |
| `Telemetry/` | Shared-memory SDK reader, session YAML, the row model, iRating prediction, the grip model | nothing |
| `Screen/` | Desktop capture and everything read off pixels: finding the box, its rows, its title, the self-row badge | nothing |
| `Assets/` | Manufacturer sprite sheet and the CarID lookup | nothing |
| `Ui/` | Overlay window, conditions bar, tray icon, edit-mode chrome | `Assets`, `Configuration`, `Screen`, `Telemetry` |
| `Program.cs` | Entry point and composition root | all of the above |

Namespaces follow the folders (`RelativePlus.Telemetry` and so on), so a `using`
that crosses a layer is visible at the top of the file.

`Screen` sits below `Ui` rather than inside it because the sim's own screen is an
input to this program in the same way telemetry is: it is the only live source
for which black box is open and where the box has been scrolled to.

- Telemetry is read straight from the iRacing shared-memory file
  (`Local\IRSDKMemMapFileName`); there is no dependency on the C++ SDK or any
  third-party package. Buffer reads are tick-checked so a torn frame is skipped
  rather than displayed.
- The SDK does not expose "which lap did this car pit on", so `CarPitTracker`
  watches pit-road transitions per car and derives both the pit lap and the
  out-lap window itself.
- Telemetry runs on a background thread and publishes immutable snapshots to the
  UI thread, so a slow frame never blocks the sim read.

## Third-party

The overlay's typeface is [Allo](https://github.com/joshpuckett/allo) by Josh Puckett,
derived from Inter. Copyright 2026 Josh Puckett, copyright 2016 The Inter Project
Authors. It is embedded in the exe and licensed under the SIL Open Font License 1.1,
which ships beside it as `Allo-OFL.txt`.
