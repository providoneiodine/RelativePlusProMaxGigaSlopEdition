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

namespace RelativePlus.Ui
{
    /// <summary>
    /// Pit exit map: every car on a track outline, circle or line, with a ring where we
    /// would rejoin. Shows on entering pit road and hides a few seconds after rejoining.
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

        public PitMapWindow(OverlayConfig cfg, TelemetryService telemetry)
        {
            _cfg = cfg;
            _telemetry = telemetry;

            Title = "RelativePlus pit map";
            WindowStyle = WindowStyle.None;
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
            var timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(66) };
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
            _cfg.Save();
        }

        private void Refresh()
        {
            var snap = _latest;
            PitMapData data = snap != null && snap.Connected ? snap.PitMap : null;

            bool show;
            if (_editMode)
            {
                show = true;
                if (data == null || data.Cars.Count == 0) data = SampleData();
            }
            else
            {
                bool inPits = data != null && data.ShowPit;
                if (inPits) _hideAt = DateTime.UtcNow.AddSeconds(Math.Max(0, _cfg.PitMapHideDelay));
                show = data != null && DateTime.UtcNow < _hideAt;
            }

            if (!show)
            {
                if (Visibility == Visibility.Visible) Hide();
                return;
            }
            if (Visibility != Visibility.Visible) { Show(); ApplyClickThroughAgain(); }

            _map.Mode = _cfg.PitMapMode;
            _map.RingColor = ParseColor(_cfg.PitMapRingColor, Color.FromRgb(255, 43, 214));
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
            var d = new PitMapData { EntryPct = 0.93f, ExitPct = 0.06f, ServiceTime = 24f, TimeLost = 46f };
            float[] pcts = { 0.02f, 0.09f, 0.13f, 0.21f, 0.24f, 0.33f, 0.41f, 0.47f, 0.52f, 0.6f, 0.66f, 0.71f, 0.78f, 0.84f, 0.9f };
            for (int i = 0; i < pcts.Length; i++)
                d.Cars.Add(new MapCar { CarIdx = i, CarNumber = (i + 2).ToString(CultureInfo.InvariantCulture), Pct = pcts[i],
                                        ClassId = 1, ClassColor = i % 4 == 0 ? 0x53C6FFu : 0xFFDA59u });
            d.Cars.Add(new MapCar { CarIdx = 40, CarNumber = "1", Pct = 0.97f, IsSelf = true, OnPitRoad = true, ClassColor = 0xFFDA59u });
            d.Prediction = new RejoinPrediction
            {
                Valid = true, RingPct = 0.62f, ClassPosition = 9,
                AheadNumber = "11", AheadGap = 1.4f, BehindNumber = "12", BehindGap = 2.1f
            };
            float[] stepPcts = { 0.55f, 0.6f, 0.66f, 0.72f, 0.78f, 0.84f };
            for (int k = 0; k < stepPcts.Length; k++) d.Steps.Add(new KeyValuePair<float, int>(stepPcts[k], 40 + 10 * k));
            d.LaneLearned = true; d.ServiceLearned = true;
            return d;
        }

        /// <summary>Draws the map in one pass; no per-car elements, so it stays cheap at any field size.</summary>
        private sealed class MapCanvas : FrameworkElement
        {
            public PitMapData Data;
            public string Mode = "track";
            public Color RingColor;
            public bool EditFrame;

            // No panel when locked; in edit mode an almost clear fill keeps the window grabbable.
            private static readonly Brush GrabFill = Freeze(new SolidColorBrush(Color.FromArgb(18, 250, 200, 60)));
            private static readonly Pen TextHalo = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(230, 0, 0, 0)), 3) { LineJoin = PenLineJoin.Round });
            private static readonly Pen TrackPen = Freeze(new Pen(new SolidColorBrush(Color.FromRgb(120, 120, 128)), 4) { LineJoin = PenLineJoin.Round });
            private static readonly Pen TrackEdge = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(200, 0, 0, 0)), 7) { LineJoin = PenLineJoin.Round });
            private static readonly Pen Black = Freeze(new Pen(Brushes.Black, 1.2));
            private static readonly Pen SelfPen = Freeze(new Pen(Brushes.White, 2));
            private static readonly Pen EditPen = Freeze(new Pen(new SolidColorBrush(Color.FromRgb(250, 200, 60)), 2));
            private static readonly Pen StepPen = Freeze(new Pen(new SolidColorBrush(Color.FromRgb(255, 70, 60)), 2));
            private static readonly Pen StepHalo = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(220, 0, 0, 0)), 4.5));
            private static readonly Brush PitMark =Freeze(new SolidColorBrush(Color.FromRgb(250, 200, 60)));
            private static readonly Typeface Face = new Typeface(UiFont.Family, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

            private Rect _area;
            private TrackShape _shape;

            private static T Freeze<T>(T f) where T : Freezable { f.Freeze(); return f; }

            protected override void OnRender(DrawingContext dc)
            {
                var full = new Rect(0, 0, ActualWidth, ActualHeight);
                if (EditFrame) dc.DrawRoundedRectangle(GrabFill, EditPen, full, 6, 6);
                var d = Data;
                if (d == null) return;

                const double pad = 14, labelH = 34;
                // Text sits below the map; the 14px at the top leaves room for step-ring labels above the rings.
                _area = new Rect(pad, pad + 14, Math.Max(1, ActualWidth - 2 * pad), Math.Max(1, ActualHeight - 2 * pad - labelH - 14));
                _shape = Mode == "track" ? d.Shape : null;
                string mode = Mode == "line" ? "line" : (_shape != null ? "track" : "circle");

                DrawTrack(dc, mode);

                double r = Math.Max(3, Math.Min(_area.Width, _area.Height) * 0.022);
                DrawPitMark(dc, mode, d.EntryPct, r);
                DrawPitMark(dc, mode, d.ExitPct, r);

                MapCar self = null;
                foreach (var c in d.Cars)
                {
                    if (c.IsSelf) { self = c; continue; }
                    var fill = ClassBrush(c.ClassColor);
                    Point p = Place(mode, c.Pct);
                    if (c.OnPitRoad) dc.DrawEllipse(null, new Pen(fill, 1.6), p, r * 0.8, r * 0.8);
                    else dc.DrawEllipse(fill, Black, p, r, r);
                }
                // Our dot takes the pit-out ring's high-contrast colour so it never reads as another car.
                if (self != null)
                {
                    var selfFill = ClassBrush(((uint)RingColor.R << 16) | ((uint)RingColor.G << 8) | RingColor.B);
                    dc.DrawEllipse(selfFill, SelfPen, Place(mode, self.Pct), r * 1.35, r * 1.35);
                }

                if (d.Prediction != null && d.Prediction.Valid)
                {
                    // Stepped pit times: hollow rings, each labelled with its total pit time.
                    double dpiSteps = VisualTreeHelper.GetDpi(this).PixelsPerDip;
                    foreach (var step in d.Steps)
                    {
                        Point sp = Place(mode, step.Key);
                        dc.DrawEllipse(null, StepHalo, sp, r * 1.9, r * 1.9);
                        dc.DrawEllipse(null, StepPen, sp, r * 1.9, r * 1.9);
                        var ft = new FormattedText(Secs(step.Value, false), CultureInfo.InvariantCulture,
                                                   FlowDirection.LeftToRight, Face, 11, Brushes.White, dpiSteps);
                        DrawHaloText(dc, ft, new Point(sp.X - ft.Width / 2, sp.Y - r * 1.9 - ft.Height - 1), Brushes.White);
                    }

                    // Our estimate stays a solid dot in the ring colour, drawn last so it sits on top.
                    byte alpha = d.Caution ? (byte)110 : (byte)255;
                    var dot = new SolidColorBrush(Color.FromArgb(alpha, RingColor.R, RingColor.G, RingColor.B));
                    dc.DrawEllipse(dot, new Pen(Brushes.Black, 2), Place(mode, d.Prediction.RingPct), r * 1.7, r * 1.7);
                }

                DrawLabel(dc, d, pad, labelH);
            }

            private void DrawTrack(DrawingContext dc, string mode)
            {
                if (mode == "line")
                {
                    double y = _area.Top + _area.Height / 2;
                    dc.DrawLine(TrackEdge, new Point(_area.Left, y), new Point(_area.Right, y));
                    dc.DrawLine(TrackPen, new Point(_area.Left, y), new Point(_area.Right, y));
                    return;
                }
                if (mode == "circle")
                {
                    double rad = Math.Min(_area.Width, _area.Height) / 2;
                    var c = new Point(_area.Left + _area.Width / 2, _area.Top + _area.Height / 2);
                    dc.DrawEllipse(null, TrackEdge, c, rad, rad);
                    dc.DrawEllipse(null, TrackPen, c, rad, rad);
                    return;
                }

                var geo = new StreamGeometry();
                using (var ctx = geo.Open())
                {
                    ctx.BeginFigure(Place("track", 0f), false, true);
                    var pts = new List<Point>(TrackShape.Count);
                    for (int i = 1; i < TrackShape.Count; i++) pts.Add(Place("track", i / (float)TrackShape.Count));
                    ctx.PolyLineTo(pts, true, true);
                }
                geo.Freeze();
                dc.DrawGeometry(null, TrackEdge, geo);
                dc.DrawGeometry(null, TrackPen, geo);
            }

            private void DrawPitMark(DrawingContext dc, string mode, float pct, double r)
            {
                if (pct < 0f) return;
                Point p = Place(mode, pct);
                dc.DrawRectangle(PitMark, null, new Rect(p.X - r * 0.6, p.Y - r * 0.6, r * 1.2, r * 1.2));
            }

            /// <summary>Screen point for a lap fraction in the current style.</summary>
            private Point Place(string mode, float pct)
            {
                pct = EstCurve.Wrap01(pct);
                if (mode == "line")
                    return new Point(_area.Left + pct * _area.Width, _area.Top + _area.Height / 2);

                double side = Math.Min(_area.Width, _area.Height);
                double ox = _area.Left + (_area.Width - side) / 2, oy = _area.Top + (_area.Height - side) / 2;
                if (mode == "track" && _shape != null)
                {
                    float x, y;
                    _shape.At(pct, out x, out y);
                    return new Point(ox + x * side, oy + y * side);
                }

                // Start/finish at the top, running clockwise.
                double a = (pct * 360.0 - 90.0) * Math.PI / 180.0, rad = side / 2;
                return new Point(ox + rad + Math.Cos(a) * rad, oy + rad + Math.Sin(a) * rad);
            }

            /// <summary>Seconds as "45" / "45.3" under a minute, "1:05" / "1:05.3" from a minute up.</summary>
            private static string Secs(double s, bool tenths)
            {
                string fmt = tenths ? "00.0" : "00";
                if (s < 60) return s.ToString(tenths ? "0.0" : "0", CultureInfo.InvariantCulture);
                if (tenths) s = Math.Round(s, 1); else s = Math.Round(s);
                int m = (int)(s / 60);
                return m.ToString(CultureInfo.InvariantCulture) + ":" + (s - m * 60).ToString(fmt, CultureInfo.InvariantCulture);
            }

            private void DrawLabel(DrawingContext dc, PitMapData d, double pad, double labelH)
            {
                var p = d.Prediction;
                string line1 = p != null && p.Valid ? "P" + p.ClassPosition : "--";
                if (p != null && p.Valid)
                {
                    if (p.AheadNumber.Length > 0) line1 += "   #" + p.AheadNumber + " +" + p.AheadGap.ToString("0.0", CultureInfo.InvariantCulture);
                    if (p.BehindNumber.Length > 0) line1 += "   #" + p.BehindNumber + " -" + p.BehindGap.ToString("0.0", CultureInfo.InvariantCulture);
                }

                // A tilde marks figures still on defaults rather than learned.
                string line2 = "loss " + (d.LaneLearned ? "" : "~") + Secs(d.TimeLost, true) + (d.TimeLost < 60 ? "s" : "") +
                               "   stop " + (d.ServiceLearned ? "" : "~") + Secs(d.ServiceTime, true) + (d.ServiceTime < 60 ? "s" : "");
                if (d.Caution) line2 += "   caution";
                else if (Mode == "track" && d.Shape == null) line2 += d.RecordingShape ? "   recording track" : "   track after 1 clean lap";

                double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
                DrawHaloText(dc, new FormattedText(line1, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face, 14,
                                                   new SolidColorBrush(RingColor), dpi), new Point(pad, ActualHeight - pad - labelH + 4), new SolidColorBrush(RingColor));
                DrawHaloText(dc, new FormattedText(line2, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face, 11,
                                                   Brushes.Gainsboro, dpi), new Point(pad, ActualHeight - pad - labelH + 22), Brushes.Gainsboro);
            }

            /// <summary>Text with a dark outline, so it stays readable over the track with no panel behind it.</summary>
            private static void DrawHaloText(DrawingContext dc, FormattedText text, Point at, Brush fill)
            {
                Geometry g = text.BuildGeometry(at);
                dc.DrawGeometry(null, TextHalo, g);
                dc.DrawGeometry(fill, null, g);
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
