using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using RelativePlus.Screen;
using RelativePlus.Tests;

// Renders a whole screen with a Relative-like box on known pixels, clicks once inside it,
// and checks the aligner lands on the exact rectangle and row grid. Scenery moves between
// frames as it would on track.
internal static class BoxAlignmentSuite
{
    sealed class Scene
    {
        public string Name;
        public Rectangle Box;
        public int Pitch = 24, Rows = 11, SelfRow = 5;
        public double Alpha = 0.82;
        public string Background = "track";
        public string Title = "RELATIVE";
        public bool Badge = true;
        public float FontPx = 12;
    }

    const int ScreenW = 1920, ScreenH = 1080;

    static void Paint(Bitmap bmp, Scene s, int frame)
    {
        var rnd = new Random(77 + frame);
        int shift = frame * 37;
        for (int y = 0; y < ScreenH; y++)
            for (int x = 0; x < ScreenW; x++)
            {
                double v;
                int r, g, b;
                switch (s.Background)
                {
                    case "sky": v = 200 + 30 * Math.Sin((x + shift) / 90.0); r = (int)(v * 0.8); g = (int)(v * 0.9); b = (int)v; break;
                    case "cockpit":
                        v = y > s.Box.Top + s.Box.Height / 2 ? 10 + rnd.Next(0, 8) : 110 + 40 * Math.Sin((x * 0.5 + y + shift) / 15.0);
                        r = g = b = (int)v; break;
                    case "kerb":
                        bool red = ((x + y + shift) / 22) % 2 == 0;
                        r = red ? 200 : 230; g = red ? 40 : 230; b = red ? 40 : 230; break;
                    default:
                        v = 95 + 45 * Math.Sin((x * 0.6 + y * 1.4 + shift) / 12.0) + rnd.Next(-20, 21);
                        r = g = b = (int)v; break;
                }
                bmp.SetPixel(x, y, Color.FromArgb(Clamp(r), Clamp(g), Clamp(b)));
            }

        var box = s.Box;
        for (int y = box.Top; y < box.Bottom; y++)
            for (int x = box.Left; x < box.Right; x++)
            {
                Color c = bmp.GetPixel(x, y);
                bmp.SetPixel(x, y, Color.FromArgb(
                    Clamp((int)(c.R * (1 - s.Alpha) + 8 * s.Alpha)),
                    Clamp((int)(c.G * (1 - s.Alpha) + 8 * s.Alpha)),
                    Clamp((int)(c.B * (1 - s.Alpha) + 12 * s.Alpha))));
            }

        using (var gr = Graphics.FromImage(bmp))
        using (var font = new Font(FontFamily.GenericSansSerif, s.FontPx, FontStyle.Bold, GraphicsUnit.Pixel))
        {
            gr.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            var amber = new SolidBrush(Color.FromArgb(250, 200, 50));
            var white = new SolidBrush(Color.FromArgb(235, 235, 240));
            var grey = new SolidBrush(Color.FromArgb(160, 160, 165));

            int bandTop = TrueBandTop(s);
            gr.DrawString(s.Title, font, amber, box.Left + 10, box.Top + (bandTop - s.FontPx) / 2f - 1);

            for (int i = 0; i < s.Rows; i++)
            {
                float cy = box.Top + bandTop + i * s.Pitch + s.Pitch / 2f;
                float ty = cy - s.FontPx * 0.62f;
                if (s.Badge && i == s.SelfRow)
                    gr.FillRectangle(amber, box.Left + 6, cy - s.Pitch / 2f + 1, 26, s.Pitch - 2);
                gr.DrawString((i + 1).ToString(), font, i == s.SelfRow && s.Badge ? Brushes.Black : white, box.Left + 10, ty);
                gr.DrawString("#" + (10 + i * 7), font, grey, box.Left + 40, ty);
                gr.DrawString("Driver Name " + (char)('A' + i), font, white, box.Left + 90, ty);
                gr.FillRectangle(new SolidBrush(Color.FromArgb(40, 120, 220)), box.Left + (int)(box.Width * 0.62), cy - 6, 30, 12);
                gr.DrawString("2." + (i * 13 % 9) + "k", font, white, box.Left + (int)(box.Width * 0.72), ty);
                gr.DrawString((i - s.SelfRow).ToString("+0.0;-0.0;0.0"), font, white, box.Right - 52, ty);
            }

            int bandBottom = bandTop + s.Rows * s.Pitch;
            gr.DrawString("Lap 4/12    SOF 1850    Best 1:32.4", font, amber, box.Left + 10,
                          box.Top + bandBottom + (box.Height - bandBottom - s.FontPx) / 2f - 1);
        }
    }

