using System;
using System.Collections.Generic;

namespace RelativePlus.Screen
{
    /// <summary>The box's inner layout, in pixels from the panel's top-left.</summary>
    internal sealed class RowGridResult
    {
        public bool Ok;
        public double Pitch;
        public int Rows;

        /// <summary>Top of the first row slot and bottom of the last.</summary>
        public double BandTop, BandBottom;

        /// <summary>Centre of the player's highlighted row, or NaN when not on screen.</summary>
        public double SelfRowY = double.NaN;

        /// <summary>The title text, for recognising the box later.</summary>
        public int TitleX, TitleY, TitleW, TitleH;

        public bool HaveTitle, HaveFooter, HaveBadge;
        public int BadgeHeight;
        public int FooterY0, FooterY1;

        /// <summary>Empty vertical gaps through every row, as fractions of box width.</summary>
        public List<double[]> Channels = new List<double[]>();
    }

    /// <summary>
    /// Reads the row grid off the inside of a found panel. Text is grouped into horizontal
    /// clusters; the evenly spaced ones are driver rows, the odd one out at the top is the
    /// title and at the bottom the footer. Nothing here depends on HUD scale.
    /// </summary>
    internal static class RowGrid
    {
        private sealed class Cluster
        {
            public int Y0, Y1, X0, X1, Ink, Amber;
            public double AmberShare { get { return Ink > 0 ? (double)Amber / Ink : 0; } }
            public double Centre { get { return (Y0 + Y1) / 2.0; } }
        }

