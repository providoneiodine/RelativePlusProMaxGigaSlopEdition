using System;

namespace RelativePlus.Screen
{
    /// <summary>
    /// Finds the amber badge the sim draws on the player's own row, so the columns follow
    /// a scrolled box. Shares its badge test with alignment, so both agree on the row.
    /// </summary>
    internal sealed class SelfRowLocator
    {
        public bool Found { get; private set; }

        /// <summary>Centre of the badge, in pixels from the top of the box.</summary>
        public double CentreY { get; private set; }

        public void Scan(int boxX, int boxY, int boxWidth, int boxHeight)
        {
            Found = false;
            if (boxWidth <= 0 || boxHeight <= 0) return;

            int span = Math.Max(20, boxWidth / 6);
            Frame f = Frame.Grab(boxX, boxY, span, boxHeight);
            if (f == null) return;

            double centre; int height;
            if (!RowGrid.LocateBadge(f, 0, 0, span, boxHeight, out centre, out height)) return;
            CentreY = centre;
            Found = true;
        }
    }
}
