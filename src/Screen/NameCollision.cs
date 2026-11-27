using System;

namespace RelativePlus.Screen
{
    /// <summary>
    /// Reads a thin strip of the sim's name column just left of the LAST cell. Ink there
    /// means the driver or team name runs on under the lap time, so the cell needs a
    /// backing. The strip sits outside everything RelativePlus draws, so the overlay
    /// showing up in the capture never changes the answer.
    /// </summary>
    internal static class NameCollision
    {
        /// <summary>Strip width in pixels; wider than the gap between two words.</summary>
        public const int StripWidth = 8;

        /// <summary>Gap between the strip and the cell, so anti-aliasing of the cell edge stays out.</summary>
        public const int StripGap = 1;

        /// <summary>Glyph pixels must beat the row's median luminance by this much.</summary>
        private const float InkContrast = 45f;
        private const float InkFloor = 95f;
        private const int MinInkPixels = 3;

        /// <summary>
        /// Checks one row. y is the row centre in strip pixels; bg comes back as the row's
        /// own background (0x00RRGGBB), for painting a backing that reads as the name
        /// being clipped rather than as a box laid over it.
        /// </summary>
        public static bool Check(Frame strip, double y, double pitch, out int bg)
        {
            bg = 0;
            if (strip == null || strip.Width <= 0 || pitch <= 0) return false;
            int half = Math.Max(2, (int)Math.Round(pitch * 0.30));
            int y0 = Math.Max(0, (int)Math.Round(y) - half);
            int y1 = Math.Min(strip.Height - 1, (int)Math.Round(y) + half);
            if (y1 <= y0) return false;

            float[] lum = strip.Lum;
            int n = (y1 - y0 + 1) * strip.Width;
            var sorted = new float[n];
            int k = 0;
            for (int yy = y0; yy <= y1; yy++)
                for (int x = 0; x < strip.Width; x++) sorted[k++] = lum[yy * strip.Width + x];
            Array.Sort(sorted);
            float median = sorted[n / 2];

            int ink = 0;
            long r = 0, g = 0, b = 0; int bgCount = 0;
            for (int yy = y0; yy <= y1; yy++)
            {
                for (int x = 0; x < strip.Width; x++)
                {
                    int i = yy * strip.Width + x;
                    float l = lum[i];
                    if (l > median + InkContrast && l > InkFloor) ink++;
                    else if (l <= median + 12f)
                    {
                        int c = strip.Rgb[i];
                        r += (c >> 16) & 255; g += (c >> 8) & 255; b += c & 255; bgCount++;
                    }
                }
            }
            if (bgCount > 0) bg = (int)(r / bgCount) << 16 | (int)(g / bgCount) << 8 | (int)(b / bgCount);
            return ink >= MinInkPixels;
        }
    }
}
