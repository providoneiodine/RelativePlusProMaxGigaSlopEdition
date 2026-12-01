using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using RelativePlus.Configuration;
using RelativePlus.Telemetry;
using RelativePlus.Ui.Events;

namespace RelativePlus.Ui
{
    /// <summary>
    /// Pit exit map: a traffic ribbon in seconds around where we would rejoin, plus a small
    /// track map zoomed on the pit sector. Shows on entering pit road and hides a few seconds after rejoining.
    /// Placed in the same edit mode as the relative: drag to move, corner to resize,
    /// right-click to change the map style.
    /// </summary>
    internal sealed class PitMapWindow : Window
    {
        private readonly OverlayConfig _cfg;
        private readonly TelemetryService _telemetry;
        private readonly MapCanvas _map = new MapCanvas();
        private readonly Thumb _grip = new Thumb();
        private readonly Grid _root = new Grid();

        private volatile TelemetrySnapshot _latest;
        private bool _editMode;
        private DateTime _hideAt = DateTime.MinValue;
        private PitMapData _sample;

        public PitMapWindow(OverlayConfig cfg, TelemetryService telemetry)
        {
            _cfg = cfg;
            _telemetry = telemetry;

            Title = "RelativePlus pit map";
            WindowStyle = WindowStyle.None;
            UiFont.Apply(this);
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;
            ShowActivated = false;

            Left = _cfg.PitMapLeft; Top = _cfg.PitMapTop;
            Width = Math.Max(120, _cfg.PitMapWidth); Height = Math.Max(80, _cfg.PitMapHeight);

            _grip.Width = _grip.Height = 14;
            _grip.HorizontalAlignment = HorizontalAlignment.Right;
            _grip.VerticalAlignment = VerticalAlignment.Bottom;
            _grip.Cursor = Cursors.SizeNWSE;
            _grip.Background = new SolidColorBrush(Color.FromRgb(250, 200, 60));
            _grip.DragDelta += delegate(object s, DragDeltaEventArgs e)
            {
                Width = Math.Max(120, Width + e.HorizontalChange);
                Height = Math.Max(80, Height + e.VerticalChange);
            };

            _root.Children.Add(_map);
            _root.Children.Add(_grip);
            Content = _root;

            MouseLeftButtonDown += delegate { if (_editMode) { try { DragMove(); } catch (InvalidOperationException) { } } };
            MouseRightButtonUp += delegate { if (_editMode) CycleMode(); };

            _telemetry.SnapshotReady += OnSnapshot;
            OverlayWindow.EditModeChanged += OnEditModeChanged;
            Closed += delegate
            {
                _telemetry.SnapshotReady -= OnSnapshot;
                OverlayWindow.EditModeChanged -= OnEditModeChanged;
            };
            SourceInitialized += delegate { ApplyMode(); };
            _editMode = OverlayWindow.EditModeActive;

            // Redraw at a fixed 15 Hz rather than per tick: the dots move a pixel at most.
            var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(66) };
            timer.Tick += delegate { Refresh(); };
            timer.Start();
        }

        private void OnSnapshot(TelemetrySnapshot snap) { _latest = snap; }