        public static RowGridResult Measure(Frame f, PanelRect p)
        {
            var res = new RowGridResult();
            int x0 = p.Left + 3, x1 = p.Right - 3, h = p.Height;
            if (x1 - x0 < 40 || h < 40) return res;

            // Panel background level, so 'ink' means lighter than this panel, at this opacity.
            var sample = new List<float>();
            for (int y = p.Top; y <= p.Bottom; y += 3)
                for (int x = x0; x <= x1; x += 5) sample.Add(f.L(x, y));
            sample.Sort();
            float bg = sample[sample.Count / 2];
            float inkLevel = Math.Max(bg + 45, 90);

            var ink = new int[h];
            var amb = new int[h];
            var inkMinX = new int[h];
            var inkMaxX = new int[h];
            for (int yy = 0; yy < h; yy++)
            {
                int y = p.Top + yy, n = 0, mn = int.MaxValue, mx = -1;
                for (int x = x0; x <= x1; x++)
                {
                    bool a = Frame.IsAmber(f.Rgb[y * f.Width + x]);
                    if (a || f.L(x, y) >= inkLevel)
                    {
                        n++;
                        if (a) amb[yy]++;
                        if (x < mn) mn = x;
                        mx = x;
                    }
                }
                // The panel's own border rows are not content.
                if (yy < 2 || yy >= h - 2) n = 0;
                ink[yy] = n; inkMinX[yy] = mn; inkMaxX[yy] = mx;
            }

            var clusters = Clusters(ink, amb, inkMinX, inkMaxX);
            if (clusters.Count < 3) return res;
            FindBadge(f, p, res);

            // Title and footer are amber chrome; driver rows are mostly white, bar the
            // player's own row, which the badge identifies.
            Cluster title = null, footer = null;
            if (IsChrome(clusters[0], res)) title = clusters[0];
            if (IsChrome(clusters[clusters.Count - 1], res)) footer = clusters[clusters.Count - 1];

            var rowsOnly = new List<Cluster>(clusters);
            if (footer != null) rowsOnly.Remove(footer);
            if (title != null) rowsOnly.Remove(title);
            if (rowsOnly.Count < 2) return res;

            int from = title != null ? title.Y1 + 1 : 0, to = footer != null ? footer.Y0 - 1 : h - 1;
            double pitch = AutoPitch(ink, from, to);
            if (res.HaveBadge && res.BadgeHeight > 8 && pitch > res.BadgeHeight * 1.6)
                pitch /= Math.Round(pitch / res.BadgeHeight);
            // Too few drivers to show a rhythm (a quiet practice): the badge is exactly one row tall.
            if (pitch < 8 && res.HaveBadge && res.BadgeHeight > 8) pitch = res.BadgeHeight;
            if (pitch < 8) return res;
            double phase = res.HaveBadge ? res.SelfRowY : InkPhase(ink, from, to, pitch);

            // Without amber chrome, an end cluster well off the grid is still the title or footer.
            if (title == null && !OnGrid(rowsOnly[0], phase, pitch)) { title = rowsOnly[0]; rowsOnly.RemoveAt(0); }
            if (footer == null && rowsOnly.Count > 2 && !OnGrid(rowsOnly[rowsOnly.Count - 1], phase, pitch))
                footer = rowsOnly[rowsOnly.Count - 1];

            if (title != null) title = TrimToAmber(f, p, title, amb, pitch);
            double top = title != null ? title.Y1 + 1 : 0;
            double bottom = footer != null ? footer.Y0 - 1 : h - 1;

            // Row slots whose centre sits between the title and the footer.
            double kMin = Math.Ceiling((top + pitch * 0.35 - phase) / pitch);
            double kMax = Math.Floor((bottom - pitch * 0.35 - phase) / pitch);
            int rows = (int)(kMax - kMin + 1);
            if (rows < 3) return res;

            res.Pitch = pitch;
            res.Rows = rows;
            res.BandTop = phase + kMin * pitch - pitch / 2;
            res.BandBottom = phase + kMax * pitch + pitch / 2;
            res.HaveFooter = footer != null;
            if (footer != null) { res.FooterY0 = footer.Y0; res.FooterY1 = footer.Y1; }

            if (title != null)
            {
                res.HaveTitle = true;
                int titleEnd = TitleTextEnd(f, p, title, inkLevel);
                res.TitleX = Math.Max(0, title.X0 - p.Left - 2);
                res.TitleY = Math.Max(0, title.Y0 - 2);
                // Padded right by two text heights of blank bar, so a longer title fails to match.
                res.TitleW = Math.Min(p.Width - res.TitleX - 2, titleEnd - title.X0 + 5 + 2 * (title.Y1 - title.Y0 + 1));
                res.TitleH = Math.Min(h - res.TitleY, title.Y1 - title.Y0 + 5);
            }
            FindChannels(f, p, inkLevel, res);
            res.Ok = true;
            return res;
        }

        /// <summary>
        /// Columns with no ink in any row: the room between the box's own content where
        /// extra columns can sit. Shown as a guide; columns are not placed from it.
        /// </summary>
        private static void FindChannels(Frame f, PanelRect p, float inkLevel, RowGridResult res)
        {
            const int MinChannel = 14;
            int y0 = p.Top + (int)Math.Max(0, res.BandTop), y1 = p.Top + (int)Math.Min(p.Height - 1, res.BandBottom);
            double bw = p.Width;
            int gapStart = -1;
            for (int x = p.Left + 2; x <= p.Right - 1; x++)
            {
                bool empty = x < p.Right - 1;
                for (int y = y0; y <= y1 && empty; y++)
                    if (f.L(x, y) >= inkLevel || Frame.IsAmber(f.Rgb[y * f.Width + x])) empty = false;
                if (empty) { if (gapStart < 0) gapStart = x; }
                else if (gapStart >= 0)
                {
                    if (x - gapStart >= MinChannel)
                        res.Channels.Add(new[] { (gapStart - p.Left) / bw, (x - 1 - p.Left) / bw });
                    gapStart = -1;
                }
            }
        }