    static int TrueBandTop(Scene s) { return (int)Math.Round(s.Pitch * 1.4); }

    static int Clamp(int v) { return Math.Max(0, Math.Min(255, v)); }

    static Scene Make(string name, int left, int top, int pitch, int rows, Action<Scene> tweak)
    {
        var s = new Scene { Name = name, Pitch = pitch, Rows = rows, SelfRow = rows / 2 };
        int h = (int)Math.Round(pitch * 1.4) + rows * pitch + (int)Math.Round(pitch * 1.2);
        int w = pitch * 25;
        s.Box = new Rectangle(left, top, w, h);
        s.FontPx = Math.Max(10, pitch * 0.5f);
        if (tweak != null) tweak(s);
        return s;
    }

    static List<Frame> Frames(Scene s, int n)
    {
        var list = new List<Frame>();
        for (int i = 0; i < n; i++)
            using (var bmp = new Bitmap(ScreenW, ScreenH, PixelFormat.Format32bppRgb))
            {
                Paint(bmp, s, i);
                list.Add(Frame.FromBitmap(bmp, 0, 0));
            }
        return list;
    }

    static void RunScene(Scene s, Point[] seeds) { RunScene(s, 1, seeds); }

    // Tolerance above 1px only where an edge is invisible and inferred from the footer.
    static void RunScene(Scene s, int tol, Point[] seeds)
    {
        Check.Section(s.Name);
        var frames = Frames(s, 3);
        foreach (var seed in seeds)
        {
            var t0 = DateTime.UtcNow;
            var res = BoxAligner.Align(frames, s.Box.Left + seed.X, s.Box.Top + seed.Y);
            double ms = (DateTime.UtcNow - t0).TotalMilliseconds;
            string at = string.Format("click {0},{1}", seed.X, seed.Y);
            if (!res.Ok) { Check.True(at, false, res.Message); continue; }

            int dl = res.Left - s.Box.Left, dt = res.Top - s.Box.Top;
            int dr = res.Left + res.Width - s.Box.Right, db = res.Top + res.Height - s.Box.Bottom;
            Check.True(at + " rect", Math.Max(Math.Max(Math.Abs(dl), Math.Abs(dt)), Math.Max(Math.Abs(dr), Math.Abs(db))) <= tol,
                       string.Format("dL {0} dT {1} dR {2} dB {3}  {4:0}ms", dl, dt, dr, db, ms));
            Check.Near(at + " pitch", res.Grid.Pitch, s.Pitch, 0.35);
            Check.Equal(at + " rows", res.Grid.Rows, s.Rows);
            double trueTop = TrueBandTop(s) - dt;
            Check.Near(at + " band top", res.Grid.BandTop, trueTop, 2.0);
            if (s.Badge)
                Check.Near(at + " self row", res.Grid.SelfRowY, trueTop + s.SelfRow * s.Pitch + s.Pitch / 2.0, 1.5);
            Check.True(at + " title captured", res.Title != null, "");
        }
    }

