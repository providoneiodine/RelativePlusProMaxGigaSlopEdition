using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace RelativePlus.Ui
{
    /// <summary>
    /// The edit-mode readout, in its own window just above the overlay. The text runs
    /// about as wide as the box itself, so no spot inside the overlay avoids covering
    /// the rows you need to see to judge a snap, and the overlay is sized too tight to
    /// leave a margin. Above the box it can never overlap.
    /// </summary>
    internal sealed class HintWindow : Window
    {
        /// <summary>Gap between the bottom of this window and the top of the box.</summary>
        private const double Gap = 4;

        private readonly Border _border = new Border();
        private readonly TextBlock _text = new TextBlock();

        public HintWindow()
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;
            SnapsToDevicePixels = true;
            UseLayoutRounding = true;

            _border.Background = new SolidColorBrush(Color.FromArgb(230, 250, 200, 60));
            _border.Padding = new Thickness(6, 2, 6, 2);
            _text.Foreground = Brushes.Black;
            _text.FontFamily = UiFont.Family;
            _text.FontSize = 10;
            _text.FontWeight = FontWeights.SemiBold;
            _border.Child = _text;
            Content = _border;
            UiFont.UseTabularFigures(this);

            // The hint never takes the mouse or the focus; it is a readout only.
            SourceInitialized += (s, e) => NativeWindow.SetClickThrough(this, true);
        }

        /// <summary>Updates the text and parks the window just above the given box rect.</summary>
        public void ShowAbove(string text, double boxLeft, double boxTop, double boxWidth)
        {
            _text.Text = text;

            _border.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Size desired = _border.DesiredSize;

            Width = desired.Width;
            Height = desired.Height;
            Left = boxLeft;
            Top = boxTop - desired.Height - Gap;

            if (!IsVisible) Show();
        }

        public void HideHint()
        {
            if (IsVisible) Hide();
        }
    }
}
