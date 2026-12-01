using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using RelativePlus.Ui.Events;

namespace RelativePlus.Ui
{
    /// <summary>
    /// The strip under the box. It only shows when there is something new: event cards on the
    /// left, settled states in a dim tray on the right, and in the pit lane a larger rejoin panel.
    /// </summary>
    internal sealed class EventStrip
    {
        private readonly Border _root = new Border();
        private readonly Grid _normal = new Grid();
        private readonly StackPanel _cards = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        private readonly StackPanel _tray = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
        private readonly Grid _pit = new Grid();
        private readonly TranslateTransform _slide = new TranslateTransform();

        private static readonly Brush LabelBrush = StripPalette.Brush(StripPalette.Label);
        private static readonly Brush ValueBrush = StripPalette.Brush(StripPalette.Value);

        private readonly HashSet<int> _seenInstances = new HashSet<int>();
        private string _cardsKey = "", _trayKey = "", _pitKey = "";
        private double _font = 13, _normalTop, _normalH, _pitTop, _pitH, _width;

        /// <summary>The pit panel is sized from the font, like its content, so the on-track strip can grow on its own.</summary>
        public static double PitHeightFor(double stripHeight, double fontSize)
        {
            return Math.Max(stripHeight + 8, Math.Round(fontSize * 2.85));
        }

        // Card type scales with the strip so a taller strip reads further away; never below the font setting.
        private double CardValue { get { return Math.Max(_font + 3, Math.Round(_normalH * 0.78)); } }
        private double CardSmall { get { return Math.Max(10, Math.Round(CardValue * 0.66)); } }
        private bool _pitMode, _shown;

        public UIElement Root { get { return _root; } }

        public EventStrip()
        {
            _root.Background = StripPalette.Brush(Color.FromArgb(225, 10, 10, 13));
            _root.BorderThickness = new Thickness(0, 1, 0, 0);
            _root.BorderBrush = StripPalette.Brush(Color.FromArgb(60, 250, 205, 60));
            _root.Padding = new Thickness(8, 0, 10, 0);
            _root.IsHitTestVisible = false;
            _root.RenderTransform = _slide;
            _root.Visibility = Visibility.Collapsed;

            _normal.Children.Add(_cards);
            _normal.Children.Add(_tray);
            _root.Child = _normal;
        }

        /// <summary>The normal slot sits under the box; the pit panel also covers the box footer.</summary>
        public void Layout(double width, double normalTop, double normalHeight, double pitTop, double pitHeight, double fontSize)
        {
            if (Math.Abs(fontSize - _font) > 0.01 || Math.Abs(normalHeight - _normalH) > 0.01) _cardsKey = _trayKey = _pitKey = "";
            _width = width; _normalTop = normalTop; _normalH = normalHeight; _pitTop = pitTop; _pitH = pitHeight; _font = fontSize;
            Place();
        }

        private void Place()
        {
            _root.Width = Math.Max(0, _width);
            _root.Height = Math.Max(1, _pitMode ? _pitH : _normalH);
            Canvas.SetLeft(_root, 0);
            Canvas.SetTop(_root, _pitMode ? _pitTop : _normalTop);
        }

        public void Hide()
        {
            _root.Visibility = Visibility.Collapsed;
            _shown = false;
        }

        public void Update(StripFrame f)
        {
            if (f == null || !f.Visible) { Hide(); return; }

            bool pit = f.Pit != null;
            if (pit != _pitMode) { _pitMode = pit; _root.Child = pit ? (UIElement)_pit : _normal; Place(); }
            if (pit) UpdatePit(f.Pit);
            else { UpdateCards(f.Cards); UpdateTray(f.Tray); }

            if (!_shown)
            {
                _root.Visibility = Visibility.Visible;
                _shown = true;
                // Slides up from under the box; the window edge clips it, so it reads as a reveal.
                _slide.BeginAnimation(TranslateTransform.YProperty,
                    new DoubleAnimation(_root.Height, 0, TimeSpan.FromMilliseconds(150)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } });
            }
        }

        // ---- Cards ----

