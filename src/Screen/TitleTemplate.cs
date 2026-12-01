using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace RelativePlus.Screen
{
    /// <summary>
    /// The Relative box's title, captured as a binary text mask at alignment time. The
    /// overlay later re-reads the same screen pixels and draws only while they still
    /// match, so recognising the box needs no calibration and survives any HUD scale.
    /// </summary>
    internal sealed class TitleTemplate
    {
        /// <summary>Screen rectangle of the title text.</summary>
        public int X, Y, W, H;
        public bool[] Mask;

        /// <summary>Overlap needed to call the box open; other titles score far below.</summary>
        public const double MatchThreshold = 0.7;

        public static string DefaultPath()
        {
            return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "relative.title");
        }

        public static TitleTemplate Capture(Frame f, int fx, int fy, int w, int h)
        {
            if (w < 8 || h < 4) return null;
            var t = new TitleTemplate { X = f.OriginX + fx, Y = f.OriginY + fy, W = w, H = h };
            t.Mask = InkMask(f, fx, fy, w, h, InkFloor(f, fx, fy, w, h));
            int n = 0;
            foreach (bool b in t.Mask) if (b) n++;
            return n >= 15 ? t : null;
        }

        /// <summary>
        /// Lightness a non-amber pixel needs to count as text: 110, or well above the area's
        /// median when bright scenery shows through the panel. A fixed 110 read the whole
        /// rectangle as ink over a sunlit car body, which hid the overlay.
        /// </summary>
        private static float InkFloor(Frame f, int fx, int fy, int w, int h)
        {
            var lum = new List<float>(w * h);
            float[] all = f.Lum;
            for (int y = Math.Max(0, fy); y < Math.Min(f.Height, fy + h); y++)
                for (int x = Math.Max(0, fx); x < Math.Min(f.Width, fx + w); x++) lum.Add(all[y * f.Width + x]);
            if (lum.Count == 0) return 110f;
            lum.Sort();
            return Math.Max(110f, lum[lum.Count / 2] + 45f);
        }

        /// <summary>Text pixels: amber, or lighter than <paramref name="floor"/>.</summary>
        private static bool[] InkMask(Frame f, int fx, int fy, int w, int h, float floor)
        {
            var m = new bool[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int sx = fx + x, sy = fy + y;
                    if (sx < 0 || sy < 0 || sx >= f.Width || sy >= f.Height) continue;
                    int i = sy * f.Width + sx;
                    m[y * w + x] = f.Lum[i] >= floor || Frame.IsAmber(f.Rgb[i]);
                }
            return m;
        }

        /// <summary>
        /// Best intersection-over-union against a live frame of the same rectangle grown
        /// by one pixel each side, so a one-pixel shift in rasterisation still matches.
        /// </summary>
        public double Match(Frame live)
        {
            if (live == null || Mask == null) return 0;
            int ox = X - live.OriginX, oy = Y - live.OriginY;
            float floor = InkFloor(live, ox - 1, oy - 1, W + 2, H + 2);
            double best = 0;
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    bool[] m = InkMask(live, ox + dx, oy + dy, W, H, floor);
                    int inter = 0, uni = 0;
                    for (int i = 0; i < m.Length; i++)
                    {
                        if (m[i] && Mask[i]) inter++;
                        if (m[i] || Mask[i]) uni++;
                    }
                    if (uni > 0) best = Math.Max(best, (double)inter / uni);
                }
            return best;
        }

        /// <summary>The same title at another screen position.</summary>
        public TitleTemplate MovedTo(int x, int y)
        {
            return new TitleTemplate { X = x, Y = y, W = W, H = H, Mask = Mask };
        }

        /// <summary>
        /// Shape similarity to a title captured at a different HUD zoom: the other mask is
        /// resampled onto this one's grid, then compared as in <see cref="Match"/>.
        /// </summary>
        public double Similarity(TitleTemplate other)
        {
            if (other == null || other.Mask == null || Mask == null) return 0;
            var m = new bool[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    int ox = (int)((x + 0.5) * other.W / W), oy = (int)((y + 0.5) * other.H / H);
                    m[y * W + x] = other.Mask[Math.Min(other.H - 1, oy) * other.W + Math.Min(other.W - 1, ox)];
                }
            double best = 0;
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int inter = 0, uni = 0;
                    for (int y = 0; y < H; y++)
                        for (int x = 0; x < W; x++)
                        {
                            int sx = x + dx, sy = y + dy;
                            bool a = sx >= 0 && sy >= 0 && sx < W && sy < H && m[sy * W + sx];
                            bool b = Mask[y * W + x];
                            if (a && b) inter++;
                            if (a || b) uni++;
                        }
                    if (uni > 0) best = Math.Max(best, (double)inter / uni);
                }
            return best;
        }

        /// <summary>Samples the screen and scores it; the cost is one title-sized grab.</summary>
        public double MatchScreen()
        {
            return Match(Frame.Grab(X - 1, Y - 1, W + 2, H + 2));
        }

        public void Save(string path)
        {
            var sb = new StringBuilder();
            sb.AppendLine("# RelativePlus: Relative box title, captured when the box was aligned.");
            sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0} {1} {2} {3}", X, Y, W, H));
            for (int y = 0; y < H; y++)
            {
                for (int x = 0; x < W; x++) sb.Append(Mask[y * W + x] ? '#' : '.');
                sb.AppendLine();
            }
            File.WriteAllText(path, sb.ToString());
        }

        public static TitleTemplate Load(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                string[] lines = File.ReadAllLines(path);
                int i = 0;
                while (i < lines.Length && lines[i].StartsWith("#")) i++;
                string[] head = lines[i++].Split(' ');
                var t = new TitleTemplate
                {
                    X = int.Parse(head[0], CultureInfo.InvariantCulture),
                    Y = int.Parse(head[1], CultureInfo.InvariantCulture),
                    W = int.Parse(head[2], CultureInfo.InvariantCulture),
                    H = int.Parse(head[3], CultureInfo.InvariantCulture)
                };
                t.Mask = new bool[t.W * t.H];
                for (int y = 0; y < t.H; y++)
                {
                    string row = lines[i + y];
                    for (int x = 0; x < t.W && x < row.Length; x++) t.Mask[y * t.W + x] = row[x] == '#';
                }
                return t;
            }
            catch (Exception) { return null; }
        }
    }
}
