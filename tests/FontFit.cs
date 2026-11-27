using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using RelativePlus.Configuration;
using RelativePlus.Ui.Layout;
using RelativePlus.Tests;

// Measures the widest text each injected column can show, in the real font, against the
// column width the shipped config gives it. Also checks every weight the overlay asks
// for resolves to Allo itself rather than a fallback or a synthesised face.
internal static class FontFitTests
{
    private static FontFamily _family;

    [STAThread]
    private static int Main()
    {
        string fonts = Environment.GetEnvironmentVariable("RP_FONTS");
        string cfgPath = Environment.GetEnvironmentVariable("RP_CFG");
        _family = new FontFamily(new Uri(Path.GetFullPath(fonts) + Path.DirectorySeparatorChar), "./#Allo");

        Faces();

        var cfg = new OverlayConfig(cfgPath);
        cfg.Load();
        var m = LayoutCalculator.Compute(cfg, cfg.Width, cfg.Height);
        double fs = cfg.FontSize, small = Math.Max(8, cfg.FontSize - 2);

        Check.Section(string.Format(CultureInfo.InvariantCulture,
            "Columns at {0}px wide, font {1}", cfg.Width, cfg.FontSize));
        Fits("LAST lap time", "1:59.99", fs, FontWeights.SemiBold, FontStyles.Normal, m.LastW);
        Fits("LAST delta", "+59.99", fs, FontWeights.SemiBold, FontStyles.Italic, m.LastW);
        Fits("LAST beyond a minute", "-60+", fs, FontWeights.SemiBold, FontStyles.Italic, m.LastW);
        Fits("PIT live", "PIT", small, FontWeights.Bold, FontStyles.Normal, m.PitW);
        Fits("PIT out lap", "OUT", small, FontWeights.Bold, FontStyles.Normal, m.PitW);
        Fits("PIT tyre age", "L99", small, FontWeights.Normal, FontStyles.Normal, m.PitW);
        Fits("STOP running", "59.9", small, FontWeights.Bold, FontStyles.Normal, m.ExtraW);
        Fits("STOP over a minute", "2:59", small, FontWeights.Bold, FontStyles.Normal, m.ExtraW);
        Fits("STORY places", "▲ 19", small, FontWeights.SemiBold, FontStyles.Normal, m.IrW);
        Fits("STORY iRating", "▼ 99", small, FontWeights.SemiBold, FontStyles.Normal, m.IrW);

        // Informational: the conditions bar collapses cells itself when it overflows.
        double label = Math.Max(8, fs - 3), bar = 0;
        foreach (var cell in new[] { new[] { "TRACK", "34.5°C" }, new[] { "AIR", "22.1°C" },
                                     new[] { "WIND", "12.3 km/h" }, new[] { "RH", "55%" },
                                     new[] { "TO GO", "~12" }, new[] { "", "Damp  40% rain" } })
        {
            if (cell[0].Length > 0) bar += Width(cell[0], label, FontWeights.SemiBold, FontStyles.Normal) + 4;
            bar += Width(cell[1], fs, FontWeights.SemiBold, FontStyles.Normal) + 14;
        }
        bar += 16 + 4;
        foreach (var lb in new[] { "TYRE", "GRIP" })
            bar += Width(lb, label, FontWeights.SemiBold, FontStyles.Normal) + 4
                 + Width("100%", fs, FontWeights.Bold, FontStyles.Normal) + 14;
        Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
            "\n  info  worst-case conditions bar {0:0}px of {1:0}px", bar, cfg.Width - 20));

        Console.WriteLine();
        Console.WriteLine(Check.Failed == 0 ? "PASS" : Check.Failed + " FAILED");
        return Check.Failed == 0 ? 0 : 1;
    }

    private static void Faces()
    {
        Check.Section("Allo faces resolve");
        var wanted = new[] {
            Tuple.Create(FontWeights.Normal, FontStyles.Normal), Tuple.Create(FontWeights.SemiBold, FontStyles.Normal),
            Tuple.Create(FontWeights.Bold, FontStyles.Normal), Tuple.Create(FontWeights.SemiBold, FontStyles.Italic) };
        foreach (var w in wanted)
        {
            GlyphTypeface g;
            bool ok = new Typeface(_family, w.Item2, w.Item1, FontStretches.Normal).TryGetGlyphTypeface(out g);
            string name = ok ? g.Win32FamilyNames.Values.FirstOrDefault() + " / " + g.Weight + " / " + g.Style : "missing";
            bool real = ok && g.Weight == w.Item1 && (w.Item2 == FontStyles.Normal) == (g.Style == FontStyles.Normal)
                        && g.FamilyNames.Values.Any(n => n.StartsWith("Allo"));
            Check.True(w.Item1 + " " + w.Item2, real, name);
        }
    }

    private static double Width(string text, double size, FontWeight weight, FontStyle style)
    {
        var tb = new TextBlock { Text = text, FontFamily = _family, FontSize = size, FontWeight = weight, FontStyle = style };
        Typography.SetNumeralAlignment(tb, FontNumeralAlignment.Tabular);
        tb.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return tb.DesiredSize.Width;
    }

    private static void Fits(string what, string text, double size, FontWeight weight, FontStyle style, double column)
    {
        double w = Width(text, size, weight, style);
        Check.True(what, w <= column, string.Format(CultureInfo.InvariantCulture, "{0:0.0}px in {1:0.0}px", w, column));
    }
}