        /// <summary>
        /// Right end of the title word itself. The expand icon at the far right of the
        /// title bar is the same on every box, so leaving it in would blur them together.
        /// </summary>
        /// <summary>
        /// Bright scenery behind the see-through title bar merges into the title cluster. The title
        /// text itself is amber, so a cluster taller than a row is cut down to its amber run.
        /// </summary>
        private static Cluster TrimToAmber(Frame f, PanelRect p, Cluster c, int[] amb, double pitch)
        {
            if (c.Y1 - c.Y0 + 1 <= pitch * 1.2) return c;
            int bestA = -1, bestB = -1, a = -1, gap = 0;
            for (int y = c.Y0; y <= c.Y1 + 1; y++)
            {
                bool on = y <= c.Y1 && amb[y] >= 2;
                if (on) { if (a < 0) a = y; gap = 0; continue; }
                if (a >= 0 && ++gap > 2)
                {
                    int b = y - gap;
                    if (b - a > bestB - bestA) { bestA = a; bestB = b; }
                    a = -1; gap = 0;
                }
            }
            if (a >= 0) { int b = c.Y1; if (b - a > bestB - bestA) { bestA = a; bestB = b; } }
            if (bestA < 0 || bestB - bestA + 1 > pitch * 1.2) return c;

            int mn = int.MaxValue, mx = -1;
            for (int y = bestA; y <= bestB; y++)
                for (int x = p.Left + 3; x <= p.Right - 3; x++)
                    if (Frame.IsAmber(f.Rgb[(p.Top + y) * f.Width + x])) { if (x < mn) mn = x; if (x > mx) mx = x; }
            if (mx < 0) return c;
            return new Cluster { Y0 = bestA, Y1 = bestB, X0 = mn, X1 = mx, Ink = c.Ink, Amber = c.Amber };
        }

        private static int TitleTextEnd(Frame f, PanelRect p, Cluster title, float inkLevel)
        {
            int end = title.X0, gap = 0, maxGap = Math.Max(12, (title.Y1 - title.Y0 + 1) * 2);
            for (int x = title.X0; x <= title.X1; x++)
            {
                bool any = false;
                for (int y = p.Top + title.Y0; y <= p.Top + title.Y1 && !any; y++)
                    any = f.L(x, y) >= inkLevel || Frame.IsAmber(f.Rgb[y * f.Width + x]);
                if (any) { end = x; gap = 0; }
                else if (++gap > maxGap) break;
            }
            return end;
        }

        private static bool IsChrome(Cluster c, RowGridResult res)
        {
            bool holdsBadge = res.HaveBadge && res.SelfRowY >= c.Y0 && res.SelfRowY <= c.Y1;
            return !holdsBadge && c.AmberShare > 0.25;
        }

        private static bool OnGrid(Cluster c, double phase, double pitch)
        {
            double k = (c.Centre - phase) / pitch;
            return Math.Abs(k - Math.Round(k)) < 0.22 && (c.Y1 - c.Y0) < pitch * 0.95;
        }

        /// <summary>Rows of ink separated by blank rows, ignoring specks.</summary>
        private static List<Cluster> Clusters(int[] ink, int[] amb, int[] mn, int[] mx)
        {
            var list = new List<Cluster>();
            Cluster cur = null;
            int gap = 0;
            for (int y = 0; y < ink.Length; y++)
            {
                if (ink[y] >= 2)
                {
                    if (cur == null) cur = new Cluster { Y0 = y, X0 = int.MaxValue, X1 = -1 };
                    cur.Y1 = y; cur.Ink += ink[y]; cur.Amber += amb[y];
                    cur.X0 = Math.Min(cur.X0, mn[y]); cur.X1 = Math.Max(cur.X1, mx[y]);
                    gap = 0;
                }
                else if (cur != null && ++gap >= 2)
                {
                    if (cur.Ink >= 12) list.Add(cur);
                    cur = null;
                }
            }
            if (cur != null && cur.Ink >= 12) list.Add(cur);
            return list;
        }

