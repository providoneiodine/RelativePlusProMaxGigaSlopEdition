using System;
using System.Collections.Generic;

namespace RelativePlus.Screen
{
    /// <summary>A found panel, in frame pixels: Left/Top are the first inside pixel.</summary>
    internal sealed class PanelRect
    {
        public int Left, Top, Right, Bottom;
        public double Score;
        public double[] SideScores = new double[4];

        public int Width { get { return Right - Left + 1; } }
        public int Height { get { return Bottom - Top + 1; } }
    }

    /// <summary>
    /// Finds the black box from one point inside it. The box has a faint one-pixel border
    /// brighter than both sides, and over bright scenery its translucent body darkens what
    /// is behind it; both are voted on per pixel, and the rectangle around the seed with
    /// the most complete four-sided border wins.
    /// </summary>
    internal static class PanelFinder
    {
        private enum Side { Left = 0, Top = 1, Right = 2, Bottom = 3 }

        private const sbyte Vote = 1, Unknown = 0, Contra = -1;

        /// <summary>Candidates kept per side; 8^4 rectangles are scored.</summary>
        private const int Candidates = 8;

        public const int MinWidth = 120, MinHeight = 80;

        /// <summary>Assumed coverage for a side lying on the capture boundary.</summary>
        private const double BoundaryCoverage = 0.6;

        /// <summary>
        /// Finds the panel containing (sx, sy), in frame coordinates. Several frames of the
        /// same region vote together, which carries an edge across moments where the
        /// scenery behind it happens to be as dark as the panel.
        /// </summary>
        public static PanelRect Find(IList<Frame> frames, int sx, int sy)
        {
            if (frames == null || frames.Count == 0) return null;
            Frame f0 = frames[0];
            int w = f0.Width, h = f0.Height;
            if (sx < 4 || sy < 4 || sx >= w - 4 || sy >= h - 4) return null;
            Lines.Clear();

            var cand = new List<int>[4];
            cand[(int)Side.Left] = TopCandidates(frames, Side.Left, 3, sx - 1);
            cand[(int)Side.Right] = TopCandidates(frames, Side.Right, sx + 1, w - 4);
            cand[(int)Side.Top] = TopCandidates(frames, Side.Top, 3, sy - 1);
            cand[(int)Side.Bottom] = TopCandidates(frames, Side.Bottom, sy + 1, h - 4);

            // A box flush with the screen edge has no outside to compare against, so the
            // capture boundary itself is offered as a candidate.
            cand[(int)Side.Left].Add(0);
            cand[(int)Side.Top].Add(0);
            cand[(int)Side.Right].Add(w - 1);
            cand[(int)Side.Bottom].Add(h - 1);

            PanelRect best = null;
            foreach (int l in cand[0])
            foreach (int r in cand[2])
            {
                if (r - l + 1 < MinWidth) continue;
                foreach (int t in cand[1])
                foreach (int b in cand[3])
                {
                    if (b - t + 1 < MinHeight) continue;
                    var pr = Score(frames, l, t, r, b);
                    if (best == null || pr.Score > best.Score) best = pr;
                }
            }
            if (best == null) return null;

            Refine(frames, best);
            Lines.Clear();
            return best;
        }

        /// <summary>
        /// Classifies one boundary pixel across all frames. (x, y) is the panel's own
        /// outermost pixel; the pixels beyond it are outside.
        /// </summary>
        private static sbyte Classify(IList<Frame> frames, Side side, int x, int y)
        {
            int v = 0, c = 0;
            int dx = side == Side.Left ? -1 : side == Side.Right ? 1 : 0;
            int dy = side == Side.Top ? -1 : side == Side.Bottom ? 1 : 0;
            for (int i = 0; i < frames.Count; i++)
            {
                Frame f = frames[i];
                float b = f.L(x, y);
                float o = f.L(x + 2 * dx, y + 2 * dy), o1 = f.L(x + dx, y + dy);
                float n = f.L(x - 2 * dx, y - 2 * dy), n1 = f.L(x - dx, y - dy);
                float oAvg = (o + o1) * 0.5f, nAvg = (b + n1) * 0.5f;

                // The sim draws a faint one-pixel border, brighter than both sides.
                bool ridge = b >= o + 5 && b >= n + 3 && b >= o1 + 2;
                // Over bright scenery the translucent body also darkens what is behind it.
                bool step = oAvg >= 28 && nAvg <= oAvg * 0.72f && oAvg - nAvg >= 12;
                if (ridge || step) v++;
                else if (b <= Math.Max(o, n) - 4 || (oAvg >= 40 && Math.Abs(nAvg - oAvg) < oAvg * 0.08f)) c++;
            }
            return v > c ? Vote : (c > v ? Contra : Unknown);
        }

