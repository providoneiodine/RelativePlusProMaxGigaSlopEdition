using System;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace RelativePlus.Ui
{
    /// <summary>
    /// The overlay's typeface: Allo, embedded as a resource, falling back to Segoe UI.
    /// Allo's figures are proportional by default, so windows switch them to tabular.
    /// </summary>
    internal static class UiFont
    {
        public static readonly FontFamily Family =
            new FontFamily(new Uri("pack://application:,,,/"), "./assets/fonts/#Allo, Segoe UI");

        /// <summary>Makes every figure under root the same width; the setting inherits down the tree.</summary>
        public static void UseTabularFigures(DependencyObject root)
        {
            Typography.SetNumeralAlignment(root, FontNumeralAlignment.Tabular);
        }
    }
}
