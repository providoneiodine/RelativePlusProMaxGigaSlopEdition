using System;
using System.Collections.Generic;
using System.Drawing;

namespace RelativePlus.Screen
{
    /// <summary>
    /// Finds the Relative box again after it has moved: garage to cockpit, or another
    /// monitor layout. One desktop grab is searched for the saved title at the same size,
    /// then for the amber self-row badge at any size, and each hit is confirmed by a full
    /// alignment whose title must match the saved one.
    /// </summary>
    internal static class BoxRelocator
    {
        private const int MaxTitleHits = 40, MaxBadgeHits = 8;

        // The whole-desktop buffer is kept between searches: it is tens of MB, so a fresh
        // one per search would land on the large object heap every time.
        private static Frame _desk;
        private static bool[] _deskMask;
        private static readonly object DeskLock = new object();

        /// <summary>
        /// Searches near the last box first, which covers a garage/cockpit swap on the same
        /// monitor, then the whole virtual desktop.
        /// </summary>
        public static AlignmentResult FindOnScreen(TitleTemplate tpl, Rectangle near, int vx, int vy, int vw, int vh,
                                                   bool titleOnly = false)
        {
            if (tpl == null) return null;
            if (near.Width > 0 && near.Height > 0)
            {
                var r = Rectangle.Intersect(new Rectangle(vx, vy, vw, vh),
                                            Rectangle.Inflate(near, near.Width, near.Height));
                Frame f = Frame.Grab(r.X, r.Y, r.Width, r.Height);
                var hit = f == null ? null : Find(f, tpl, titleOnly);
                if (hit != null) return hit;
            }
            lock (DeskLock)
            {
                if (_desk == null || _desk.Width != vw || _desk.Height != vh || _desk.OriginX != vx || _desk.OriginY != vy)
                {
                    _desk = new Frame(vw, vh, vx, vy);
                }
                if (_deskMask == null || _deskMask.Length != vw * vh) _deskMask = new bool[vw * vh];
                return _desk.Recapture() ? Find(_desk, tpl, titleOnly, _deskMask) : null;
            }
        }

        /// <summary>Searches a desktop image whose top-left sits at (originX, originY).</summary>
        public static AlignmentResult Find(Bitmap screen, int originX, int originY, TitleTemplate tpl)
        {
            return Find(Frame.FromBitmap(screen, originX, originY), tpl);
        }

        /// <summary>titleOnly skips the any-size badge pass, for cheap repeated looks.</summary>
        public static AlignmentResult Find(Frame screen, TitleTemplate tpl, bool titleOnly = false, bool[] mask = null)
        {
            if (tpl == null) return null;
            int w = screen.Width, h = screen.Height;
            bool[] amber = AmberMask(screen, mask);

            foreach (Point p in TitleHits(amber, w, h, tpl))
            {
                var moved = tpl.MovedTo(screen.OriginX + p.X, screen.OriginY + p.Y);
                Frame small = screen.Sub(p.X - 1, p.Y - 1, tpl.W + 2, tpl.H + 2);
                if (moved.Match(small) < TitleTemplate.MatchThreshold) continue;
                var r = AlignAround(screen, p.X + tpl.W / 4, p.Y + tpl.H / 2);
                if (r != null && r.Ok && r.Title != null && tpl.Similarity(r.Title) >= TitleTemplate.MatchThreshold) return r;
            }

            if (titleOnly) return null;

            // Not at the old size, so the HUD zoom changed: try each badge-shaped block.
            foreach (Point p in BadgeHits(amber, w, h))
            {
                var r = AlignAround(screen, p.X, p.Y);
                if (r != null && r.Ok && r.Title != null && tpl.Similarity(r.Title) >= TitleTemplate.MatchThreshold) return r;
            }
            return null;
        }

        private static bool[] AmberMask(Frame f, bool[] reuse)
        {
            var m = reuse != null && reuse.Length == f.Rgb.Length ? reuse : new bool[f.Rgb.Length];
            for (int i = 0; i < m.Length; i++) m[i] = Frame.IsAmber(f.Rgb[i]);
            return m;
        }

