using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using RelativePlus.Telemetry;

namespace RelativePlus.Ui
{
    /// <summary>Conditions strip drawn below the black box.</summary>
    internal sealed class InfoBar
    {
        private readonly Border _root = new Border();

        /// <summary>
        /// Holds the cells. Docked into <see cref="_dock"/> rather than filling the
        /// border, so the grip cell can pin to the far edge without the two fighting
        /// over the space between them.
        /// </summary>
        private readonly StackPanel _panel = new StackPanel { Orientation = Orientation.Horizontal };
        private readonly DockPanel _dock = new DockPanel { LastChildFill = false };

        private readonly TextBlock _track = new TextBlock();
        private readonly TextBlock _air = new TextBlock();
        private readonly TextBlock _wind = new TextBlock();
        private readonly TextBlock _cond = new TextBlock();
        private readonly TextBlock _humidity = new TextBlock();
        private readonly TextBlock _laps = new TextBlock();
        private readonly TextBlock _fuel = new TextBlock();
        private readonly TextBlock _incidents = new TextBlock();

        // Cells the bar drops, in this order, when it is too narrow for everything.
        private StackPanel _airCell, _rhCell, _fuelCell, _incCell;
        private string _fitKey;

        /// <summary>When the incident cell stops being lit, and the count it last showed.</summary>
        private long _incidentFlashUntil;
        private int _lastIncidents = -1;
        private const int IncidentFlashMs = 2000;
        private static readonly Brush IncidentFlash = Frozen(Color.FromArgb(110, 235, 80, 70));

        private static readonly Color Cold = Color.FromRgb(90, 190, 250);
        private static readonly Color Hot = Color.FromRgb(235, 80, 70);
        private readonly TextBlock _grip = new TextBlock();
        private readonly StackPanel _gripCell =
            new StackPanel { Orientation = Orientation.Horizontal };

        private readonly TextBlock _tyre = new TextBlock();
        private readonly StackPanel _tyreCell =
            new StackPanel { Orientation = Orientation.Horizontal };

        private readonly Path _arrow = new Path();
        private readonly RotateTransform _arrowRotate = new RotateTransform();

        private static readonly Color Label = Color.FromArgb(165, 175, 175, 190);
        private static readonly Color Value = Color.FromRgb(238, 238, 245);
        private static readonly Color Accent = Color.FromRgb(250, 205, 60);

        // Grip ramp: green while the track is in its normal window, amber as it leaves
        // it, red once it is a genuine warning.
        private static readonly Color GripGood = Color.FromRgb(90, 210, 110);
        private static readonly Color GripFair = Color.FromRgb(250, 205, 60);
        private static readonly Color GripPoor = Color.FromRgb(235, 80, 70);

        public UIElement Root { get { return _root; } }

        public InfoBar()
        {
            _root.Background = new SolidColorBrush(Color.FromArgb(220, 10, 10, 13));
            _root.BorderThickness = new Thickness(0, 1, 0, 0);
            _root.BorderBrush = new SolidColorBrush(Color.FromArgb(60, 250, 205, 60));
            _root.Padding = new Thickness(10, 0, 10, 0);
            _root.Child = _dock;
            _panel.VerticalAlignment = VerticalAlignment.Center;

            DockPanel.SetDock(_panel, Dock.Left);
            _dock.Children.Add(_panel);

            AddCell("TRACK", _track);
            _airCell = AddCell("AIR", _air);
            AddWindCell();
            _rhCell = AddCell("RH", _humidity);
            AddCell("TO GO", _laps);
            _fuelCell = AddCell("FUEL", _fuel);
            _incCell = AddCell("INC", _incidents);
            AddCell("", _cond);

            BuildGripCell();

            // Docked right AFTER the grip cell, so it lands to the LEFT of it: GRIP stays
            // hard against the edge where it has been, and TYRE sits inboard of it.
            BuildTyreCell();
        }

        /// <summary>
        /// The grip reading, pinned to the far right. It answers a different question
        /// from the rest of the bar - a summary rather than a reading - so it sits apart
        /// from them rather than at the end of the queue, where it would drift as the
        /// cells beside it changed width.
        /// </summary>
        private void BuildGripCell()
        {
            var lb = new TextBlock
            {
                Text = "GRIP",
                Foreground = new SolidColorBrush(Label),
                FontFamily = UiFont.Family,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 4, 0)
            };
            _gripCell.Children.Add(lb);
            _gripCell.Tag = lb;