        private static bool Vertical(Side s) { return s == Side.Left || s == Side.Right; }

        /// <summary>
        /// Ranks boundary lines by their longest unbroken run of votes. The panel border
        /// runs the full height or width of the box; text, badges and scenery edges do not.
        /// </summary>
        private static List<int> TopCandidates(IList<Frame> frames, Side side, int from, int to)
        {
            Frame f0 = frames[0];
            bool vert = Vertical(side);
            int along = vert ? f0.Height : f0.Width;
            from = Math.Max(3, from);
            to = Math.Min((vert ? f0.Width : f0.Height) - 4, to);

            var scored = new List<KeyValuePair<int, int>>();
            for (int p = from; p <= to; p++)
            {
                int best = 0, run = 0, contraRun = 0;
                for (int q = 3; q < along - 3; q++)
                {
                    sbyte s = vert ? Classify(frames, side, p, q) : Classify(frames, side, q, p);
                    if (s == Vote) { run++; contraRun = 0; }
                    else if (s == Contra && ++contraRun > 3) { run = 0; contraRun = 0; }
                    if (run > best) best = run;
                }
                if (best >= 20) scored.Add(new KeyValuePair<int, int>(p, best));
            }

            // Ties go to the line nearer the click, so the pick never depends on the sort's
            // algorithm (List.Sort is unstable and differs between .NET Framework and .NET 8).
            int click = side == Side.Left || side == Side.Top ? to : from;
            scored.Sort((a, b) =>
            {
                int c = b.Value.CompareTo(a.Value);
                return c != 0 ? c : Math.Abs(a.Key - click).CompareTo(Math.Abs(b.Key - click));
            });
            var picked = new List<int>();
            foreach (var kv in scored)
            {
                bool near = false;
                foreach (int p in picked) if (Math.Abs(p - kv.Key) <= 3) { near = true; break; }
                if (near) continue;
                picked.Add(kv.Key);
                if (picked.Count >= Candidates) break;
            }
            return picked;
        }

        /// <summary>Prefix counts of votes, contras and unknowns along one boundary line.</summary>
        private sealed class Line
        {
            public int[] V, C, U;
        }

        private static readonly Dictionary<long, Line> Lines = new Dictionary<long, Line>();

        private static Line GetLine(IList<Frame> frames, Side side, int pos)
        {
            long key = ((long)side << 32) | (uint)pos;
            Line ln;
            if (Lines.TryGetValue(key, out ln)) return ln;

            Frame f0 = frames[0];
            int along = Vertical(side) ? f0.Height : f0.Width;
            ln = new Line { V = new int[along + 1], C = new int[along + 1], U = new int[along + 1] };
            for (int q = 0; q < along; q++)
            {
                sbyte s = Unknown;
                if (q >= 3 && q < along - 3)
                    s = Vertical(side) ? Classify(frames, side, pos, q) : Classify(frames, side, q, pos);
                ln.V[q + 1] = ln.V[q] + (s == Vote ? 1 : 0);
                ln.C[q + 1] = ln.C[q] + (s == Contra ? 1 : 0);
                ln.U[q + 1] = ln.U[q] + (s == Unknown ? 1 : 0);
            }
            Lines[key] = ln;
            return ln;
        }