    /// <summary>
    /// Crops of real iRacing screenshots, box at (150,150) in each, rows read by eye.
    /// RP_FIXTURES points at tests/fixtures; the section is skipped without it.
    /// </summary>
    static void RealCaptures()
    {
        string dir = Environment.GetEnvironmentVariable("RP_FIXTURES");
        Check.Section("real captures");
        if (string.IsNullOrEmpty(dir)) { Console.WriteLine("  (skipped: RP_FIXTURES not set)"); return; }

        // name, width, height, self row centre (NaN when your row is off this box)
        var cases = new object[][]
        {
            new object[] { "relative_pitlane_cockpit", 600, 280, 140.0 },
            new object[] { "relative_cockpit_scrolled", 600, 280, 140.0 },
            new object[] { "relative_spectator", 599, 279, 140.0 },
            new object[] { "relative_ui_edit_mode", 599, 278, 139.0 },
            new object[] { "standings_spectator", 599, 279, double.NaN },
        };
        TitleTemplate relative = null;
        foreach (var c in cases)
        {
            string name = (string)c[0];
            Frame f;
            using (var bmp = new Bitmap(System.IO.Path.Combine(dir, name + ".png"))) f = Frame.FromBitmap(bmp, 0, 0);
            foreach (var seed in new[] { new Point(300, 140), new Point(20, 20), new Point(580, 260) })
            {
                var r = BoxAligner.Align(new List<Frame> { f }, 150 + seed.X, 150 + seed.Y);
                string at = name + " @" + seed.X + "," + seed.Y;
                if (!r.Ok) { Check.True(at, false, r.Message); continue; }
                int err = Math.Max(Math.Max(Math.Abs(r.Left - 150), Math.Abs(r.Top - 150)),
                                   Math.Max(Math.Abs(r.Width - (int)c[1]), Math.Abs(r.Height - (int)c[2])));
                Check.True(at + " rect", err <= 1, string.Format("{0},{1} {2}x{3}", r.Left, r.Top, r.Width, r.Height));
                Check.Near(at + " pitch", r.Grid.Pitch, 24, 0.2);
                Check.Equal(at + " rows", r.Grid.Rows, 9);
                double self = (double)c[3];
                if (double.IsNaN(self)) Check.True(at + " no self row", !r.Grid.HaveBadge, "");
                else Check.Near(at + " self row", r.Grid.SelfRowY, self, 1.0);
                if (name == "relative_spectator" && relative == null) relative = r.Title;
            }
        }

        if (relative == null) { Check.True("relative title captured", false, ""); return; }
        foreach (var c in cases)
        {
            string name = (string)c[0];
            if (name == "relative_spectator") continue;
            Frame f;
            using (var bmp = new Bitmap(System.IO.Path.Combine(dir, name + ".png"))) f = Frame.FromBitmap(bmp, 0, 0);
            if (name.StartsWith("standings")) Check.InRange("title: " + name + " rejected", relative.Match(f), 0, TitleTemplate.MatchThreshold - 0.15);
            else if (name == "relative_ui_edit_mode") Check.InRange("title: " + name + " matched", relative.Match(f), TitleTemplate.MatchThreshold, 1);
        }
    }

