using System;
using System.Collections.Generic;
using System.Threading;

namespace RelativePlus.Screen
{
    /// <summary>Where the black box is and how its rows sit, in screen pixels.</summary>
    internal sealed class AlignmentResult
    {
        public bool Ok;
        public string Message = "";
        public int Left, Top, Width, Height;
        public RowGridResult Grid;
        public TitleTemplate Title;
        public double Confidence;
    }

    /// <summary>
    /// One click to aligned: captures a few frames around the point, finds the panel, then
    /// reads its rows and title. Pure measuring lives in <see cref="Align(IList{Frame}, int, int)"/>
    /// so tests can feed rendered frames.
    /// </summary>
    internal static class BoxAligner
    {
        /// <summary>How far from the click the box may extend, in each direction.</summary>
        private const int ReachX = 1100, ReachY = 750;

        public static AlignmentResult AlignAt(int screenX, int screenY, int vx, int vy, int vw, int vh)
        {
            int x0 = Math.Max(vx, screenX - ReachX), y0 = Math.Max(vy, screenY - ReachY);
            int x1 = Math.Min(vx + vw, screenX + ReachX), y1 = Math.Min(vy + vh, screenY + ReachY);

            // Spread over a fraction of a second so moving scenery lights up more of the border.
            var frames = new List<Frame>();
            for (int i = 0; i < 5; i++)
            {
                Frame f = Frame.Grab(x0, y0, x1 - x0, y1 - y0);
                if (f != null) frames.Add(f);
                if (i < 4) Thread.Sleep(70);
            }
            if (frames.Count == 0) return new AlignmentResult { Message = "Could not capture the screen." };
            return Align(frames, screenX - x0, screenY - y0);
        }

        public static AlignmentResult Align(IList<Frame> frames, int seedX, int seedY)
        {
            var res = new AlignmentResult();
            PanelRect p = PanelFinder.Find(frames, seedX, seedY);
            if (p == null || p.Score < 0.35)
            {
                res.Message = "No black box found there - click inside the Relative box.";
                return res;
            }

            Frame f = frames[0];
            // A seed outside any box can pick the whole capture; a real box never touches 3 sides.
            int edges = (p.Left <= 1 ? 1 : 0) + (p.Top <= 1 ? 1 : 0) + (p.Right >= f.Width - 2 ? 1 : 0) + (p.Bottom >= f.Height - 2 ? 1 : 0);
            if (edges >= 3)
            {
                res.Message = "No black box found there - click inside the Relative box.";
                return res;
            }
            res.Left = f.OriginX + p.Left;
            res.Top = f.OriginY + p.Top;
            res.Width = p.Width;

            if (p.SideScores[3] < 0.5) RecoverBottom(f, p);
            res.Height = p.Height;
            res.Grid = RowGrid.Measure(f, p);
            if (!res.Grid.Ok || res.Grid.Rows > 20)
            {
                res.Message = "Found a panel but no driver rows in it - is the Relative box open?";
                return res;
            }

            if (res.Grid.HaveTitle)
                res.Title = TitleTemplate.Capture(f, p.Left + res.Grid.TitleX, p.Top + res.Grid.TitleY,
                                                  res.Grid.TitleW, res.Grid.TitleH);

            double conf = Math.Max(0, Math.Min(1, p.Score)) * 0.6;
            if (res.Grid.HaveTitle) conf += 0.15;
            if (res.Grid.HaveFooter) conf += 0.1;
            if (res.Grid.HaveBadge) conf += 0.15;
            res.Confidence = Math.Min(1, conf);
            res.Ok = true;
            res.Message = res.Grid.HaveBadge ? "Aligned to the box." : "Aligned, but your row was not seen - check the rows.";
            return res;
        }

        /// <summary>
        /// A box over a black dash has no visible bottom edge. Its footer is still there, so
        /// the bottom is placed below it by the same margin the title keeps from the top.
        /// </summary>
        private static void RecoverBottom(Frame f, PanelRect p)
        {
            var probe = new PanelRect { Left = p.Left, Top = p.Top, Right = p.Right,
                                        Bottom = Math.Min(f.Height - 1, p.Top + p.Width) };
            var g = RowGrid.Measure(f, probe);
            if (!g.Ok || !g.HaveFooter || !g.HaveTitle) return;
            int margin = g.TitleY + 2;
            p.Bottom = Math.Min(f.Height - 1, p.Top + g.FooterY1 + margin);
        }
    }
}
