using System.Windows;
using System.Windows.Controls;
using System.Windows.Shapes;

namespace RelativePlus.Ui.Rendering
{
    /// <summary>
    /// The visuals making up one driver row. Created once per row slot and reused every
    /// frame, so a redraw sets text and colour rather than rebuilding the tree.
    /// </summary>
    internal sealed class RowVisual
    {
        public TextBlock Pit;
        public TextBlock Last;
        public TextBlock Extra;  // stop clock
        public TextBlock Shared;  // race story or predicted iRating change
        public Image CarIcon;
        public Rectangle Faster;  // faster class closing from behind
        public Rectangle LastBacking;  // under LAST, only where the sim's name runs into it

        /// <summary>Collapses every part of the row. Nothing draws a partial row.</summary>
        public void Hide()
        {
            Pit.Visibility = Visibility.Collapsed;
            Last.Visibility = Visibility.Collapsed;
            Extra.Visibility = Visibility.Collapsed;
            Shared.Visibility = Visibility.Collapsed;
            CarIcon.Visibility = Visibility.Collapsed;
            Faster.Visibility = Visibility.Collapsed;
            if (LastBacking != null) LastBacking.Visibility = Visibility.Collapsed;
        }
    }
}