        /// <summary>Share of a boundary segment that reads as panel edge, 0-1.</summary>
        private static double Coverage(IList<Frame> frames, Side side, int line, int a, int b)
        {
            if (b < a) return 0;
            Frame f0 = frames[0];
            int limit = (Vertical(side) ? f0.Width : f0.Height) - 1;
            if (line == 0 || line == limit) return BoundaryCoverage;
            a = Math.Max(a, 3);
            b = Math.Min(b, (Vertical(side) ? f0.Height : f0.Width) - 4);
            if (b < a) return 0;
            Line ln = GetLine(frames, side, line);
            int v = ln.V[b + 1] - ln.V[a], c = ln.C[b + 1] - ln.C[a], u = ln.U[b + 1] - ln.U[a];
            return v / (v + 2.0 * c + 0.5 * u + 1e-9);
        }

        /// <summary>
        /// Four-side coverage, less a penalty when an edge keeps going past a corner: that
        /// means the true panel is bigger and this corner sits on internal content.
        /// </summary>
        private static PanelRect Score(IList<Frame> frames, int l, int t, int r, int b)
        {
            var pr = new PanelRect { Left = l, Top = t, Right = r, Bottom = b };
            pr.SideScores[0] = Coverage(frames, Side.Left, l, t, b);
            pr.SideScores[1] = Coverage(frames, Side.Top, t, l, r);
            pr.SideScores[2] = Coverage(frames, Side.Right, r, t, b);
            pr.SideScores[3] = Coverage(frames, Side.Bottom, b, l, r);

            Frame f0 = frames[0];
            const int Ext = 14;
            int w = f0.Width, h = f0.Height;
            double ext = 0;
            ext += Extension(frames, Side.Top, t, Math.Max(3, l - Ext), l - 3);
            ext += Extension(frames, Side.Top, t, r + 3, Math.Min(w - 4, r + Ext));
            ext += Extension(frames, Side.Bottom, b, Math.Max(3, l - Ext), l - 3);
            ext += Extension(frames, Side.Bottom, b, r + 3, Math.Min(w - 4, r + Ext));
            ext += Extension(frames, Side.Left, l, Math.Max(3, t - Ext), t - 3);
            ext += Extension(frames, Side.Left, l, b + 3, Math.Min(h - 4, b + Ext));
            ext += Extension(frames, Side.Right, r, Math.Max(3, t - Ext), t - 3);
            ext += Extension(frames, Side.Right, r, b + 3, Math.Min(h - 4, b + Ext));

            double sides = (pr.SideScores[0] + pr.SideScores[1] + pr.SideScores[2] + pr.SideScores[3]) / 4.0;
            pr.Score = sides - 1.5 * (ext / 8.0);
            return pr;
        }

        /// <summary>Coverage past a corner; nothing lies past a side on the capture boundary.</summary>
        private static double Extension(IList<Frame> frames, Side side, int line, int a, int b)
        {
            Frame f0 = frames[0];
            int limit = (Vertical(side) ? f0.Width : f0.Height) - 1;
            return line == 0 || line == limit ? 0 : Coverage(frames, side, line, a, b);
        }

        /// <summary>Settles each edge on the exact pixel, now its span is known.</summary>
        private static void Refine(IList<Frame> frames, PanelRect pr)
        {
            for (int pass = 0; pass < 2; pass++)
            {
                pr.Left = BestNear(frames, Side.Left, pr.Left, pr.Top, pr.Bottom);
                pr.Right = BestNear(frames, Side.Right, pr.Right, pr.Top, pr.Bottom);
                pr.Top = BestNear(frames, Side.Top, pr.Top, pr.Left, pr.Right);
                pr.Bottom = BestNear(frames, Side.Bottom, pr.Bottom, pr.Left, pr.Right);
            }
        }

        private static int BestNear(IList<Frame> frames, Side side, int pos, int a, int b)
        {
            Frame f0 = frames[0];
            int limit = (Vertical(side) ? f0.Width : f0.Height) - 4;
            if (pos < 3 || pos > limit) return pos;
            a = Math.Max(a, 3);
            b = Math.Min(b, (Vertical(side) ? f0.Height : f0.Width) - 4);
            int best = pos;
            double bestCov = -1;
            for (int p = Math.Max(3, pos - 2); p <= Math.Min(limit, pos + 2); p++)
            {
                double cov = Coverage(frames, side, p, a, b);
                if (cov > bestCov + 1e-9 || (Math.Abs(cov - bestCov) < 1e-9 && p == pos)) { bestCov = cov; best = p; }
            }
            return best;
        }
    }
}