            _grip.Foreground = new SolidColorBrush(Value);
            _grip.FontFamily = UiFont.Family;
            _grip.FontWeight = FontWeights.Bold;
            _grip.VerticalAlignment = VerticalAlignment.Center;
            _gripCell.Children.Add(_grip);

            _gripCell.VerticalAlignment = VerticalAlignment.Center;
            _gripCell.Margin = new Thickness(14, 0, 0, 0);
            DockPanel.SetDock(_gripCell, Dock.Right);
            _dock.Children.Add(_gripCell);
        }

        /// <summary>
        /// Tyre life, beside the grip reading. The two sit together because they answer
        /// the same question from opposite sides - how much grip is there - but stay
        /// separate numbers because the answers call for opposite responses: a greasy
        /// track is driven around, a worn set is pitted for.
        /// </summary>
        private void BuildTyreCell()
        {
            var lb = new TextBlock
            {
                Text = "TYRE",
                Foreground = new SolidColorBrush(Label),
                FontFamily = UiFont.Family,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 4, 0)
            };
            _tyreCell.Children.Add(lb);
            _tyreCell.Tag = lb;

            _tyre.Foreground = new SolidColorBrush(Value);
            _tyre.FontFamily = UiFont.Family;
            _tyre.FontWeight = FontWeights.Bold;
            _tyre.VerticalAlignment = VerticalAlignment.Center;
            _tyreCell.Children.Add(_tyre);