        private void OnEditModeChanged(bool editing)
        {
            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (_editMode && !editing) SaveGeometry();
                _editMode = editing;
                ApplyMode();
            }));
        }

        private void ApplyMode()
        {
            NativeWindow.SetClickThrough(this, !_editMode);
            _grip.Visibility = _editMode ? Visibility.Visible : Visibility.Collapsed;
            _map.EditFrame = _editMode;
            _map.InvalidateVisual();
            Refresh();
        }

        private void CycleMode()
        {
            _cfg.PitMapMode = _cfg.PitMapMode == "track" ? "circle" : _cfg.PitMapMode == "circle" ? "line" : "track";
            Refresh();
        }

        private void SaveGeometry()
        {
            _cfg.PitMapLeft = Left; _cfg.PitMapTop = Top;
            _cfg.PitMapWidth = Width; _cfg.PitMapHeight = Height;
            _cfg.SaveInBackground();
        }

        private void Refresh()
        {
            var snap = _latest;
            PitMapData data = snap != null && snap.Connected ? snap.PitMap : null;

            bool show;
            if (_editMode)
            {
                show = true;
                if (data == null || data.Cars.Count == 0) data = _sample ?? (_sample = SampleData());
            }
            else
            {
                bool inPits = data != null && data.ShowPit;
                if (inPits) _hideAt = DateTime.UtcNow.AddSeconds(Math.Max(0, _cfg.PitMapHideDelay));
                // Comes and goes with the relative, so it never floats over another box or app.
                show = data != null && DateTime.UtcNow < _hideAt && OverlayWindow.RelativeDrawn;
            }

            if (!show)
            {
                if (Visibility == Visibility.Visible) Hide();
                return;
            }
            if (Visibility != Visibility.Visible) { Show(); ApplyClickThroughAgain(); }

            // Redraw only on change; the static edit-mode sample otherwise re-rendered 15 times a second mid-drag.
            var ring = ParseColor(_cfg.PitMapRingColor, Color.FromRgb(255, 59, 59));
            if (ReferenceEquals(_map.Data, data) && _map.Mode == _cfg.PitMapMode && _map.RingColor == ring && _map.EditFrame == _editMode && !_map.Settling) return;
            _map.Mode = _cfg.PitMapMode;
            _map.RingColor = ring;
            _map.Data = data;
            _map.InvalidateVisual();
        }

        /// <summary>Show() can recreate styles, so click-through is set again when shown.</summary>
        private void ApplyClickThroughAgain() { NativeWindow.SetClickThrough(this, !_editMode); }

        private static Color ParseColor(string hex, Color fallback)
        {
            try { return (Color)ColorConverter.ConvertFromString(hex); }
            catch (Exception) { return fallback; }
        }

        /// <summary>A plausible field for placing the widget with no session running.</summary>
        private static PitMapData SampleData()
        {
            var d = new PitMapData { EntryPct = 0.93f, ExitPct = 0.06f, ServiceTime = 24f, TimeLost = 30f, EstimatedPitTime = 46f };
            float lap = 92f;
            float[] pcts = { 0.02f, 0.09f, 0.13f, 0.21f, 0.24f, 0.33f, 0.41f, 0.47f, 0.52f, 0.6f, 0.66f, 0.71f, 0.78f, 0.84f, 0.9f };
            float ring = 0.66f;
            for (int i = 0; i < pcts.Length; i++)
            {
                float gap = EstCurve.Wrap01(pcts[i] - ring + 0.5f) * lap - lap / 2;
                d.Cars.Add(new MapCar { CarIdx = i, CarNumber = (i + 2).ToString(CultureInfo.InvariantCulture), Pct = pcts[i],
                                        ClassId = 1, ClassColor = i % 4 == 0 ? 0x53C6FFu : 0xFFDA59u,
                                        RejoinGap = gap, ToExit = EstCurve.Wrap01(d.ExitPct - pcts[i]) * lap });
            }
            d.Cars.Add(new MapCar { CarIdx = 40, CarNumber = "1", Pct = 0.97f, IsSelf = true, OnPitRoad = true, ClassColor = 0xFFDA59u });
            d.Prediction = new RejoinPrediction
            {
                Valid = true, RingPct = ring, ClassPosition = 9,
                AheadNumber = "13", AheadGap = 1.3f, BehindNumber = "12", BehindGap = 2.4f,
                TrafficAheadNumber = "13", TrafficAheadGap = 1.3f, TrafficBehindNumber = "12", TrafficBehindGap = 2.4f
            };
            d.IsRace = true;
            d.LeaveNowLost = 18f; d.LeaveNowPosition = 6; d.LeaveNowPct = 0.79f;
            float[] stepPcts = { 0.55f, 0.6f, 0.66f, 0.72f, 0.78f, 0.84f };
            for (int k = 0; k < stepPcts.Length; k++) d.Steps.Add(new KeyValuePair<float, int>(stepPcts[k], 40 + 10 * k));
            d.LaneLearned = true; d.ServiceLearned = true;
            return d;
        }

        /// <summary>
        /// Traffic ribbon: the rejoin point as a straight strip in seconds (behind left, ahead
        /// right), the behind/ahead pair, the next cars at the pit exit and a small map zoomed
        /// on the pit sector. Drawn in a 300-wide frame and scaled, so it reads the same at any size.
        /// </summary>
        private sealed class MapCanvas : FrameworkElement
        {
            public PitMapData Data;
            public string Mode = "track";
            public Color RingColor;
            public bool EditFrame;

            /// <summary>True while the mini-map is still easing toward its framing, so the window keeps redrawing.</summary>
            public bool Settling;

            private const double W = 300, Span = 8;   // logical width; seconds each side of the rejoin
            private const double RibbonY = 34, X0 = 16, X1 = 284;

            // Low-opacity panel so the dense text reads over bright and dark scenes alike; edit mode adds the yellow frame.
            private static readonly Brush Panel = Freeze(new SolidColorBrush(Color.FromArgb(150, 8, 8, 10)));
            private static readonly Pen TrackPen = Freeze(new Pen(new SolidColorBrush(Color.FromRgb(120, 120, 128)), 4) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
            private static readonly Pen TrackEdge = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(200, 0, 0, 0)), 7) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
            private static readonly Pen Black = Freeze(new Pen(Brushes.Black, 1.2));
            private static readonly Pen White = Freeze(new Pen(Brushes.White, 1.6));
            private static readonly Pen Tick = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(120, 175, 175, 190)), 1));
            private static readonly Pen Rule = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)), 1));
            private static readonly Pen EditPen = Freeze(new Pen(new SolidColorBrush(Color.FromRgb(250, 200, 60)), 2));
            private static readonly Brush PitMark = Freeze(new SolidColorBrush(Color.FromRgb(250, 200, 60)));
            private static readonly Brush LabelBrush = Freeze(new SolidColorBrush(StripPalette.Label));
            private static readonly Brush ValueBrush = Freeze(new SolidColorBrush(StripPalette.Value));
            private static readonly Brush WarnBrush = Freeze(new SolidColorBrush(StripPalette.Warn));
            private static readonly Brush BehindBrush = Freeze(new SolidColorBrush(StripPalette.Behind));
            private static readonly Brush AheadBrush = Freeze(new SolidColorBrush(StripPalette.Ahead));
            private static readonly Typeface Semi = new Typeface(UiFont.Family, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

            private double _dpi = 1;
            private Brush _ring;
            private bool _guess;

            // Verdict hysteresis, matching the rejoin panel: on under 2.5 s, off over 3.0 s, each change held 0.5 s.
            private bool _traffic;
            private DateTime _pendingSince = DateTime.MinValue;

            // Mini-map view: a unit-square window onto the track, eased so it never jumps.
            private Rect _view = new Rect(0, 0, 1, 1);
            private Rect _inset;
            private string _mapMode;
            private TrackShape _shape;

            private static T Freeze<T>(T f) where T : Freezable { f.Freeze(); return f; }

            protected override void OnRender(DrawingContext dc)
            {
                var full = new Rect(0, 0, ActualWidth, ActualHeight);
                var d = Data;
                if (d != null || EditFrame) dc.DrawRoundedRectangle(Panel, EditFrame ? EditPen : null, full, 6, 6);
                if (d == null || ActualWidth < 1) return;

                _dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
                double k = ActualWidth / W, h = ActualHeight / k;
                dc.PushTransform(new ScaleTransform(k, k));

                var p = d.Prediction;
                bool valid = p != null && p.Valid;
                _guess = !(d.LaneLearned && d.ServiceLearned);
                byte alpha = d.Caution ? (byte)110 : (byte)255;
                _ring = Freeze(new SolidColorBrush(Color.FromArgb(alpha, RingColor.R, RingColor.G, RingColor.B)));

                // Ribbon first, then behind/ahead, then pit exit times and the map; empty sections drop out.
                double y = 12;
                if (valid)
                {
                    UpdateTraffic(p);
                    y = DrawRibbon(dc, d);
                    y = DrawGaps(dc, p, y);
                    dc.DrawLine(Rule, new Point(12, y), new Point(288, y));
                    y += 10;
                }
                double mapH = Math.Max(48, h - y - 10);
                bool queue = DrawExitQueue(dc, d, y, mapH);
                _inset = queue ? new Rect(136, y, 152, mapH) : new Rect(12, y, 276, mapH);
                DrawMiniMap(dc, d, valid);

                if (EditFrame && !UiFont.AlloLoaded)
                    Draw(dc, Text("Allo failed to load, using Segoe UI", RoleLabel, Semi, WarnBrush), 12, h - 16);
                dc.Pop();
            }

            // Three type roles, all SemiBold: label (10, caps), data (12), key value (18).
            private const double RoleLabel = 10, RoleData = 12, RoleKey = 18;

            private void UpdateTraffic(RejoinPrediction p)
            {
                double limit = _traffic ? 3.0 : 2.5;
                bool want = (!float.IsNaN(p.TrafficBehindGap) && p.TrafficBehindGap < limit) ||
                            (!float.IsNaN(p.TrafficAheadGap) && p.TrafficAheadGap < limit);
                if (want == _traffic) { _pendingSince = DateTime.MinValue; return; }
                if (_pendingSince == DateTime.MinValue) _pendingSince = DateTime.UtcNow;
                if ((DateTime.UtcNow - _pendingSince).TotalMilliseconds >= 500) { _traffic = want; _pendingSince = DateTime.MinValue; }
            }

            // ---- Ribbon ----

            private static double Px(double sec) { return (X0 + X1) / 2 + sec * (X1 - X0) / (2 * Span); }

            /// <summary>Draws the ribbon and its ring labels; returns the y below them.</summary>
            private double DrawRibbon(DrawingContext dc, PitMapData d)
            {
                var a = new Point(X0, RibbonY); var b = new Point(X1, RibbonY);
                dc.DrawLine(TrackEdge, a, b);
                dc.DrawLine(TrackPen, a, b);
                for (int v = -(int)Span; v <= Span; v += 2)
                    dc.DrawLine(Tick, new Point(Px(v), RibbonY + 6), new Point(Px(v), RibbonY + 9));

                // Nearest cars first, so when numbers would collide the closer car keeps its label.
                var cars = new List<MapCar>();
                foreach (var c in d.Cars) if (!c.IsSelf && !float.IsNaN(c.RejoinGap) && Math.Abs(c.RejoinGap) <= Span) cars.Add(c);
                cars.Sort((m, n) => Math.Abs(m.RejoinGap).CompareTo(Math.Abs(n.RejoinGap)));
                var taken = new List<Rect>();
                foreach (var c in cars)
                {
                    double x = Px(c.RejoinGap);
                    dc.DrawEllipse(ClassBrush(c.ClassColor), Black, new Point(x, RibbonY), 5.5, 5.5);
                    double w = TabWidth(c.CarNumber, RoleData, Semi);
                    var r = new Rect(x - w / 2 - 1, RibbonY - 23, w + 2, 15);
                    bool free = true;
                    foreach (var t in taken) if (t.IntersectsWith(r)) { free = false; break; }
                    if (free) { taken.Add(r); DrawTab(dc, c.CarNumber, x, r.Y, RoleData, Semi, ValueBrush, 0); }
                }

                bool hasSub = d.IsRace;
                // Hollow ring: leave the box this instant. It sits still while the field streams through.
                if (!float.IsNaN(d.LeaveNowLost))
                {
                    double off = d.TimeLost - d.LeaveNowLost;
                    string sooner = (_guess ? "~" : "") + off.ToString("0", CultureInfo.InvariantCulture) + " s sooner";
                    string sub = d.IsRace ? "P" + d.LeaveNowPosition + " · " + sooner : sooner;
                    hasSub = true;
                    if (off <= Span)
                    {
                        Ring(dc, new Point(Px(off), RibbonY), 8, true);
                        Label(dc, Px(off), 0, "LEAVE NOW", sub);
                    }
                    else Label(dc, X1, 1, "LEAVE NOW ▶", sub);
                }
                Ring(dc, new Point(Px(0), RibbonY), 10, false);
                Label(dc, Px(0), 0, float.IsNaN(d.LeaveNowLost) ? "YOU REJOIN" : "AFTER STOP", d.IsRace ? "P" + d.Prediction.ClassPosition : "");
                return RibbonY + (hasSub ? 66 : 54) - 10;
            }

            /// <summary>Ring name (label role) over its position or timing (data role); align 0 centres on x, 1 right-aligns.</summary>
            private void Label(DrawingContext dc, double x, int align, string head, string sub)
            {
                var t1 = Text(head, RoleLabel, Semi, LabelBrush);
                Draw(dc, t1, align == 0 ? x - t1.Width / 2 : x - t1.Width, RibbonY + 16);
                if (sub.Length > 0) DrawTab(dc, sub, x, RibbonY + 29, RoleData, Semi, ValueBrush, align == 0 ? 0 : 1);
            }

            private void Ring(DrawingContext dc, Point c, double r, bool hollow)
            {
                var pen = new Pen(_ring, hollow ? 2 : 3);
                if (_guess) pen.DashStyle = new DashStyle(new double[] { 2, 1.5 }, 0);
                dc.DrawEllipse(null, new Pen(Brushes.Black, hollow ? 4.5 : 6), c, r, r);
                dc.DrawEllipse(null, pen, c, r, r);
            }

            // ---- Behind / ahead, the rejoin panel's style ----

            /// <summary>Returns the y below the pair.</summary>
            private double DrawGaps(DrawingContext dc, RejoinPrediction p, double y)
            {
                double limit = _traffic ? 3.0 : 2.5;
                bool tb = _traffic && !float.IsNaN(p.TrafficBehindGap) && p.TrafficBehindGap < limit;
                bool ta = _traffic && !float.IsNaN(p.TrafficAheadGap) && p.TrafficAheadGap < limit;
                Draw(dc, Text("BEHIND", RoleLabel, Semi, BehindBrush), 12, y);
                DrawTab(dc, Car(p.TrafficBehindNumber) + PitText.Gap(p.TrafficBehindGap, true, _guess), 12, y + 13, RoleKey, Semi, tb ? WarnBrush : ValueBrush, -1);
                var al = Text("AHEAD", RoleLabel, Semi, AheadBrush);
                Draw(dc, al, 288 - al.Width, y);
                DrawTab(dc, Car(p.TrafficAheadNumber) + PitText.Gap(p.TrafficAheadGap, false, _guess), 288, y + 13, RoleKey, Semi, ta ? WarnBrush : ValueBrush, 1);
                return y + 42;
            }

            private static string Car(string n) { return string.IsNullOrEmpty(n) ? "" : "#" + n + " "; }

            // ---- Next cars at the pit exit ----

            /// <summary>Draws the pit exit queue in the left column; false (nothing drawn) when no exit times are known.</summary>
            private bool DrawExitQueue(DrawingContext dc, PitMapData d, double y, double h)
            {
                var q = new List<MapCar>();
                foreach (var c in d.Cars) if (!c.IsSelf && !float.IsNaN(c.ToExit) && c.ToExit > 0.3f) q.Add(c);
                if (q.Count == 0) return false;
                q.Sort((m, n) => m.ToExit.CompareTo(n.ToExit));
                Draw(dc, Text("PIT EXIT", RoleLabel, Semi, LabelBrush), 12, y);
                int rows = Math.Min(3, Math.Min(q.Count, (int)((h - 14) / 17)));
                for (int i = 0; i < rows; i++)
                {
                    double ry = y + 15 + i * 17;
                    DrawTab(dc, "#" + q[i].CarNumber, 12, ry, RoleData, Semi, ClassBrush(q[i].ClassColor), -1);
                    DrawTab(dc, q[i].ToExit.ToString("0.0", CultureInfo.InvariantCulture) + " s", 118, ry, RoleData, Semi, ValueBrush, 1);
                }
                return true;
            }

            // ---- Mini map, zoomed on the pit sector ----

            private void DrawMiniMap(DrawingContext dc, PitMapData d, bool valid)
            {
                _shape = Mode == "track" ? d.Shape : null;
                _mapMode = Mode == "line" ? "line" : (_shape != null ? "track" : "circle");
                EaseView(d, valid);

                dc.PushClip(new RectangleGeometry(_inset));
                if (_mapMode == "line")
                {
                    var a = PlaceLine(_view.Left - 1); var b = PlaceLine(_view.Right + 1);
                    dc.DrawLine(TrackEdge, a, b); dc.DrawLine(TrackPen, a, b);
                }
                else
                {
                    var geo = new StreamGeometry();
                    using (var ctx = geo.Open())
                    {
                        ctx.BeginFigure(Place(0f), false, true);
                        var pts = new List<Point>(TrackShape.Count);
                        for (int i = 1; i < TrackShape.Count; i++) pts.Add(Place(i / (float)TrackShape.Count));
                        ctx.PolyLineTo(pts, true, true);
                    }
                    geo.Freeze();
                    dc.DrawGeometry(null, TrackEdge, geo);
                    dc.DrawGeometry(null, TrackPen, geo);
                }

                const double r = 3.6;
                foreach (float pct in new[] { d.EntryPct, d.ExitPct })
                    if (pct >= 0f) { var pm = Place(pct); dc.DrawRectangle(PitMark, null, new Rect(pm.X - 2.5, pm.Y - 2.5, 5, 5)); }

                MapCar self = null;
                foreach (var c in d.Cars)
                {
                    if (c.IsSelf) { self = c; continue; }
                    var fill = ClassBrush(c.ClassColor);
                    if (c.OnPitRoad) dc.DrawEllipse(null, new Pen(fill, 1.4), Place(c.Pct), r * 0.8, r * 0.8);
                    else dc.DrawEllipse(fill, Black, Place(c.Pct), r, r);
                }

                if (valid)
                {
                    // Stepped total pit times: small hollow rings labelled in seconds.
                    var stepPen = new Pen(_ring, 1.4);
                    foreach (var s in d.Steps)
                    {
                        var sp = Place(s.Key);
                        if (!_inset.Contains(sp)) continue;
                        dc.DrawEllipse(null, stepPen, sp, r * 1.5, r * 1.5);
                        // A label beside a main ring would collide with it, so only the ring is drawn there.
                        if ((sp - Place(d.Prediction.RingPct)).Length < 16) continue;
                        if (!float.IsNaN(d.LeaveNowLost) && (sp - Place(d.LeaveNowPct)).Length < 16) continue;
                        var t = Text(s.Value.ToString(CultureInfo.InvariantCulture), RoleLabel, Semi, ValueBrush);
                        Draw(dc, t, sp.X - t.Width / 2, sp.Y - r * 1.5 - t.Height);
                    }
                    if (!float.IsNaN(d.LeaveNowLost)) RingSmall(dc, Place(d.LeaveNowPct), r * 2.2, true);
                    RingSmall(dc, Place(d.Prediction.RingPct), r * 2.6, false);
                }
                if (self != null) Chevron(dc, self.Pct, r * 1.15);
                dc.Pop();
            }

            private void RingSmall(DrawingContext dc, Point c, double rr, bool hollow)
            {
                var pen = new Pen(_ring, hollow ? 1.6 : 2.6);
                if (_guess) pen.DashStyle = new DashStyle(new double[] { 2, 1.5 }, 0);
                dc.DrawEllipse(null, new Pen(Brushes.Black, hollow ? 4 : 5.5), c, rr, rr);
                dc.DrawEllipse(null, pen, c, rr, rr);
            }

            /// <summary>Our car: a white chevron in a white ring, pointing the way we drive.</summary>
            private void Chevron(DrawingContext dc, float pct, double r)
            {
                Point at = Place(pct), ahead = Place(EstCurve.Wrap01(pct + 0.004f));
                double ang = Math.Atan2(ahead.Y - at.Y, ahead.X - at.X), cs = Math.Cos(ang), sn = Math.Sin(ang);
                Func<double, double, Point> P = (u, v) => new Point(at.X + u * cs - v * sn, at.Y + u * sn + v * cs);
                dc.DrawEllipse(null, new Pen(Brushes.Black, 3.6), at, r * 1.9, r * 1.9);
                dc.DrawEllipse(null, White, at, r * 1.9, r * 1.9);
                var g = new StreamGeometry();
                using (var ctx = g.Open())
                {
                    ctx.BeginFigure(P(r * 1.2, 0), true, true);
                    ctx.PolyLineTo(new[] { P(-r * 0.8, r * 0.9), P(-r * 0.3, 0), P(-r * 0.8, -r * 0.9) }, true, true);
                }
                g.Freeze();
                dc.DrawGeometry(Brushes.White, Black, g);
            }

            /// <summary>
            /// Frames the stretch from the after-stop ring forward to the pit exit (and us), with a
            /// margin; the whole track when that stretch is most of a lap or there is no prediction.
            /// </summary>
            private void EaseView(PitMapData d, bool valid)
            {
                Rect target = new Rect(0, 0, 1, 1);
                if (valid)
                {
                    float from = d.Prediction.RingPct - 0.04f;
                    float to = from;
                    foreach (float pct in new[] { d.ExitPct, SelfPct(d) })
                        if (pct >= 0f && EstCurve.Wrap01(pct - from) < 0.7f) to = Math.Max(to, from + EstCurve.Wrap01(pct - from));
                    to += 0.04f;
                    float len = to - from;
                    if (len < 0.15f) { from -= (0.15f - len) / 2; to = from + 0.15f; }
                    if (to - from < 0.7f)
                    {
                        double minX = 9, minY = 9, maxX = -9, maxY = -9;
                        for (int i = 0; i <= 40; i++)
                        {
                            var u = Raw(EstCurve.Wrap01(from + (to - from) * i / 40f));
                            minX = Math.Min(minX, u.X); maxX = Math.Max(maxX, u.X);
                            minY = Math.Min(minY, u.Y); maxY = Math.Max(maxY, u.Y);
                        }
                        target = new Rect(minX, minY, Math.Max(1e-3, maxX - minX), Math.Max(1e-3, maxY - minY));
                    }
                }
                if (_mapMode == "line") target = new Rect(target.X, 0, target.Width, 1);

                // Keep the inset's aspect ratio so the track is not stretched.
                double aspect = _inset.Width / _inset.Height;
                double tw = Math.Max(target.Width, target.Height * aspect), th = tw / aspect;
                target = new Rect(target.X + target.Width / 2 - tw / 2 - tw * 0.06, target.Y + target.Height / 2 - th / 2 - th * 0.06, tw * 1.12, th * 1.12);

                const double ease = 0.15;
                Settling = Math.Abs(target.X - _view.X) + Math.Abs(target.Y - _view.Y) + Math.Abs(target.Width - _view.Width) > 0.003;
                _view = new Rect(_view.X + (target.X - _view.X) * ease, _view.Y + (target.Y - _view.Y) * ease,
                                 _view.Width + (target.Width - _view.Width) * ease, _view.Height + (target.Height - _view.Height) * ease);
            }

            private static float SelfPct(PitMapData d)
            {
                foreach (var c in d.Cars) if (c.IsSelf) return c.Pct;
                return -1f;
            }

            /// <summary>Unit-square point for a lap fraction in the current style.</summary>
            private Point Raw(float pct)
            {
                pct = EstCurve.Wrap01(pct);
                if (_mapMode == "line") return new Point(pct, 0.5);
                if (_mapMode == "track" && _shape != null)
                {
                    float x, y;
                    _shape.At(pct, out x, out y);
                    return new Point(x, y);
                }
                double a = (pct * 360.0 - 90.0) * Math.PI / 180.0;   // start/finish at the top, clockwise
                return new Point(0.5 + Math.Cos(a) * 0.5, 0.5 + Math.Sin(a) * 0.5);
            }

            private Point Place(float pct) { return Place(Raw(pct)); }

            private Point Place(Point u)
            {
                return new Point(_inset.Left + (u.X - _view.X) / _view.Width * _inset.Width,
                                 _inset.Top + (u.Y - _view.Y) / _view.Height * _inset.Height);
            }

            private Point PlaceLine(double x) { return Place(new Point(x, 0.5)); }

            // ---- Text ----

            private FormattedText Text(string s, double size, Typeface face, Brush fill)
            {
                return new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, size, fill, _dpi);
            }

            private static void Draw(DrawingContext dc, FormattedText t, double x, double y) { dc.DrawText(t, new Point(x, y)); }

            // FormattedText cannot switch on Allo's tabular figures, so digits are set in equal cells by hand.
            private readonly Dictionary<double, double> _digitCell = new Dictionary<double, double>();

            private double DigitCell(double size, Typeface face)
            {
                double w;
                if (_digitCell.TryGetValue(size, out w)) return w;
                for (char c = '0'; c <= '9'; c++) w = Math.Max(w, Text(c.ToString(), size, face, Brushes.White).WidthIncludingTrailingWhitespace);
                _digitCell[size] = w;
                return w;
            }

            private double TabWidth(string s, double size, Typeface face)
            {
                double cell = DigitCell(size, face), w = 0;
                foreach (char c in s) w += char.IsDigit(c) ? cell : Text(c.ToString(), size, face, Brushes.White).WidthIncludingTrailingWhitespace;
                return w;
            }

            /// <summary>Draws s with fixed-width digits; align -1 left from x, 0 centred on x, 1 right to x.</summary>
            private void DrawTab(DrawingContext dc, string s, double x, double y, double size, Typeface face, Brush fill, int align)
            {
                double cell = DigitCell(size, face), w = TabWidth(s, size, face);
                double cx = align < 0 ? x : align == 0 ? x - w / 2 : x - w;
                foreach (char c in s)
                {
                    var t = Text(c.ToString(), size, face, fill);
                    double cw = char.IsDigit(c) ? cell : t.WidthIncludingTrailingWhitespace;
                    dc.DrawText(t, new Point(cx + (cw - t.WidthIncludingTrailingWhitespace) / 2, y));
                    cx += cw;
                }
            }

            private static readonly Dictionary<uint, Brush> ClassBrushes = new Dictionary<uint, Brush>();

            private static Brush ClassBrush(uint rgb)
            {
                if (rgb == 0) rgb = 0xDDDDDD;
                Brush b;
                if (!ClassBrushes.TryGetValue(rgb, out b))
                {
                    b = Freeze(new SolidColorBrush(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb)));
                    ClassBrushes[rgb] = b;
                }
                return b;
            }
        }
    }
}