    /// <summary>
    /// The box moved: real captures pasted elsewhere on a three-monitor desktop, at the
    /// same size and at 125% zoom, must be found again from the saved title alone.
    /// </summary>
    static void Relocation()
    {
        string dir = Environment.GetEnvironmentVariable("RP_FIXTURES");
        Check.Section("relocation");
        if (string.IsNullOrEmpty(dir)) { Console.WriteLine("  (skipped: RP_FIXTURES not set)"); return; }

        TitleTemplate tpl;
        using (var bmp = new Bitmap(System.IO.Path.Combine(dir, "relative_spectator.png")))
            tpl = BoxAligner.Align(new List<Frame> { Frame.FromBitmap(bmp, 0, 0) }, 450, 290).Title;
        if (tpl == null) { Check.True("template captured", false, ""); return; }

        // name, fixture, paste x, paste y, scale; expected box = paste + 150*scale, size 600*scale.
        var cases = new object[][]
        {
            new object[] { "cockpit view, same monitor", "relative_pitlane_cockpit", 300, 500, 1.0 },
            new object[] { "right-hand monitor of three", "relative_cockpit_scrolled", 4100, 300, 1.0 },
            new object[] { "125% HUD zoom", "relative_spectator", 2200, 200, 1.25 },
            new object[] { "standings open instead", "standings_spectator", 900, 300, 1.0 },
        };
        foreach (var c in cases)
        {
            string name = (string)c[0];
            int px = (int)c[2], py = (int)c[3];
            double scale = (double)c[4];
            using (var desk = new Bitmap(5760, 1080, PixelFormat.Format32bppRgb))
            using (var crop = new Bitmap(System.IO.Path.Combine(dir, (string)c[1] + ".png")))
            {
                FillLike(desk, crop);
                using (var g = Graphics.FromImage(desk))
                {
                    if (scale == 1.0) g.DrawImageUnscaled(crop, px, py);
                    else
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.DrawImage(crop, px, py, (int)(crop.Width * scale), (int)(crop.Height * scale));
                    }
                }
                var t0 = DateTime.UtcNow;
                var r = BoxRelocator.Find(desk, -1920, 0, tpl);
                double ms = (DateTime.UtcNow - t0).TotalMilliseconds;
                if (name.StartsWith("standings")) { Check.True(name + " not taken for Relative", r == null, string.Format("{0:0}ms", ms)); continue; }
                if (r == null) { Check.True(name, false, string.Format("not found  {0:0}ms", ms)); continue; }
                int ex = -1920 + px + (int)Math.Round(150 * scale), ey = py + (int)Math.Round(150 * scale);
                int err = Math.Max(Math.Abs(r.Left - ex), Math.Abs(r.Top - ey));
                Check.True(name, err <= 2 && Math.Abs(r.Width - 600 * scale) <= 3,
                           string.Format("{0},{1} {2}x{3} rows {4}  {5:0}ms", r.Left, r.Top, r.Width, r.Height, r.Grid.Rows, ms));
            }
        }
    }

    /// <summary>
    /// A real cockpit screenshot where the box moved and the old search failed (ClearType
    /// title edges, timing-strip dots). Crop sits at (0,500) of a 2528x1408 screen.
    /// </summary>
    static void RealRelocation()
    {
        string dir = Environment.GetEnvironmentVariable("RP_FIXTURES");
        Check.Section("real relocation");
        if (string.IsNullOrEmpty(dir)) { Console.WriteLine("  (skipped: RP_FIXTURES not set)"); return; }

        TitleTemplate tpl;
        using (var bmp = new Bitmap(System.IO.Path.Combine(dir, "relative_spectator.png")))
            tpl = BoxAligner.Align(new List<Frame> { Frame.FromBitmap(bmp, 0, 0) }, 450, 290).Title;
        using (var shot = new Bitmap(System.IO.Path.Combine(dir, "desktop_cockpit_moved.png")))
        {
            var t0 = DateTime.UtcNow;
            var r = BoxRelocator.Find(shot, 0, 500, tpl);
            double ms = (DateTime.UtcNow - t0).TotalMilliseconds;
            Check.True("moved box found", r != null && Math.Abs(r.Left - 351) <= 2 && Math.Abs(r.Top - 825) <= 2 && Math.Abs(r.Width - 600) <= 3,
                       r == null ? "not found" : string.Format("{0},{1} {2}x{3}  {4:0}ms", r.Left, r.Top, r.Width, r.Height, ms));

            var lite = BoxRelocator.Find(Frame.FromBitmap(shot, 0, 500), tpl, true);
            Check.True("moved box found by the title-only look", lite != null && Math.Abs(lite.Left - 351) <= 2 && Math.Abs(lite.Top - 825) <= 2,
                       lite == null ? "not found" : string.Format("{0},{1}", lite.Left, lite.Top));

            // A click on scenery must not return the whole screen as the box.
            Frame f = Frame.FromBitmap(shot, 0, 500);
            var junk = BoxAligner.Align(new List<Frame> { f }, 1200, 150);
            Check.True("click off the box rejected", !junk.Ok || junk.Width < 1000,
                       junk.Ok ? string.Format("{0}x{1}", junk.Width, junk.Height) : junk.Message);
        }
    }

    /// <summary>
    /// Noise around the crop's own edge colour, so the pasted crop's boundary is not a
    /// crisp rectangle that real scenery would never draw.
    /// </summary>
    static void FillLike(Bitmap desk, Bitmap crop)
    {
        long r = 0, g = 0, b = 0, n = 0;
        for (int x = 0; x < crop.Width; x += 4)
            foreach (int y in new[] { 0, crop.Height - 1 })
            { Color c = crop.GetPixel(x, y); r += c.R; g += c.G; b += c.B; n++; }
        var rnd = new Random(5);
        var data = desk.LockBits(new Rectangle(0, 0, desk.Width, desk.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
        var px = new int[desk.Width * desk.Height];
        for (int i = 0; i < px.Length; i++)
        {
            int d = rnd.Next(-18, 19);
            px[i] = (Clamp((int)(r / n) + d) << 16) | (Clamp((int)(g / n) + d) << 8) | Clamp((int)(b / n) + d);
        }
        System.Runtime.InteropServices.Marshal.Copy(px, 0, data.Scan0, px.Length);
        desk.UnlockBits(data);
    }

    [STAThread]
    /// <summary>
    /// Frames from a session clip (2026-11-30) where a sunlit car body behind the panel
    /// made the title check miss and the overlay blinked off. Same spot, so the title
    /// rectangle is fixed: captured from the clean frame, then matched against the others.
    /// </summary>
    static void BrightScenery()
    {
        string dir = Environment.GetEnvironmentVariable("RP_FIXTURES");
        Check.Section("bright scenery behind the title");
        if (string.IsNullOrEmpty(dir)) { Console.WriteLine("  (skipped: RP_FIXTURES not set)"); return; }
        Frame Load(string name)
        {
            using (var bmp = new Bitmap(System.IO.Path.Combine(dir, name))) return Frame.FromBitmap(bmp, 180, 830);
        }
        var tpl = TitleTemplate.Capture(Load("relative_bright_before.png"), 32, 36, 99, 17);
        if (tpl == null) { Check.True("title captured", false, ""); return; }
        Check.InRange("bright car body behind the title still matches",
                      tpl.Match(Load("relative_bright_scenery.png")), TitleTemplate.MatchThreshold, 1.0);
        Check.InRange("STANDINGS in the same spot rejected",
                      tpl.Match(Load("standings_same_spot.png")), 0, TitleTemplate.MatchThreshold - 0.1);
    }

    static int Main()
    {
        Point[] seeds = { new Point(300, 150), new Point(20, 20), new Point(560, 250), new Point(300, 12) };

        RunScene(Make("track, 1080p default", 640, 700, 24, 11, null), seeds);
        RunScene(Make("bright sky", 900, 80, 24, 11, s => s.Background = "sky"), seeds);
        RunScene(Make("dark cockpit under half the box", 300, 600, 24, 11, s => s.Background = "cockpit"), 8,
                 new[] { new Point(300, 150) });
        RunScene(Make("kerb stripes at the edges", 640, 700, 24, 11, s => s.Background = "kerb"), seeds);
        RunScene(Make("low opacity", 640, 650, 24, 11, s => s.Alpha = 0.6), seeds);
        RunScene(Make("small HUD scale", 400, 500, 18, 9, null), new[] { new Point(200, 100), new Point(15, 15) });
        RunScene(Make("large HUD scale", 200, 100, 34, 13, null), new[] { new Point(400, 250) });
        RunScene(Make("no self badge", 640, 700, 24, 11, s => s.Badge = false), new[] { new Point(300, 150) });
        RunScene(Make("touching the screen edge", 0, 1080 - 337, 24, 11, null), new[] { new Point(300, 150) });

        Check.Section("title recognition");
        var rel = Make("relative", 640, 700, 24, 11, null);
        var relFrames = Frames(rel, 2);
        var aligned = BoxAligner.Align(relFrames, rel.Box.Left + 300, rel.Box.Top + 150);
        if (aligned.Title == null) Check.True("title captured", false, "");
        else
        {
            Check.InRange("same box, next frame", aligned.Title.Match(relFrames[1]), TitleTemplate.MatchThreshold, 1.0);
            foreach (string other in new[] { "STANDINGS", "FUEL", "TIRES", "LAP TIMING", "WEATHER", "RADIO" })
            {
                var o = Make(other, 640, 700, 24, 11, s => s.Title = other);
                double m = aligned.Title.Match(Frames(o, 1)[0]);
                Check.InRange(other + " rejected", m, 0, TitleTemplate.MatchThreshold - 0.1);
            }
            var hidden = Make("hidden", 640, 700, 24, 11, s => { s.Alpha = 0; s.Title = ""; });
            Check.InRange("box closed rejected", aligned.Title.Match(Frames(hidden, 1)[0]), 0, 0.2);
        }

        RealCaptures();
        BrightScenery();
        Relocation();
        RealRelocation();

        Check.Section("misses");
        var miss = BoxAligner.Align(relFrames, 100, 100);
        Check.True("click on open track fails cleanly", !miss.Ok, miss.Message);

        return Check.Report("BoxAlignment");
    }
}
