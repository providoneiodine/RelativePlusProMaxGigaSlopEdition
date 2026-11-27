using System;
using RelativePlus.Configuration;

namespace RelativePlus.Ui.Layout
{
    /// <summary>
    /// Works out where every element goes. With DeriveLayout on the window rect is
    /// the whole black box: title and footer are carved off by proportion, the band
    /// between them divides into evenly pitched rows, and columns are placed by
    /// fraction of the width. Resizing the frame rescales the lot.
    ///
    /// Depends only on the config and the box size, so it can be checked without a
    /// window or a running sim.
    /// </summary>
    internal static class LayoutCalculator
    {
        /// <param name="w">Window width in pixels.</param>
        /// <param name="h">Height of the black box itself, excluding the conditions bar.</param>
        public static OverlayMetrics Compute(OverlayConfig cfg, double w, double h)
        {
            var m = new OverlayMetrics();

            if (cfg.DeriveLayout && w > 0 && h > 0)
            {
                double top = h * cfg.TitleFrac;
                double bottom = h * (1.0 - cfg.FooterFrac);
                double band = Math.Max(1, bottom - top);

                int rows = Math.Max(1, cfg.VisibleRows);
                m.RowPitch = band / rows;
                // Your car sits in the middle row of the box, plus any fine trim.
                m.SelfRowY = top + band / 2.0 + cfg.RowOffsetTrim;
                m.RowsEachSide = (rows - 1) / 2;

                // Rows may only be drawn between the title bar and the footer.
                m.BandTop = top;
                m.BandBottom = bottom;

                // Manufacturer icon, between the car number and the driver name.
                m.CarIconX = w * cfg.CarIconLeftFrac;
                m.CarIconW = Math.Max(2, w * (cfg.CarIconRightFrac - cfg.CarIconLeftFrac));

                // Lap time sits on its own in the gap left of the licence icons.
                m.LastX = w * cfg.PitLeftFrac;
                m.LastW = Math.Max(1, w * (cfg.LastRightFrac - cfg.PitLeftFrac));

                // The two pit columns bracket the licence and iRating badges rather than
                // sharing one span across them. State goes in the channel between the
                // safety rating disc and the licence pill; the stop clock goes between
                // iRating and the delta numbers.
                m.PitX = w * cfg.PitStateLeftFrac;
                m.PitW = Math.Max(2, w * (cfg.PitStateRightFrac - cfg.PitStateLeftFrac));

                m.ExtraX = w * cfg.PitClockLeftFrac;
                m.ExtraW = Math.Max(2, w * (cfg.PitClockRightFrac - cfg.PitClockLeftFrac));

                // Predicted iRating change, in the gap between the iRating number
                // and the delta figures.
                m.IrX = w * cfg.IRatingLeftFrac;
                m.IrW = Math.Max(2, w * (cfg.IRatingRightFrac - cfg.IRatingLeftFrac));

            }
            else
            {
                m.RowPitch = cfg.RowPitch;
                m.SelfRowY = cfg.FirstRowOffset;
                m.RowsEachSide = cfg.RowsEachSide;
                m.BandTop = 0;
                m.BandBottom = h;

                // No number-to-name gap concept in the fixed-pixel layout.
                m.CarIconX = 0;
                m.CarIconW = 0;

                m.PitX = 0;
                m.PitW = cfg.PitWidth;
                m.ExtraX = cfg.PitWidth + cfg.ColumnGap;
                m.ExtraW = cfg.PitWidth;
                m.LastX = m.ExtraX + m.ExtraW + cfg.ColumnGap;
                m.LastW = cfg.LastWidth;
                m.IrX = m.LastX + m.LastW + cfg.ColumnGap;
                m.IrW = cfg.PitWidth;
            }

            return m;
        }
    }
}
