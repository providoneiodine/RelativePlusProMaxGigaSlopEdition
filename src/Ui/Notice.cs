using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace RelativePlus.Ui
{
    /// <summary>A one-line message box in Allo, in place of the system MessageBox, which always uses the Windows font.</summary>
    internal static class Notice
    {
        public static void Show(string message)
        {
            var ok = new Button
            {
                Content = "OK",
                IsDefault = true,
                IsCancel = true,
                MinWidth = 72,
                Padding = new Thickness(10, 3, 10, 3),
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 14, 0, 0)
            };
            var body = new StackPanel { Margin = new Thickness(18, 16, 18, 14) };
            body.Children.Add(new TextBlock { Text = message, FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(238, 238, 245)) });
            body.Children.Add(ok);

            var w = new Window
            {
                Title = "RelativePlus",
                Content = body,
                SizeToContent = SizeToContent.WidthAndHeight,
                ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Background = new SolidColorBrush(Color.FromRgb(24, 24, 30)),
                Topmost = true
            };
            UiFont.Apply(w);
            ok.Click += delegate { w.Close(); };
            w.ShowDialog();
        }
    }
}
