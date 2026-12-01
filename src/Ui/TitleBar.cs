using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using RelativePlus.Telemetry;
using RelativePlus.Ui.Events;

namespace RelativePlus.Ui
{
    /// <summary>
    /// Fills the black box's empty title row: conditions on the left, read as background,
    /// and TO GO, FUEL, track grip and tyre life on the right, read at a glance.
    /// </summary>
    internal sealed class TitleBar
    {
        private readonly Canvas _root = new Canvas { IsHitTestVisible = false };
        private readonly Grid _host = new Grid();
        private readonly StackPanel _left = new StackPanel { Orientation = Orientation.Horizontal };
        private readonly StackPanel _right = new StackPanel { Orientation = Orientation.Horizontal };

        private readonly TextBlock _track = new TextBlock(), _air = new TextBlock();
        private readonly TextBlock _wind = new TextBlock(), _windUnit = new TextBlock();
        private readonly TextBlock _rh = new TextBlock(), _rhUnit = new TextBlock();
        private readonly TextBlock _goLabel = new TextBlock(), _go = new TextBlock();
        private readonly TextBlock _fuelLabel = new TextBlock(), _fuel = new TextBlock(), _fuelMargin = new TextBlock();
        private readonly TextBlock _grip = new TextBlock(), _tyre = new TextBlock();
        private readonly Path _arrow = new Path();
        private readonly RotateTransform _arrowRotate = new RotateTransform();
        private readonly Grid _arrowHost = new Grid { Width = 16, Height = 16, VerticalAlignment = VerticalAlignment.Center };
        private readonly Path _roadIcon, _tyreIcon;
        private readonly StackPanel _airCell, _windCell, _rhCell, _fuelCell, _gripCell, _tyreCell;

        private static readonly Brush LabelBrush = StripPalette.Brush(StripPalette.Label);
        private static readonly Brush ValueBrush = StripPalette.Brush(StripPalette.Value);
        private static readonly Brush IconBrush = StripPalette.Brush(Color.FromArgb(215, 205, 205, 218));

        private double _avail;
        private string _fitKey;

        public UIElement Root { get { return _root; } }

        public TitleBar()
        {
            // WPF lays the groups out itself; placing them by hand left changed text unpainted.
            _left.HorizontalAlignment = HorizontalAlignment.Left;
            _right.HorizontalAlignment = HorizontalAlignment.Right;
            _left.VerticalAlignment = _right.VerticalAlignment = VerticalAlignment.Center;
            _host.Children.Add(_left);
            _host.Children.Add(_right);
            _root.Children.Add(_host);

            _left.Children.Add(Cell(Value(_track, FontWeights.Bold)));
            _airCell = Cell(Small(_air, FontWeights.SemiBold, 4));
            _left.Children.Add(_airCell);

            _arrow.Data = System.Windows.Media.Geometry.Parse(Glyphs.WindArrow);
            _arrow.Fill = StripPalette.Brush(StripPalette.Accent);
            _arrow.Stretch = Stretch.None;
            _arrow.Width = 16; _arrow.Height = 16;
            _arrow.HorizontalAlignment = HorizontalAlignment.Center;
            _arrow.RenderTransform = _arrowRotate;
            _arrow.RenderTransformOrigin = new Point(0.5, 0.5);
            _arrowHost.Margin = new Thickness(0, 0, 4, 0);
            _arrowHost.Children.Add(_arrow);
            _windCell = Cell(_arrowHost, Value(_wind, FontWeights.SemiBold), Small(_windUnit, FontWeights.SemiBold, 3));
            _left.Children.Add(_windCell);
            _rhCell = Cell(Small(_rh, FontWeights.SemiBold, 0), Small(_rhUnit, FontWeights.SemiBold, 4));
            _rhUnit.Text = "RH";
            _left.Children.Add(_rhCell);

            _goLabel.Text = "TO GO";
            _right.Children.Add(Cell(Label(_goLabel), Value(_go, FontWeights.Bold)));
            _fuelLabel.Text = "FUEL";
            _fuelCell = Cell(Label(_fuelLabel), Value(_fuel, FontWeights.Bold), Small(_fuelMargin, FontWeights.Bold, 5));
            _right.Children.Add(_fuelCell);
            _roadIcon = Glyphs.Make(Glyph.Road, 18, IconBrush);
            _roadIcon.Margin = new Thickness(0, 0, 5, 0);
            _gripCell = Cell(_roadIcon, Value(_grip, FontWeights.Bold));
            _right.Children.Add(_gripCell);
            _tyreIcon = Glyphs.Make(Glyph.Tyre, 18, IconBrush);
            _tyreIcon.Margin = new Thickness(0, 0, 5, 0);
            _tyreCell = Cell(_tyreIcon, Value(_tyre, FontWeights.Bold));
            _right.Children.Add(_tyreCell);
        }

