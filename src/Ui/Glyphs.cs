using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using RelativePlus.Ui.Events;

namespace RelativePlus.Ui
{
    /// <summary>
    /// Line icons on a 24 unit grid, one stroke weight, for the title bar and event strip.
    /// The wind arrow stays the filled block arrow, since it rotates and must read at 16 px.
    /// </summary>
    internal static class Glyphs
    {
        public const string WindArrow = "M 8,1.5 L 13.5,7.5 L 9.75,7.5 L 9.75,14.5 L 6.25,14.5 L 6.25,7.5 L 2.5,7.5 Z";

        private static string Data(Glyph g)
        {
            switch (g)
            {
                case Glyph.Fuel: return "M5 21V5a2 2 0 0 1 2-2h6a2 2 0 0 1 2 2v16M3 21h14M8 7h4M15 9l3 3v6a1.5 1.5 0 0 0 3 0V9l-3-3";
                case Glyph.Incident: return "M12 3.5L21.5 20H2.5ZM12 9.5v4.5M12 17v.4";
                case Glyph.Thermo: return "M10 14V5a2 2 0 0 1 4 0v9a4 4 0 1 1-4 0Z";
                case Glyph.Drop: return "M12 3c4 5 6 8 6 11a6 6 0 0 1-12 0c0-3 2-6 6-11Z";
                case Glyph.Tyre: return "M12 3a9 9 0 1 0 0 18a9 9 0 1 0 0-18ZM12 8.5a3.5 3.5 0 1 0 0 7a3.5 3.5 0 1 0 0-7Z";
                case Glyph.Trend: return "M3 7l7 7 4-4 7 7M21 11v6h-6";
                case Glyph.Flag: return "M5 21V4M5 4h12l-2 4 2 4H5";
                case Glyph.Wind: return "M3 9h11a3 3 0 1 0-3-3M3 15h15a3 3 0 1 1-3 3";
                case Glyph.Pit: return "M6 20V4h7a4 4 0 0 1 0 8H6";
                case Glyph.Road: return "M8 3L4 21M16 3l4 18M12 4v2.5M12 10.5v3M12 17.5v3";
                default: return "";
            }
        }

        private static readonly Geometry[] Cache = new Geometry[10];

        public static Geometry Geometry(Glyph g)
        {
            int i = (int)g;
            if (Cache[i] == null) { var geo = System.Windows.Media.Geometry.Parse(Data(g)); geo.Freeze(); Cache[i] = geo; }
            return Cache[i];
        }

        /// <summary>A stroked icon sized to <paramref name="size"/> px square.</summary>
        public static Path Make(Glyph g, double size, Brush stroke)
        {
            return new Path
            {
                Data = Geometry(g),
                Stroke = stroke,
                StrokeThickness = 2.3,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Width = size,
                Height = size,
                Stretch = Stretch.Uniform,
                VerticalAlignment = VerticalAlignment.Center,
                SnapsToDevicePixels = false
            };
        }
    }

    /// <summary>The overlay's shared colours for the title bar and event strip.</summary>
    internal static class StripPalette
    {
        public static readonly Color Label = Color.FromArgb(170, 175, 175, 190);
        // Secondary text on the strip: dimmed by colour, not alpha, so it holds contrast over bright scenery.
        public static readonly Color Muted = Color.FromRgb(158, 160, 174);
        public static readonly Color Value = Color.FromRgb(238, 238, 245);
        public static readonly Color Accent = Color.FromRgb(250, 205, 60);
        public static readonly Color Good = Color.FromRgb(90, 210, 110);
        public static readonly Color Bad = Color.FromRgb(235, 80, 70);
        public static readonly Color Cold = Color.FromRgb(90, 190, 250);
        public static readonly Color Critical = Color.FromRgb(229, 72, 77);
        public static readonly Color Warn = Color.FromRgb(255, 138, 61);
        public static readonly Color WarnText = Color.FromRgb(255, 210, 181);
        public static readonly Color CriticalInk = Color.FromRgb(22, 9, 10);
        // Desaturated side tags for the rejoin gaps, so they never compete with a verdict.
        public static readonly Color Behind = Color.FromRgb(132, 178, 140), Ahead = Color.FromRgb(196, 128, 124);

        private static readonly System.Collections.Generic.Dictionary<Color, SolidColorBrush> Brushes =
            new System.Collections.Generic.Dictionary<Color, SolidColorBrush>();

        /// <summary>One frozen brush per colour. A new brush each tick reads to WPF as a change and repaints the window.</summary>
        public static SolidColorBrush Brush(Color c)
        {
            lock (Brushes)
            {
                SolidColorBrush b;
                if (Brushes.TryGetValue(c, out b)) return b;
                if (Brushes.Count > 512) Brushes.Clear();
                b = new SolidColorBrush(c);
                b.Freeze();
                Brushes[c] = b;
                return b;
            }
        }

        public static Color ToneColor(Tone t)
        {
            switch (t)
            {
                case Tone.Wet: return Cold;
                case Tone.Hot: return Bad;
                case Tone.Cold: return Cold;
                case Tone.Warn: return Warn;
                default: return Value;
            }
        }

        /// <summary>Green through amber to red; flat green above 90 so an ordinary dry day is not amber.</summary>
        public static Color Ramp(double percent)
        {
            if (percent >= 90.0) return Good;
            if (percent >= 70.0) return Blend(Accent, Good, (percent - 70.0) / 20.0);
            if (percent >= 40.0) return Blend(Bad, Accent, (percent - 40.0) / 30.0);
            return Bad;
        }

        private static Color Blend(Color a, Color b, double t)
        {
            t = t < 0 ? 0 : (t > 1 ? 1 : t);
            return Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
        }
    }
}
