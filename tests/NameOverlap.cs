using System;
using System.Collections.Generic;
using System.Drawing;
using RelativePlus.Configuration;
using RelativePlus.Screen;
using RelativePlus.Ui.Layout;

namespace RelativePlus.Tests
{
    /// <summary>
    /// The LAST column sits inside the tail of the sim's name column, so long names run on
    /// under the lap time. These pin which rows get a backing, on synthetic strips and on a
    /// real screenshot with two long team names (tests/fixtures, local only).
    /// </summary>
    internal static class NameOverlapTests
    {
        private static Frame Strip(int h, int bg, Action<Frame> ink)
        {
            var f = new Frame(NameCollision.StripWidth, h, 0, 0);
            for (int i = 0; i < f.Rgb.Length; i++) f.Rgb[i] = bg;
            if (ink != null) ink(f);
            return f;
        }

        private static void Synthetic()
        {
            Check.Section("synthetic strips");
            int bg;
            var empty = Strip(25, 0x141418, null);
            Check.Equal("empty row has no overlap", NameCollision.Check(empty, 12, 25, out bg), false);
            Check.Equal("background read back", bg, 0x141418);

            // A vertical stroke, as in the stem of a letter.
            var stem = Strip(25, 0x141418, f => { for (int y = 7; y < 18; y++) f.Rgb[y * f.Width + 3] = 0xE6E6E6; });
            Check.Equal("letter stem is an overlap", NameCollision.Check(stem, 12, 25, out bg), true);
            Check.Equal("ink kept out of background", bg, 0x141418);

            // Ink in the neighbouring row must not count for this one.
            var other = Strip(50, 0x141418, f => { for (int y = 32; y < 44; y++) f.Rgb[y * f.Width + 3] = 0xE6E6E6; });
            Check.Equal("ink one row down ignored", NameCollision.Check(other, 12, 25, out bg), false);

            // The amber self-row highlight is a bright background, not ink.
            var amber = Strip(25, 0x9A7A1E, null);
            Check.Equal("self-row highlight alone is no overlap", NameCollision.Check(amber, 12, 25, out bg), false);
        }

        /// <summary>
        /// Rows top to bottom in the fixture. Null means either answer is fine: that name
        /// ends within a pixel or two of the cell.
        /// </summary>
        private static readonly KeyValuePair<string, bool?>[] Expected =
        {
            new KeyValuePair<string, bool?>("Sebastian (short)", false),
            new KeyValuePair<string, bool?>("Pista e-Motor Sports Team", true),
            new KeyValuePair<string, bool?>("CopperHead Racing Au...", true),
            new KeyValuePair<string, bool?>("CCC Racing", false),
            new KeyValuePair<string, bool?>("self row", false),
            new KeyValuePair<string, bool?>("KORE Racing by JG", false),
            new KeyValuePair<string, bool?>("Franklin", false),
            new KeyValuePair<string, bool?>("Dariusz (borderline)", null),
            new KeyValuePair<string, bool?>("Bruno", false),
        };

        private static void RealScreenshot()
        {
            Check.Section("real screenshot: relative_laptime_overlap");
            string dir = Environment.GetEnvironmentVariable("RP_FIXTURES");
            string cfgPath = Environment.GetEnvironmentVariable("RP_CFG");
            string png = string.IsNullOrEmpty(dir) ? null : System.IO.Path.Combine(dir, "relative_laptime_overlap.png");
            if (png == null || !System.IO.File.Exists(png) || string.IsNullOrEmpty(cfgPath))
            {
                Console.WriteLine("  (skipped: fixture or RP_CFG missing)");
                return;
            }

            Frame f;
            using (var bmp = new Bitmap(png)) f = Frame.FromBitmap(bmp, 0, 0);
            var res = BoxAligner.Align(new List<Frame> { f }, 329, 258);
            Check.True("box aligned", res.Ok, res.Message);
            if (!res.Ok) return;
            Check.Equal("nine rows", res.Grid.Rows, 9);

            var cfg = new OverlayConfig(cfgPath);
            cfg.Load();
            OverlayMetrics m = LayoutCalculator.Compute(cfg, res.Width, res.Height);
            int sx = res.Left + (int)Math.Round(m.LastX) - NameCollision.StripGap - NameCollision.StripWidth;
            Frame strip = f.Sub(sx, res.Top, NameCollision.StripWidth, res.Height);

            int selfIndex = Expected.Length / 2;
            for (int i = 0; i < Expected.Length; i++)
            {
                double y = res.Grid.SelfRowY + (i - selfIndex) * res.Grid.Pitch;
                int bg;
                bool hit = NameCollision.Check(strip, y, res.Grid.Pitch, out bg);
                bool? want = Expected[i].Value;
                Check.True(Expected[i].Key, want == null || hit == want.Value,
                           string.Format("overlap {0}, bg #{1:X6}{2}", hit, bg, want == null ? " (either)" : ""));
            }
        }

        private static int Main()
        {
            Synthetic();
            RealScreenshot();
            return Check.Report("NameOverlap");
        }
    }
}
