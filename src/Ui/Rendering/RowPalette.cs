using System.Windows.Media;

namespace RelativePlus.Ui.Rendering
{
    /// <summary>
    /// The colours a driver row is drawn in. Frozen and shared: a fixed handful of
    /// brushes, drawn per row per column on every frame. Freezing also lets WPF skip
    /// change tracking.
    /// </summary>
    internal static class RowPalette
    {
        /// <summary>Live pit stop, and the player's own row.</summary>
        public static readonly Brush Amber = Frozen(250, 205, 60);

        /// <summary>Completed stop, fresh rubber, and a position gained.</summary>
        public static readonly Brush Green = Frozen(120, 230, 130);

        /// <summary>Lap faster than the reference, and a gain in the shared column.</summary>
        public static readonly Brush FastGreen = Frozen(90, 225, 110);

        /// <summary>Lap slower than the reference, and a position lost.</summary>
        public static readonly Brush Red = Frozen(240, 95, 95);

        /// <summary>No change either way.</summary>
        public static readonly Brush Level = Frozen(90, 190, 250);

        /// <summary>Lap with no reference to compare against.</summary>
        public static readonly Brush Plain = Frozen(200, 225, 225, 235);

        /// <summary>Worn rubber, and a stop past PitTimeVisibleLaps.</summary>
        public static readonly Brush Worn = Frozen(175, 205, 205, 215);
        public static readonly Brush Stale = Frozen(165, 200, 200, 210);

        /// <summary>Faster class closing from behind: blue flag blue.</summary>
        public static readonly Brush FasterClass = Frozen(60, 140, 255);

        /// <summary>Background lit for a moment when a figure changes.</summary>
        public static readonly Brush FlashGain = Frozen(90, 90, 225, 110);
        public static readonly Brush FlashLoss = Frozen(90, 240, 95, 95);

        /// <summary>Column headers.</summary>
        public static readonly Brush HeaderGrey = Frozen(150, 190, 190, 200);

        public static Brush Frozen(byte r, byte g, byte b)
        {
            return Frozen(255, r, g, b);
        }

        public static Brush Frozen(byte a, byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
            brush.Freeze();
            return brush;
        }
    }
}