        /// <summary>
        /// Row pitch from the autocorrelation of the per-row ink profile, which holds up
        /// when neighbouring rows touch. The first lag near the best peak wins, so a
        /// multiple of the pitch is never taken for it.
        /// </summary>
        private static double AutoPitch(int[] ink, int from, int to)
        {
            int n = to - from + 1;
            if (n < 30) return 0;
            double mean = 0;
            for (int y = from; y <= to; y++) mean += ink[y];
            mean /= n;

            int maxLag = Math.Min(90, n / 2);
            var ac = new double[maxLag + 2];
            double best = 0;
            for (int lag = 8; lag <= maxLag + 1; lag++)
            {
                double sum = 0;
                for (int y = from; y + lag <= to; y++) sum += (ink[y] - mean) * (ink[y + lag] - mean);
                ac[lag] = sum / (n - lag);
                if (lag <= maxLag && ac[lag] > best) best = ac[lag];
            }
            if (best <= 0) return 0;

            for (int lag = 9; lag < maxLag; lag++)
            {
                if (ac[lag] < best * 0.8 || ac[lag] < ac[lag - 1] || ac[lag] < ac[lag + 1]) continue;
                // Parabolic peak for a sub-pixel pitch.
                double a = ac[lag - 1], b = ac[lag], c = ac[lag + 1];
                double d = a - 2 * b + c;
                return lag + (Math.Abs(d) > 1e-9 ? 0.5 * (a - c) / d : 0);
            }
            return 0;
        }

        /// <summary>Ink-weighted circular mean of row positions modulo the pitch.</summary>
        private static double InkPhase(int[] ink, int from, int to, double pitch)
        {
            double sx = 0, sy = 0;
            for (int y = from; y <= to; y++)
            {
                double a = 2 * Math.PI * y / pitch;
                sx += ink[y] * Math.Cos(a); sy += ink[y] * Math.Sin(a);
            }
            double ph = Math.Atan2(sy, sx) / (2 * Math.PI) * pitch;
            return ph < 0 ? ph + pitch : ph;
        }

        private static void FindBadge(Frame f, PanelRect p, RowGridResult res)
        {
            double centre; int height;
            if (!LocateBadge(f, p.Left, p.Top, Math.Max(20, p.Width / 6), p.Height, out centre, out height)) return;
            res.HaveBadge = true;
            res.BadgeHeight = height;
            res.SelfRowY = centre;
        }

        /// <summary>
        /// The solid amber badge behind the player's position, at the left of their row.
        /// Its centre is the self row; <paramref name="centre"/> is from the strip top.
        /// </summary>
        public static bool LocateBadge(Frame f, int left, int top, int span, int height,
                                       out double centre, out int badgeHeight)
        {
            centre = double.NaN; badgeHeight = 0;
            span = Math.Min(span, f.Width - left);
            height = Math.Min(height, f.Height - top);
            int bestStart = -1, bestLen = 0, runStart = -1, runEnd = -1, solid = 0;
            for (int yy = 0; yy < height; yy++)
            {
                int y = top + yy, first = -1, last = -1, hits = 0;
                // Leftmost amber run only; the car number and name further right can
                // also be amber on the player's row.
                for (int x = left, gap = 0; x < left + span; x++)
                {
                    if (!Frame.IsAmber(f.Rgb[y * f.Width + x])) { if (first >= 0 && ++gap > 6) break; continue; }
                    if (first < 0) first = x;
                    last = x; hits++; gap = 0;
                }
                // The position number is printed over the badge, so rows through the
                // digits are only partly amber; the rows above and below them are solid,
                // which is what tells a badge from amber text.
                int w = last - first + 1;
                if (first < 0 || w < 8 || hits < w * 0.45) continue;
                if (runStart < 0 || yy - runEnd > 3) { runStart = yy; solid = 0; }
                runEnd = yy;
                if (w >= 12 && hits >= w * 0.85) solid++;
                if (solid >= 4 && runEnd - runStart + 1 > bestLen) { bestLen = runEnd - runStart + 1; bestStart = runStart; }
            }
            if (bestLen < 8) return false;
            badgeHeight = bestLen;
            centre = bestStart + bestLen / 2.0;
            return true;
        }
    }
}