        private static StackPanel Cell(params UIElement[] kids)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center };
            foreach (var k in kids) sp.Children.Add(k);
            return sp;
        }

        private static TextBlock Value(TextBlock t, FontWeight w)
        {
            t.FontFamily = UiFont.Family; t.FontWeight = w; t.Foreground = ValueBrush;
            t.VerticalAlignment = VerticalAlignment.Center; t.Tag = "value";
            return t;
        }

        private static TextBlock Label(TextBlock t)
        {
            t.FontFamily = UiFont.Family; t.FontWeight = FontWeights.SemiBold; t.Foreground = LabelBrush;
            t.VerticalAlignment = VerticalAlignment.Center; t.Margin = new Thickness(0, 0, 6, 0); t.Tag = "label";
            return t;
        }

        private static TextBlock Small(TextBlock t, FontWeight w, double left)
        {
            t.FontFamily = UiFont.Family; t.FontWeight = w; t.Foreground = LabelBrush;
            t.VerticalAlignment = VerticalAlignment.Center; t.Margin = new Thickness(left, 0, 0, 0); t.Tag = "small";
            return t;
        }

        public void SetVisible(bool fuel, bool grip, bool tyre)
        {
            _fuelCell.Visibility = fuel ? Visibility.Visible : Visibility.Collapsed;
            _gripCell.Visibility = grip ? Visibility.Visible : Visibility.Collapsed;
            _tyreCell.Visibility = tyre ? Visibility.Visible : Visibility.Collapsed;
            _fitKey = null;
        }

        /// <summary>
        /// Places both groups on the title row's centre line, between the end of the title
        /// text and the collapse icon. Sizes follow the overlay font.
        /// </summary>
        public void Layout(double leftX, double rightX, double centerY, double fontSize)
        {
            double value = fontSize + 2, small = Math.Max(8, fontSize - 2), label = Math.Max(8, fontSize - 3);
            foreach (var sp in new[] { _left, _right })
                foreach (UIElement cell in sp.Children)
                    foreach (var k in ((StackPanel)cell).Children)
                    {
                        var t = k as TextBlock;
                        if (t == null) continue;
                        string tag = t.Tag as string;
                        t.FontSize = tag == "value" ? value : tag == "label" ? label : small;
                    }
            double icon = Math.Round(value * 1.05);
            _roadIcon.Width = _roadIcon.Height = icon;
            _tyreIcon.Width = _tyreIcon.Height = icon;

            _avail = Math.Max(0, rightX - leftX);
            // Wider by the last cell's trailing margin, so the last number sits on the right edge.
            _host.Width = _avail + 14;
            _host.Height = Math.Max(1, centerY * 2);
            Canvas.SetLeft(_host, leftX);
            Canvas.SetTop(_host, 0);
            _fitKey = null;
            Fit();
        }

        public void Update(Conditions c)
        {
            if (c == null || !c.Valid)
            {
                _track.Text = "-"; _air.Text = ""; _wind.Text = "-"; _windUnit.Text = ""; _rh.Text = "";
                _go.Text = _fuel.Text = _grip.Text = _tyre.Text = "-"; _fuelMargin.Text = "";
                _track.Foreground = _fuel.Foreground = _grip.Foreground = _tyre.Foreground = LabelBrush;
                Fit();
                return;
            }

            _track.Text = Deg(c, c.TrackTemp);
            // Turns colour exactly where the grip model leaves its ideal band, so the two never disagree.
            _track.Foreground = !c.HasGrip ? ValueBrush
                : c.TrackTemp < GripModel.TrackIdealLowC ? StripPalette.Brush(StripPalette.Cold)
                : c.TrackTemp > GripModel.TrackIdealHighC ? StripPalette.Brush(StripPalette.Bad)
                : ValueBrush;
            _air.Text = "/ " + Deg(c, c.AirTemp);

            _wind.Text = c.WindSpeedDisplay.ToString("0", CultureInfo.InvariantCulture);
            _windUnit.Text = c.WindUnit;
            // Points the way the wind pushes the car; 0 rad comes at the nose, so it points down.
            // Snapped to 3 degree steps, so steering doesn't repaint the window every tick.
            _arrowRotate.Angle = Math.Round((c.WindRelativeToCar * 180.0 / Math.PI + 180.0) / 3.0) * 3.0;
            _arrow.Opacity = c.WindSpeedMs < GripModel.WindCalmMs ? 0.25 : 1.0;
            _rh.Text = (c.Humidity * 100f).ToString("0", CultureInfo.InvariantCulture) + "%";

            _go.Text = c.LapsRemainingText;
            _go.Foreground = c.IsRace && c.LapsRemaining >= 0
                ? (c.LapsAreEstimated ? StripPalette.Brush(Color.FromArgb(210, 238, 238, 245)) : ValueBrush)
                : LabelBrush;

            _fuel.Text = c.FuelText;
            Brush fb = !c.HasFuel ? LabelBrush : c.FuelShort ? StripPalette.Brush(StripPalette.Bad) : ValueBrush;
            _fuel.Foreground = fb;
            if (c.HasFuel && !double.IsNaN(c.FuelMarginLaps))
            {
                double m = c.FuelMarginLaps;
                _fuelMargin.Text = (m >= 0 ? "+" : "-") + Math.Abs(m).ToString("0.0", CultureInfo.InvariantCulture);
                _fuelMargin.Foreground = c.FuelShort ? fb : LabelBrush;
            }
            else _fuelMargin.Text = "";

            _grip.Text = c.HasGrip ? c.GripPercent.ToString("0", CultureInfo.InvariantCulture) : "-";
            _grip.Foreground = c.HasGrip ? StripPalette.Brush(StripPalette.Ramp(c.GripPercent)) : LabelBrush;
            _tyre.Text = c.HasTyreLife ? c.TyreLifePercent.ToString("0", CultureInfo.InvariantCulture) : "-";
            _tyre.Foreground = c.HasTyreLife ? StripPalette.Brush(StripPalette.Ramp(c.TyreLifePercent)) : LabelBrush;

            Fit();
        }

        /// <summary>
        /// Drops the quieter conditions first when the row is too narrow: RH, then air, then
        /// the wind speed (the arrow stays), then the whole left group. The numbers never drop.
        /// </summary>
        private void Fit()
        {
            string key = _track.Text + _air.Text + _wind.Text + _rh.Text + _go.Text + _fuel.Text + _fuelMargin.Text +
                         _grip.Text + _tyre.Text + "|" + _avail.ToString("0", CultureInfo.InvariantCulture) + "|" + _go.FontSize;
            if (key == _fitKey) return;
            _fitKey = key;

            _left.Visibility = Visibility.Visible;
            for (int level = 0; level <= 4; level++)
            {
                _rhCell.Visibility = level >= 1 ? Visibility.Collapsed : Visibility.Visible;
                _airCell.Visibility = level >= 2 ? Visibility.Collapsed : Visibility.Visible;
                _wind.Visibility = _windUnit.Visibility = level >= 3 ? Visibility.Collapsed : Visibility.Visible;
                _left.Visibility = level >= 4 ? Visibility.Collapsed : Visibility.Visible;
                if (_avail <= 0 || Needed() <= _avail) break;
            }
            Invalidate(_host);
        }

        /// <summary>Measuring by hand clears WPF's dirty flags, so the real layout pass is forced to redo the tree.</summary>
        private static void Invalidate(UIElement e)
        {
            e.InvalidateMeasure(); e.InvalidateArrange(); e.InvalidateVisual();
            var p = e as Panel;
            if (p != null) foreach (UIElement k in p.Children) Invalidate(k);
        }

        private double Needed()
        {
            var inf = new Size(double.PositiveInfinity, double.PositiveInfinity);
            // A 12px gap between groups; each group's trailing cell margin is not real width.
            double w = 12;
            foreach (var e in new UIElement[] { _left, _right })
            {
                if (e.Visibility != Visibility.Visible) continue;
                e.Measure(inf);
                w += Math.Max(0, e.DesiredSize.Width - 14);
            }
            return w;
        }

        private static string Deg(Conditions c, float celsius)
        {
            float v = c.Metric ? celsius : celsius * 9f / 5f + 32f;
            return v.ToString("0", CultureInfo.InvariantCulture) + "°";
        }
    }
}