            _tyreCell.VerticalAlignment = VerticalAlignment.Center;
            _tyreCell.Margin = new Thickness(14, 0, 0, 0);
            DockPanel.SetDock(_tyreCell, Dock.Right);
            _dock.Children.Add(_tyreCell);
        }

        /// <summary>Shows or hides the tyre life reading, per show_tyre_life.</summary>
        public void SetTyreLifeVisible(bool visible)
        {
            _tyreCell.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        }

        /// <summary>Shows or hides the grip reading, per show_grip.</summary>
        public void SetGripVisible(bool visible)
        {
            _gripCell.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        }

        /// <summary>
        /// Green through amber to red. Flat green above the point where the model only
        /// ever reads below 100 for a real reason, so an ordinary dry day is not amber.
        /// </summary>
        private static Color GripColor(double percent)
        {
            if (percent >= 90.0) return GripGood;
            if (percent >= 70.0) return Blend(GripFair, GripGood, (percent - 70.0) / 20.0);
            if (percent >= 40.0) return Blend(GripPoor, GripFair, (percent - 40.0) / 30.0);
            return GripPoor;
        }

        /// <summary>Mixes towards <paramref name="b"/> as t goes 0 to 1.</summary>
        private static Color Blend(Color a, Color b, double t)
        {
            t = t < 0 ? 0 : (t > 1 ? 1 : t);
            return Color.FromRgb(
                (byte)(a.R + (b.R - a.R) * t),
                (byte)(a.G + (b.G - a.G) * t),
                (byte)(a.B + (b.B - a.B) * t));
        }

        private static Brush Frozen(Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        /// <summary>Shows or hides the fuel cell, per show_fuel.</summary>
        public void SetFuelVisible(bool visible) { _showFuel = visible; _fitKey = null; }

        /// <summary>Shows or hides the incident cell, per show_incidents.</summary>
        public void SetIncidentsVisible(bool visible) { _showIncidents = visible; _fitKey = null; }

        private bool _showFuel = true, _showIncidents = true;

        private StackPanel AddCell(string label, TextBlock value)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 14, 0) };
            if (!string.IsNullOrEmpty(label))
            {
                var lb = new TextBlock
                {
                    Text = label,
                    Foreground = new SolidColorBrush(Label),
                    FontFamily = UiFont.Family,
                    FontWeight = FontWeights.SemiBold,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 4, 0)
                };
                sp.Children.Add(lb);
                sp.Tag = lb;
            }
            value.Foreground = new SolidColorBrush(Value);
            value.FontFamily = UiFont.Family;
            value.FontWeight = FontWeights.SemiBold;
            value.VerticalAlignment = VerticalAlignment.Center;
            sp.Children.Add(value);
            _panel.Children.Add(sp);
            return sp;
        }

        private void AddWindCell()
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 14, 0) };

            var lb = new TextBlock
            {
                Text = "WIND",
                Foreground = new SolidColorBrush(Label),
                FontFamily = UiFont.Family,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 4, 0)
            };
            sp.Children.Add(lb);
            sp.Tag = lb;

            // Block arrow: the head is three times the shaft's width, so the direction
            // still reads once the glyph is a few pixels tall on a distant screen. Drawn
            // centred in a 16 px square so it rotates about its own middle.
            _arrow.Data = Geometry.Parse("M 8,1.5 L 13.5,7.5 L 9.75,7.5 L 9.75,14.5 L 6.25,14.5 L 6.25,7.5 L 2.5,7.5 Z");
            _arrow.Fill = new SolidColorBrush(Accent);
            _arrow.Stretch = Stretch.None;
            _arrow.Width = 16;
            _arrow.Height = 16;
            _arrow.VerticalAlignment = VerticalAlignment.Center;
            _arrowRotate.CenterX = 0;
            _arrowRotate.CenterY = 0;
            _arrow.RenderTransform = _arrowRotate;
            _arrow.RenderTransformOrigin = new Point(0.5, 0.5);

            // Wrap so the rotated arrow keeps a stable slot in the row.
            var host = new Grid { Width = 16, Height = 16, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0) };
            _arrow.HorizontalAlignment = HorizontalAlignment.Center;
            host.Children.Add(_arrow);
            sp.Children.Add(host);

            _wind.Foreground = new SolidColorBrush(Value);
            _wind.FontFamily = UiFont.Family;
            _wind.FontWeight = FontWeights.SemiBold;
            _wind.VerticalAlignment = VerticalAlignment.Center;
            sp.Children.Add(_wind);

            _panel.Children.Add(sp);
        }

        public void SetFontSize(double size)
        {
            double label = Math.Max(8, size - 3);
            foreach (var child in _panel.Children) SizeCell(child as StackPanel, size, label);

            // The grip cell is docked separately, so it is not among _panel's children.
            SizeCell(_gripCell, size, label);
            SizeCell(_tyreCell, size, label);
        }

        private static void SizeCell(StackPanel sp, double size, double label)
        {
            if (sp == null) return;
            var lb = sp.Tag as TextBlock;
            if (lb != null) lb.FontSize = label;
            foreach (var c in sp.Children)
            {
                var tb = c as TextBlock;
                if (tb != null && tb != lb) tb.FontSize = size;
            }
        }

        public void Update(Conditions c)
        {
            if (c == null || !c.Valid)
            {
                _track.Text = _air.Text = _wind.Text = _cond.Text = _humidity.Text = _laps.Text = "-";
                _fuel.Text = _incidents.Text = "-";
                _track.Foreground = new SolidColorBrush(Value);
                _condBase = "-";
                _condSky = "";
                Fit("");
                _grip.Text = _tyre.Text = "-";
                _grip.Foreground = new SolidColorBrush(Label);
                _tyre.Foreground = new SolidColorBrush(Label);
                return;
            }

            _track.Text = c.TempText(c.TrackTemp);
            // Turns colour exactly where the grip model leaves its ideal band, so TRACK and
            // GRIP never disagree. No weather yet reads as zero, which is not a cold track.
            _track.Foreground = new SolidColorBrush(!c.HasGrip ? Value
                : c.TrackTemp < GripModel.TrackIdealLowC ? Cold
                : c.TrackTemp > GripModel.TrackIdealHighC ? Hot
                : Value);
            _air.Text = c.TempText(c.AirTemp);
            _humidity.Text = (c.Humidity * 100f).ToString("0", CultureInfo.InvariantCulture) + "%";

            _wind.Text = c.WindSpeedDisplay.ToString("0", CultureInfo.InvariantCulture) + " " + c.WindUnit;

            // The arrow points the way the wind pushes the car. At 0 rad the wind comes
            // at the nose, so the arrow points down the screen, towards the driver.
            _arrowRotate.Angle = c.WindRelativeToCar * 180.0 / Math.PI + 180.0;

            // Calm winds have no meaningful direction, so mute the arrow. Same threshold
            // the grip model treats as calm.
            _arrow.Opacity = c.WindSpeedMs < GripModel.WindCalmMs ? 0.25 : 1.0;

            _laps.Text = c.LapsRemainingText;
            // An estimate is dimmer than a hard lap count.
            _laps.Foreground = new SolidColorBrush(
                c.IsRace && c.LapsRemaining >= 0
                    ? (c.LapsAreEstimated ? Color.FromArgb(210, 238, 238, 245) : Accent)
                    : Label);

            // Fuel laps, red with the per-lap save when it will not reach the end.
            string save = c.FuelSaveText;
            _fuel.Text = c.FuelText + (save.Length > 0 ? " " + save : "");
            _fuel.Foreground = new SolidColorBrush(!c.HasFuel ? Label : c.FuelShort ? Hot : Value);

            // Lit once on each new incident, then left alone.
            _incidents.Text = c.IncidentText;
            long now = Environment.TickCount64;
            if (_lastIncidents >= 0 && c.Incidents > _lastIncidents) _incidentFlashUntil = now + IncidentFlashMs;
            _lastIncidents = c.Incidents;
            _incCell.Background = now < _incidentFlashUntil ? IncidentFlash : null;

            // Rain beats sky; the sky text is the first thing dropped when space runs out.
            string cond = c.WetnessText;
            string sky = "";
            if (c.Precipitation > 0.001f)
                cond += "  " + (c.Precipitation * 100f).ToString("0", CultureInfo.InvariantCulture) + "% rain";
            else if (c.Skies >= 0 && !c.IsWet)
                sky = "  " + c.SkiesText;
            _condWet = c.IsWet;

            _condBase = cond;
            _condSky = sky;
            _cond.Foreground = new SolidColorBrush(c.IsWet
                ? Color.FromRgb(90, 190, 250)
                : Value);

            _grip.Text = c.GripText;
            _grip.Foreground = new SolidColorBrush(
                c.HasGrip ? GripColor(c.GripPercent) : Label);

            // Same ramp as grip: both read as "share of the available grip left", so a
            // different colour scale for each would make them harder to compare, not
            // easier.
            _tyre.Text = c.TyreLifeText;
            _tyre.Foreground = new SolidColorBrush(
                c.HasTyreLife ? GripColor(c.TyreLifePercent) : Label);

            Fit(_track.Text + _air.Text + _wind.Text + _humidity.Text + _laps.Text +
                _fuel.Text + _incidents.Text + cond + sky + _grip.Text + _tyre.Text);
        }

        private string _condBase = "-", _condSky = "";
        private bool _condWet;

        /// <summary>
        /// Drops cells in priority order until the bar fits: sky text, RH, INC, AIR, then
        /// the conditions text itself while the track is dry.
        /// Only re-measured when the text or the width changes, not every frame.
        /// </summary>
        private void Fit(string texts)
        {
            double avail = _root.ActualWidth - _root.Padding.Left - _root.Padding.Right;
            string key = texts + "|" + avail.ToString("0", CultureInfo.InvariantCulture) + "|" + _track.FontSize;
            if (key == _fitKey) return;
            _fitKey = key;

            _fuelCell.Visibility = _showFuel ? Visibility.Visible : Visibility.Collapsed;
            for (int level = 0; level <= 5; level++)
            {
                _cond.Visibility = (level >= 5 && !_condWet) ? Visibility.Collapsed : Visibility.Visible;
                _cond.Text = level >= 1 ? _condBase : _condBase + _condSky;
                _rhCell.Visibility = level >= 2 ? Visibility.Collapsed : Visibility.Visible;
                _incCell.Visibility = (level >= 3 || !_showIncidents) ? Visibility.Collapsed : Visibility.Visible;
                _airCell.Visibility = level >= 4 ? Visibility.Collapsed : Visibility.Visible;
                if (avail <= 0 || NeededWidth() <= avail) return;
            }
        }

        private double NeededWidth()
        {
            var inf = new Size(double.PositiveInfinity, double.PositiveInfinity);
            double w = 0;
            foreach (UIElement e in new UIElement[] { _panel, _gripCell, _tyreCell })
            {
                if (e.Visibility != Visibility.Visible) continue;
                e.Measure(inf);
                w += e.DesiredSize.Width;
            }
            return w;
        }
    }
}