        /// <summary>
        /// Same-size title positions: anchored on amber stroke starts, kept when nearly all
        /// sampled title pixels are amber there too.
        /// </summary>
        private static List<Point> TitleHits(bool[] amber, int w, int h, TitleTemplate tpl)
        {
            // Interior stroke pixels only: ClearType tints glyph edges, which then fail the
            // amber test even though they are part of the title.
            var ink = new List<Point>();
            for (int y = 0; y < tpl.H; y++)
                for (int x = 1; x < tpl.W - 1; x++)
                    if (tpl.Mask[y * tpl.W + x] && tpl.Mask[y * tpl.W + x - 1] && tpl.Mask[y * tpl.W + x + 1])
                        ink.Add(new Point(x, y));
            var hits = new List<Point>();
            if (ink.Count == 0) return hits;

            // The first interior pixel sits just right of a tinted edge, so on screen it is
            // an amber pixel with no amber to its left or above.
            Point anchor = ink[0];
            var samples = new List<Point>();
            int step = Math.Max(1, ink.Count / 48);
            for (int i = 0; i < ink.Count; i += step) samples.Add(ink[i]);

            for (int y = 1; y < h && hits.Count < MaxTitleHits; y++)
                for (int x = 1; x < w; x++)
                {
                    int i = y * w + x;
                    if (!amber[i] || amber[i - 1] || amber[i - w]) continue;
                    int ox = x - anchor.X, oy = y - anchor.Y;
                    if (ox < 0 || oy < 0 || ox + tpl.W > w || oy + tpl.H > h) continue;

                    int on = 0;
                    foreach (Point s in samples) if (amber[(oy + s.Y) * w + ox + s.X]) on++;
                    if (on < samples.Count * 0.8) continue;
                    if (!Near(hits, ox, oy, 4)) hits.Add(new Point(ox, oy));
                    if (hits.Count >= MaxTitleHits) break;
                }
            return hits;
        }

        /// <summary>
        /// Solid amber blocks the size of a row badge. Rows through the digits break up,
        /// so a block is solid rows sharing a left edge with only short gaps between.
        /// </summary>
        private static List<Point> BadgeHits(bool[] amber, int w, int h)
        {
            var open = new List<int[]>();   // x0, len, firstY, lastY, solidRows
            var done = new List<int[]>();
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; )
                {
                    if (!amber[y * w + x]) { x++; continue; }
                    int x0 = x;
                    while (x < w && amber[y * w + x]) x++;
                    int len = x - x0;
                    if (len < 10 || len > 120) continue;

                    int[] g = null;
                    foreach (var o in open)
                        if (Math.Abs(o[0] - x0) <= 2 && Math.Abs(o[1] - len) <= 3 && y - o[3] <= 24) { g = o; break; }
                    if (g == null) open.Add(new[] { x0, len, y, y, 1 });
                    else { g[3] = y; g[4]++; }
                }
                // Close blocks that have gone quiet.
                for (int k = open.Count - 1; k >= 0; k--)
                    if (y - open[k][3] > 24) { done.Add(open[k]); open.RemoveAt(k); }
            }
            done.AddRange(open);

            var scored = new List<KeyValuePair<double, Point>>();
            foreach (var g in done)
            {
                int span = g[3] - g[2] + 1;
                if (g[4] < 4 || span < 8 || span > 120) continue;
                double aspect = (double)g[1] / span;
                if (aspect < 0.5 || aspect > 3) continue;
                // A badge is a rectangle: both side columns stay amber top to bottom, digits
                // sit in the middle. Track-map and timing-strip dots are round and fail this.
                int edges = 0;
                for (int y = g[2]; y <= g[3]; y++)
                {
                    if (amber[y * w + g[0] + 1]) edges++;
                    if (amber[y * w + g[0] + g[1] - 2]) edges++;
                }
                double straight = edges / (2.0 * span);
                if (straight < 0.85) continue;
                scored.Add(new KeyValuePair<double, Point>(straight, new Point(g[0] + g[1] / 2, g[2] + span / 2)));
            }
            scored.Sort((a, b) => b.Key.CompareTo(a.Key));
            var hits = new List<Point>();
            foreach (var kv in scored)
            {
                if (Near(hits, kv.Value.X, kv.Value.Y, 10)) continue;
                hits.Add(kv.Value);
                if (hits.Count >= MaxBadgeHits) break;
            }
            return hits;
        }

        private static bool Near(List<Point> list, int x, int y, int d)
        {
            foreach (Point p in list) if (Math.Abs(p.X - x) <= d && Math.Abs(p.Y - y) <= d) return true;
            return false;
        }

        /// <summary>Aligns from a seed inside the box; the region allows a box up to ~1500px wide.</summary>
        private static AlignmentResult AlignAround(Frame screen, int sx, int sy)
        {
            int x0 = Math.Max(0, sx - 500), y0 = Math.Max(0, sy - 500);
            Frame f = screen.Sub(x0, y0, sx + 1500 - x0, sy + 500 - y0);
            return BoxAligner.Align(new List<Frame> { f }, sx - x0, sy - y0);
        }
    }
}