        private void UpdateCards(List<EventCard> cards)
        {
            var sb = new StringBuilder();
            foreach (var c in cards) sb.Append(c.Instance).Append(':').Append(c.Value).Append(c.Unit).Append('|');
            string key = sb.ToString();
            if (key == _cardsKey) return;
            _cardsKey = key;

            _cards.Children.Clear();
            foreach (var c in cards)
            {
                var b = BuildCard(c);
                _cards.Children.Add(b);
                if (_seenInstances.Add(c.Instance)) Announce(b, c.Tier);
            }
        }

        private Border BuildCard(EventCard c)
        {
            bool crit = c.Tier == Tier.Critical, warn = c.Tier == Tier.Warning;
            Color ink = crit ? StripPalette.CriticalInk : StripPalette.Value;
            Color label = crit ? StripPalette.CriticalInk : warn ? StripPalette.WarnText : StripPalette.Label;
            Color icon = crit ? StripPalette.CriticalInk : warn ? StripPalette.Warn : StripPalette.ToneColor(c.Tone);

            double value = CardValue, small = CardSmall;
            var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var g = Glyphs.Make(c.Glyph, Math.Round(value * 1.05), StripPalette.Brush(icon));
            g.Margin = new Thickness(0, 0, Math.Round(small * 0.6), 0);
            sp.Children.Add(g);

            // One line of runs so label, value and unit share a baseline instead of each centring on its own box.
            var t = new TextBlock
            {
                FontFamily = UiFont.Family,
                VerticalAlignment = VerticalAlignment.Center,
                LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
                LineHeight = value
            };
            t.Inlines.Add(Run(c.Label + "  ", small, FontWeights.Bold, label));
            t.Inlines.Add(Run(c.Value, value, FontWeights.Bold, ink));
            if (!string.IsNullOrEmpty(c.Unit))
                t.Inlines.Add(Run(" " + c.Unit, small, FontWeights.SemiBold, crit ? ink : warn ? StripPalette.WarnText : StripPalette.Muted));
            sp.Children.Add(t);

            double pad = Math.Round(small * 0.75);
            var b = new Border
            {
                Child = sp,
                Height = Math.Max(1, _normalH - 3),
                Padding = new Thickness(crit || warn ? pad : 0, 0, crit || warn ? pad + 1 : 2, 0),
                Margin = new Thickness(0, 0, Math.Round(value * 0.8), 0),
                VerticalAlignment = VerticalAlignment.Center,
                CornerRadius = new CornerRadius(crit ? 2 : 4)
            };
            if (crit) b.Background = StripPalette.Brush(StripPalette.Critical);
            if (warn)
            {
                b.Background = StripPalette.Brush(Color.FromArgb(41, 255, 138, 61));
                b.BorderBrush = StripPalette.Brush(StripPalette.Warn);
                b.BorderThickness = new Thickness(1.25);
            }
            return b;
        }

