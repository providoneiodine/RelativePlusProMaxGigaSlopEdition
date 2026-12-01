using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace RelativePlus.Ui
{
    /// <summary>
    /// A near-invisible full-desktop window that takes one click on the black box. The
    /// point is read from the cursor in physical pixels, so it is right at any DPI.
    /// </summary>
    internal sealed class PointPicker : Window
    {
        [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
        [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
        private const int SmXVirtualScreen = 76, SmYVirtualScreen = 77;
        private const int SmCxVirtualScreen = 78, SmCyVirtualScreen = 79;

        private readonly Border _hint = new Border();

        /// <summary>The clicked point in screen pixels, or null if cancelled.</summary>
        public Point? Result { get; private set; }

        /// <summary>The virtual desktop, in pixels, for bounding the capture.</summary>
        public static Int32Rect VirtualScreen()
        {
            return new Int32Rect(GetSystemMetrics(SmXVirtualScreen), GetSystemMetrics(SmYVirtualScreen),
                                 GetSystemMetrics(SmCxVirtualScreen), GetSystemMetrics(SmCyVirtualScreen));
        }

        public PointPicker()
        {
            WindowStyle = WindowStyle.None;
            UiFont.Apply(this);
            AllowsTransparency = true;
            // A fully transparent window lets clicks fall through to the sim.
            Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));
            Topmost = true;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;
            Cursor = Cursors.Cross;

            var vs = VirtualScreen();
            Left = vs.X; Top = vs.Y; Width = vs.Width; Height = vs.Height;

            _hint.Background = new SolidColorBrush(Color.FromArgb(235, 250, 200, 60));
            _hint.Padding = new Thickness(12, 6, 12, 6);
            _hint.HorizontalAlignment = HorizontalAlignment.Center;
            _hint.VerticalAlignment = VerticalAlignment.Top;
            _hint.Margin = new Thickness(0, 40, 0, 0);
            _hint.IsHitTestVisible = false;
            _hint.Child = new TextBlock
            {
                Text = "Click anywhere on the RELATIVE box   -   Esc to cancel",
                Foreground = Brushes.Black,
                FontFamily = UiFont.Family,
                FontSize = 14,
                FontWeight = FontWeights.SemiBold
            };
            var grid = new Grid();
            grid.Children.Add(_hint);
            Content = grid;

            Loaded += (s, e) => Activate();
            MouseLeftButtonUp += (s, e) =>
            {
                POINT p;
                if (GetCursorPos(out p)) Result = new Point(p.X, p.Y);
                Close();
            };
            KeyDown += (s, e) => { if (e.Key == Key.Escape) { Result = null; Close(); } };
        }
    }
}
