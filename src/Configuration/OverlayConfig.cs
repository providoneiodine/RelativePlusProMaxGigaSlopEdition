using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace RelativePlus.Configuration
{
    /// <summary>Flat key=value settings stored next to the executable.</summary>
    internal sealed class OverlayConfig
    {
        public double Left = 200;
        public double Top = 200;
        public double Width = 599;
        public double Height = 309;
        public double FontSize = 14;
        public int RowsEachSide = 3;
        public double Opacity = 1.0;
        public bool ShowHeader = false;

        // ---- Row-grid alignment against the stock Relative box ----
        /// <summary>
        /// Only used when <see cref="DeriveLayout"/> is false; otherwise computed from
        /// the window size.
        /// </summary>
        public double FirstRowOffset = 26;

        /// <summary>Vertical pitch between driver rows, in pixels.</summary>
        public double RowPitch = 25;

        /// <summary>
        /// When true the window matches the whole in-game black box and every element
        /// positions itself from that rectangle. Drag the frame onto the box and the
        /// layout follows.
        /// </summary>
        public bool DeriveLayout = true;

        /// <summary>Height of the box title bar, as a fraction of total height.</summary>
        public double TitleFrac = 0.02;

        /// <summary>Height of the footer bar, as a fraction of total height.</summary>
        public double FooterFrac = 0.02;

        /// <summary>Number of driver rows the box shows (odd, with you in the middle).</summary>
        public int VisibleRows = 11;

        /// <summary>
        /// Fine vertical trim in pixels, applied to every row. Nudges the grid onto the
        /// game's rows without disturbing the derived pitch.
        /// </summary>
        public double RowOffsetTrim = 0;

        // ---- Manufacturer icon ----
        /// <summary>Left edge of the manufacturer icon, as a fraction of width.</summary>
        public double CarIconLeftFrac = 0.09;

        /// <summary>Right edge of the manufacturer icon, as a fraction of width.</summary>
        public double CarIconRightFrac = 0.13;

        /// <summary>Draw the manufacturer icon.</summary>
        public bool ShowCarIcon = true;

        /// <summary>Left edge of the PIT column, as a fraction of total width.</summary>
        public double PitLeftFrac = 0.40;

        /// <summary>Right edge of the LAST column, as a fraction of total width.</summary>
        public double LastRightFrac = 0.55;

        // ---- Pit columns, bracketing the licence / iRating badges ----
        /// <summary>Left edge of the pit-state column, as a fraction of width.</summary>
        public double PitStateLeftFrac = 0.51;

        /// <summary>Right edge of the pit-state column, as a fraction of width.</summary>
        public double PitStateRightFrac = 0.58;

        /// <summary>Left edge of the stop-clock column, as a fraction of width.</summary>
        public double PitClockLeftFrac = 0.61;

        /// <summary>Right edge of the stop-clock column, as a fraction of width.</summary>
        public double PitClockRightFrac = 0.68;

        // ---- Race story / predicted iRating change ----
        /// <summary>Left edge of the shared column, as a fraction of width.</summary>
        public double IRatingLeftFrac = 0.810;

        /// <summary>Right edge of the shared column, as a fraction of width.</summary>
        public double IRatingRightFrac = 0.881;

        /// <summary>Draw places gained or lost since the start.</summary>
        public bool ShowRaceStory = true;

        /// <summary>Draw the predicted iRating change instead. Off by default.</summary>
        public bool ShowIRating = false;

        /// <summary>Width of the PIT column.</summary>
        public double PitWidth = 46;

        /// <summary>Width of the LAST column.</summary>
        public double LastWidth = 58;

        /// <summary>Gap between the PIT and LAST columns.</summary>
        public double ColumnGap = 6;

        /// <summary>Draw a translucent backing behind the columns.</summary>
        public bool ShowBacking = false;

        /// <summary>
        /// Show the minute in lap times ("2:03.65") rather than seconds only ("03.65").
        /// Full times are unambiguous across the minute barrier, and the colour carries
        /// the faster/slower signal either way.
        /// </summary>
        public bool ShowMinutes = true;

        /// <summary>Draw the title-row figures and the event strip below the box.</summary>
        public bool ShowInfoBar = true;

        /// <summary>Height of the event strip, in pixels. The pit rejoin panel adds the box footer to it.</summary>
        public double InfoBarHeight = 26;

        /// <summary>Draw track grip in the title row.</summary>
        public bool ShowGrip = true;

        /// <summary>Draw the tyre life reading beside the grip reading.</summary>
        public bool ShowTyreLife = true;

        /// <summary>
        /// Stretches the expected tyre life for every class at once. Above 1 for a
        /// series running longer stints than the defaults assume, below for shorter.
        /// </summary>
        public double TyreLifeScale = 1.0;

        /// <summary>Draw laps of fuel in the title row.</summary>
        public bool ShowFuel = true;

        /// <summary>Announce new incidents in the event strip.</summary>
        public bool ShowIncidents = true;

        /// <summary>Seconds behind us a faster-class car gets the blue bar; 0 turns it off.</summary>
        public double FasterClassWindow = 3.0;

        // Pit exit map window.
        public double PitMapLeft = 60, PitMapTop = 60, PitMapWidth = 300, PitMapHeight = 300;

        /// <summary>"track", "circle" or "line". Track falls back to circle until a lap is recorded.</summary>
        public string PitMapMode = "track";

        /// <summary>Seconds the map stays up after rejoining from pit exit.</summary>
        public double PitMapHideDelay = 8;
        public string PitMapRingColor = "#FF3B3B";

        /// <summary>Stop length in seconds; 0 estimates it from the pit service settings.</summary>
        public double PitServiceTime = 0;
        public double PitFuelRate = 2.5;
        public double PitTyreTime = 18;
        public double PitLaneLossDefault = 25;

        private readonly string _path;
        private bool _sawLeft, _sawTop, _sawWidth, _sawHeight;

        public OverlayConfig(string path) { _path = path; }

        public static string DefaultPath()
        {
            string dir = AppDomain.CurrentDomain.BaseDirectory;
            return Path.Combine(dir, "RelativePlus.cfg");
        }

        /// <summary>
        /// True when the loaded file carried a window rectangle, which is distinct from
        /// the file merely existing. The shipped config omits geometry, a window position
        /// being meaningful only on the monitor layout it was saved from, so a first run
        /// has settings but no placement - exactly when the alignment frame should appear.
        /// </summary>
        public bool HasGeometry { get; private set; }

        public void Load()
        {
            try
            {
                if (!File.Exists(_path)) return;
                foreach (string line in File.ReadAllLines(_path))
                {
                    // Trim the BOM too. An editor writing UTF-8 with a signature puts it
                    // on the first line, where it would become part of that line's key.
                    string s = line.Trim().TrimStart('\uFEFF');
                    if (s.Length == 0 || s.StartsWith("#")) continue;
                    int eq = s.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = s.Substring(0, eq).Trim();
                    string v = s.Substring(eq + 1).Trim();
                    Apply(k, v);
                }

                // All four, not any: a partial rectangle is not a placement.
                HasGeometry = _sawLeft && _sawTop && _sawWidth && _sawHeight;
            }
            catch (Exception) { /* fall back to defaults */ }
        }

        /// <summary>One key in the settings table, with its reader and writer.</summary>
        private sealed class Setting
        {
            public string Key;
            public Action<OverlayConfig, string> Read;
            public Func<OverlayConfig, string> Write;

            /// <summary>Comment lines written above this key.</summary>
            public string[] Notes;

            /// <summary>Leave a blank line above this key when saving.</summary>
            public bool Break;
        }

        private static Setting Num(string key, Func<OverlayConfig, double> get,
                                   Action<OverlayConfig, double> set,
                                   bool gap, params string[] notes)
        {
            return new Setting
            {
                Key = key,
                Read = delegate(OverlayConfig c, string v) { double d; if (TryD(v, out d)) set(c, d); },
                Write = delegate(OverlayConfig c) { return get(c).ToString(NumberFormat, CultureInfo.InvariantCulture); },
                Notes = notes,
                Break = gap
            };
        }

        private static Setting Int(string key, Func<OverlayConfig, int> get,
                                   Action<OverlayConfig, int> set,
                                   bool gap, params string[] notes)
        {
            return new Setting
            {
                Key = key,
                Read = delegate(OverlayConfig c, string v) { int i; if (int.TryParse(v, out i)) set(c, i); },
                Write = delegate(OverlayConfig c) { return get(c).ToString(CultureInfo.InvariantCulture); },
                Notes = notes,
                Break = gap
            };
        }

        private static Setting Str(string key, Func<OverlayConfig, string> get,
                                   Action<OverlayConfig, string> set,
                                   bool gap, params string[] notes)
        {
            return new Setting
            {
                Key = key,
                Read = delegate(OverlayConfig c, string v) { set(c, v); },
                Write = delegate(OverlayConfig c) { return get(c) ?? ""; },
                Notes = notes,
                Break = gap
            };
        }

        private static Setting Flag(string key, Func<OverlayConfig, bool> get,
                                    Action<OverlayConfig, bool> set,
                                    bool gap, params string[] notes)
        {
            return new Setting
            {
                Key = key,
                Read = delegate(OverlayConfig c, string v) { bool b; if (bool.TryParse(v, out b)) set(c, b); },
                Write = delegate(OverlayConfig c) { return get(c) ? "true" : "false"; },
                Notes = notes,
                Break = gap
            };
        }

        /// <summary>
        /// How a numeric setting is written. Six decimals, since column edges are
        /// fractions of the box width, where the third decimal is worth about half a
        /// pixel on a 599px panel and two would shift the column on every save.
        /// Trailing zeros are dropped, so a round number stays readable.
        /// </summary>
        private const string NumberFormat = "0.######";

        /// <summary>Every setting the file carries, in the order it is written.</summary>
        private static readonly Setting[] Settings =
        {
            Num("left", c => c.Left, (c, v) => { c.Left = v; c._sawLeft = true; }, false),
            Num("top", c => c.Top, (c, v) => { c.Top = v; c._sawTop = true; }, false),
            Num("width", c => c.Width, (c, v) => { c.Width = v; c._sawWidth = true; }, false),
            Num("height", c => c.Height, (c, v) => { c.Height = v; c._sawHeight = true; }, false),
            Num("font_size", c => c.FontSize, (c, v) => c.FontSize = v, false),
            Int("rows_each_side", c => c.RowsEachSide, (c, v) => c.RowsEachSide = v, false),
            Num("opacity", c => c.Opacity, (c, v) => c.Opacity = v, false),
            Flag("show_header", c => c.ShowHeader, (c, v) => c.ShowHeader = v, false),

            Num("self_row_offset", c => c.FirstRowOffset, (c, v) => c.FirstRowOffset = v, true,
                "Row-grid alignment against the stock Relative box.",
                "self_row_offset is the distance to YOUR row, which the box pins in place."),
            Num("row_pitch", c => c.RowPitch, (c, v) => c.RowPitch = v, false),
            Num("pit_width", c => c.PitWidth, (c, v) => c.PitWidth = v, false),
            Num("last_width", c => c.LastWidth, (c, v) => c.LastWidth = v, false),
            Num("column_gap", c => c.ColumnGap, (c, v) => c.ColumnGap = v, false),
            Flag("show_backing", c => c.ShowBacking, (c, v) => c.ShowBacking = v, false),
            Flag("show_minutes", c => c.ShowMinutes, (c, v) => c.ShowMinutes = v, false),

            Flag("derive_layout", c => c.DeriveLayout, (c, v) => c.DeriveLayout = v, true,
                "Size the window to the whole in-game black box and the layout",
                "derives itself from that rectangle. Alignment (S in edit mode)",
                "measures title_frac, footer_frac and visible_rows for you."),
            Num("title_frac", c => c.TitleFrac, (c, v) => c.TitleFrac = v, false),
            Num("footer_frac", c => c.FooterFrac, (c, v) => c.FooterFrac = v, false),
            Int("visible_rows", c => c.VisibleRows, (c, v) => c.VisibleRows = v, false),
            Num("row_offset_trim", c => c.RowOffsetTrim, (c, v) => c.RowOffsetTrim = v, false),

            Flag("show_car_icon", c => c.ShowCarIcon, (c, v) => c.ShowCarIcon = v, false,
                "Manufacturer icon, between the car number and the driver name."),
            Num("car_icon_left_frac", c => c.CarIconLeftFrac, (c, v) => c.CarIconLeftFrac = v, false),
            Num("car_icon_right_frac", c => c.CarIconRightFrac, (c, v) => c.CarIconRightFrac = v, false),

            Num("pit_left_frac", c => c.PitLeftFrac, (c, v) => c.PitLeftFrac = v, false),
            Num("last_right_frac", c => c.LastRightFrac, (c, v) => c.LastRightFrac = v, false),

            Num("pit_state_left_frac", c => c.PitStateLeftFrac, (c, v) => c.PitStateLeftFrac = v, false,
                "Pit columns bracket the licence / iRating badges: state in the",
                "gap before the licence pill, stop clock after the iRating number."),
            Num("pit_state_right_frac", c => c.PitStateRightFrac, (c, v) => c.PitStateRightFrac = v, false),
            Num("pit_clock_left_frac", c => c.PitClockLeftFrac, (c, v) => c.PitClockLeftFrac = v, false),
            Num("pit_clock_right_frac", c => c.PitClockRightFrac, (c, v) => c.PitClockRightFrac = v, false),

            Flag("show_race_story", c => c.ShowRaceStory, (c, v) => c.ShowRaceStory = v, false,
                "Race story (places gained/lost) or predicted iRating change, between",
                "the iRating number and the deltas. show_race_story picks which - turn",
                "it off to fall back to show_irating."),
            Flag("show_irating", c => c.ShowIRating, (c, v) => c.ShowIRating = v, false),
            Num("irating_left_frac", c => c.IRatingLeftFrac, (c, v) => c.IRatingLeftFrac = v, false),
            Num("irating_right_frac", c => c.IRatingRightFrac, (c, v) => c.IRatingRightFrac = v, false),

            Flag("show_info_bar", c => c.ShowInfoBar, (c, v) => c.ShowInfoBar = v, true,
                "Conditions and race figures in the box's title row, plus an event strip",
                "below the box that only appears when something changes."),
            Num("info_bar_height", c => c.InfoBarHeight, (c, v) => c.InfoBarHeight = v, false),
            Flag("show_grip", c => c.ShowGrip, (c, v) => c.ShowGrip = v, false,
                "Track grip in the title row (road glyph): how degraded grip is",
                "against ideal conditions, 0-100%. A heuristic over the published weather",
                "variables, not the sim's own grip figure, which it does not expose."),
            Flag("show_tyre_life", c => c.ShowTyreLife, (c, v) => c.ShowTyreLife = v, false,
                "Tyre life beside it (tyre glyph): grip left in YOUR tyres, as a share of a fresh set.",
                "Derived from laps on the set - the SDK's wear channels report the last",
                "removed set, are delayed 20 minutes in a race, and cover your car only."),
            Num("tyre_life_scale", c => c.TyreLifeScale, (c, v) => c.TyreLifeScale = v, false,
                "Stretches expected tyre life for every class at once. Above 1 for a",
                "series running longer stints than the defaults assume, below for shorter."),

            Flag("show_fuel", c => c.ShowFuel, (c, v) => c.ShowFuel = v, false,
                "Laps of fuel aboard in the title row, from the median burn of clean laps,",
                "with the margin to the finish. Red when it will not reach the end."),
            Flag("show_incidents", c => c.ShowIncidents, (c, v) => c.ShowIncidents = v, false,
                "Event card on each new incident, and a red card within 4x of the DQ limit."),
            Num("faster_class_window", c => c.FasterClassWindow, (c, v) => c.FasterClassWindow = v, false,
                "Blue bar on a faster-class car within this many seconds behind you. 0 turns it off."),

            Num("pitmap_left", c => c.PitMapLeft, (c, v) => c.PitMapLeft = v, true,
                "Pit exit map: shows on entering pit road, hides pitmap_hide_delay seconds",
                "after rejoining. Place it in edit mode; right-click it to change style."),
            Num("pitmap_top", c => c.PitMapTop, (c, v) => c.PitMapTop = v, false),
            Num("pitmap_width", c => c.PitMapWidth, (c, v) => c.PitMapWidth = v, false),
            Num("pitmap_height", c => c.PitMapHeight, (c, v) => c.PitMapHeight = v, false),
            Str("pitmap_mode", c => c.PitMapMode, (c, v) => c.PitMapMode = v, false,
                "track, circle or line. track draws circle until one clean lap is recorded."),
            Num("pitmap_hide_delay", c => c.PitMapHideDelay, (c, v) => c.PitMapHideDelay = v, false),
            Str("pitmap_ring_color", c => c.PitMapRingColor, (c, v) => c.PitMapRingColor = v, false),
            Num("pit_service_time", c => c.PitServiceTime, (c, v) => c.PitServiceTime = v, false,
                "Stop length in seconds. 0 estimates it from your pit service settings."),
            Num("pit_fuel_rate", c => c.PitFuelRate, (c, v) => c.PitFuelRate = v, false,
                "Starting guesses (litres/s, seconds for four tyres, seconds lost in the lane)",
                "until your own stops and the field's are measured."),
            Num("pit_tyre_time", c => c.PitTyreTime, (c, v) => c.PitTyreTime = v, false),
            Num("pit_lane_loss_default", c => c.PitLaneLossDefault, (c, v) => c.PitLaneLossDefault = v, false),
        };

        /// <summary>
        /// Keys accepted from an existing file but no longer meaningful, so an older
        /// config keeps loading. They are not written back. The pit_block pair placed
        /// both columns across the licence and iRating badges; last_left_frac has no
        /// effect, the lap time column taking its left edge from pit_left_frac.
        /// </summary>
        private static readonly string[] Obsolete =
        {
            "pit_block_left_frac", "pit_block_right_frac", "last_left_frac",
            // Old title-fingerprint detection and badge-derived pitch, replaced by alignment.
            "title_strip_frac", "match_threshold", "match_margin", "highlight_pitch_ratio",
        };

        private static readonly Dictionary<string, Setting> ByKey = BuildIndex();

        private static Dictionary<string, Setting> BuildIndex()
        {
            var index = new Dictionary<string, Setting>(StringComparer.Ordinal);
            foreach (var setting in Settings) index[setting.Key] = setting;

            // Accepted under its old name as well as its current one.
            index["first_row_offset"] = index["self_row_offset"];

            foreach (string dead in Obsolete) index[dead] = null;
            return index;
        }

        private void Apply(string k, string v)
        {
            Setting setting;
            // A known-but-obsolete key maps to null: recognised, and ignored.
            if (ByKey.TryGetValue(k, out setting) && setting != null) setting.Read(this, v);
        }

        private static bool TryD(string v, out double d)
        {
            return double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out d);
        }
        private static readonly object WriteLock = new object();

        /// <summary>Snapshots the settings now and writes the file on the thread pool, so a slow disk never stalls the UI.</summary>
        public void SaveInBackground()
        {
            string text = Serialize();
            System.Threading.Tasks.Task.Run(() => Write(text));
        }

        public void Save() { Write(Serialize()); }

        private void Write(string text)
        {
            if (text == null) return;
            lock (WriteLock)
            {
                try { File.WriteAllText(_path, text); }
                catch (Exception) { /* saving geometry is best-effort */ }
            }
        }

        private string Serialize()
        {
            try
            {
                var sb = new StringBuilder();
                sb.AppendLine("# RelativePlus overlay settings");
                sb.AppendLine("# Geometry is in virtual-screen pixels.");

                foreach (var setting in Settings)
                {
                    if (setting.Break) sb.AppendLine();
                    if (setting.Notes != null)
                        foreach (string note in setting.Notes) sb.AppendLine("# " + note);

                    sb.AppendLine(setting.Key + "=" + setting.Write(this));
                }

                return sb.ToString();
            }
            catch (Exception) { return null; }
        }
    }
}