        /// <summary>Motion only marks arrival: critical pulses three times, warning once, info fades in.</summary>
        private static void Announce(UIElement e, Tier tier)
        {
            DoubleAnimation a;
            if (tier == Tier.Info)
                a = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220));
            else
                a = new DoubleAnimation(1, 0.3, TimeSpan.FromMilliseconds(200))
                {
                    AutoReverse = true,
                    RepeatBehavior = new RepeatBehavior(tier == Tier.Critical ? 3 : 1)
                };
            e.BeginAnimation(UIElement.OpacityProperty, a);
        }

        private void UpdateTray(List<TrayItem> items)
        {
            var sb = new StringBuilder();
            foreach (var t in items) sb.Append((int)t.Glyph).Append(t.Text).Append('|');
            string key = sb.ToString();
            if (key == _trayKey) return;
            _trayKey = key;

            _tray.Children.Clear();
            foreach (var t in items)
            {
                double s = Math.Max(_font - 1, Math.Round(CardSmall * 1.1));
                var g = Glyphs.Make(t.Glyph, Math.Round(s * 1.15), StripPalette.Brush(StripPalette.ToneColor(t.Tone)));
                g.Margin = new Thickness(Math.Round(s * 1.1), 0, Math.Round(s * 0.4), 0);
                _tray.Children.Add(g);
                _tray.Children.Add(Text(t.Text, s, FontWeights.SemiBold, StripPalette.Muted, 0));
            }
        }

        // ---- Pit lane ----

        private void UpdatePit(PitPanel p)
        {
            string key = p.Position + "|" + p.Traffic + "|" + p.BehindTight + p.AheadTight + "|" + p.BehindNumber + PitText.Gap(p.BehindGap, true, p.Guess) + "|" + p.AheadNumber + PitText.Gap(p.AheadGap, false, p.Guess);
            if (key == _pitKey) return;
            _pitKey = key;

            _pit.Children.Clear();
            _pit.ColumnDefinitions.Clear();
            foreach (var w in new[] { GridLength.Auto, GridLength.Auto, GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto, GridLength.Auto })
                _pit.ColumnDefinitions.Add(new ColumnDefinition { Width = w });

            double big = Math.Round(_font * 2.0), mid = Math.Round(_font * 1.5), lab = Math.Max(8, _font - 2);
            var icon = Glyphs.Make(Glyph.Pit, Math.Round(_font * 1.6), ValueBrush);
            icon.Margin = new Thickness(4, 0, 10, 0);
            Add(icon, 0);
            if (p.Position > 0)
            {
                // The two lines overflow the panel and centre over its top line, so pull the big
                // number up into the label's line gap and hold the label off the border.
                var rejoin = Text("REJOIN", lab, FontWeights.Bold, StripPalette.Label, 0);
                rejoin.Margin = new Thickness(0, 3, 0, 0);
                var pos = Text("P" + p.Position, big, FontWeights.Bold, StripPalette.Value, 0);
                pos.Margin = new Thickness(0, -Math.Round(big * 0.22), 0, 0);
                Add(Stack(rejoin, pos), 1);
            }
            else
                Add(Text("REJOIN", mid, FontWeights.Bold, StripPalette.Label, 0), 1);

            // A solid block, the loudest thing in the panel, like the pit-board critical cards.
            Color vc = p.Traffic ? StripPalette.Warn : StripPalette.Good;
            var verdict = new Border
            {
                Child = Text(p.Traffic ? "INTO TRAFFIC" : "CLEAR", big, FontWeights.Bold, StripPalette.CriticalInk, 0),
                Padding = new Thickness(12, 1, 12, 1),
                Margin = new Thickness(16, 0, 0, 0),
                CornerRadius = new CornerRadius(4),
                Background = StripPalette.Brush(vc),
                VerticalAlignment = VerticalAlignment.Center
            };
            Add(verdict, 2);
            Add(Side("BEHIND", StripPalette.Behind, p.BehindNumber, PitText.Gap(p.BehindGap, true, p.Guess), p.BehindTight, mid), 4);
            Add(Side("AHEAD", StripPalette.Ahead, p.AheadNumber, PitText.Gap(p.AheadGap, false, p.Guess), p.AheadTight, mid), 5);
        }

        private UIElement Side(string title, Color label, string number, string gap, bool tight, double mid)
        {
            double num = Math.Round(_font * 1.2);
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            if (number.Length > 0) row.Children.Add(Text("#" + number, num, FontWeights.Bold, StripPalette.Value, 0, 0, 8));
            row.Children.Add(Text(gap, mid, FontWeights.Bold, tight ? StripPalette.Warn : StripPalette.Value, 0));
            // A touch smaller than the car number, centred over it and held off the strip's top line.
            var tag = Text(title, Math.Max(8, _font - 1), FontWeights.Bold, label, 0);
            tag.HorizontalAlignment = HorizontalAlignment.Center;
            tag.Margin = new Thickness(0, 2, 0, 0);
            var s = Stack(tag, row);
            s.Margin = new Thickness(24, 0, 4, 0);
            return s;
        }


        private void Add(UIElement e, int col)
        {
            Grid.SetColumn(e, col);
            _pit.Children.Add(e);
        }

        private static StackPanel Stack(params UIElement[] kids)
        {
            var s = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            foreach (var k in kids) s.Children.Add(k);
            return s;
        }

        private static System.Windows.Documents.Run Run(string text, double size, FontWeight w, Color c)
        {
            return new System.Windows.Documents.Run(text) { FontSize = size, FontWeight = w, Foreground = StripPalette.Brush(c) };
        }

        private static TextBlock Text(string text, double size, FontWeight w, Color c, double right, double left = 0, double rightExtra = 0)
        {
            return new TextBlock
            {
                Text = text,
                FontSize = size,
                FontWeight = w,
                FontFamily = UiFont.Family,
                Foreground = StripPalette.Brush(c),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(left, 0, right + rightExtra, 0)
            };
        }
    }
}
