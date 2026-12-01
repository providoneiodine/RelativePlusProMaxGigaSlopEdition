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

        private static bool? _alloLoaded;

        /// <summary>False when the embedded Allo failed to load and WPF fell back to Segoe UI.</summary>
        public static bool AlloLoaded
        {
            get
            {
                if (_alloLoaded == null)
                {
                    GlyphTypeface g;
                    // Allo alone, without the Segoe UI fallback, so a failed load shows up here.
                    var alone = new FontFamily(new Uri("pack://application:,,,/"), "./assets/fonts/#Allo");
                    var tf = new Typeface(alone, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
                    bool ok = tf.TryGetGlyphTypeface(out g);
                    if (ok)
                    {
                        ok = false;
                        foreach (var name in g.FamilyNames.Values)
                            if (name.IndexOf("Allo", StringComparison.OrdinalIgnoreCase) >= 0) { ok = true; break; }
                    }
                    _alloLoaded = ok;
                }
                return _alloLoaded.Value;
            }
        }

        /// <summary>Makes Allo the inherited default under root, with tabular figures, so no text can fall back to the system font.</summary>
        public static void Apply(DependencyObject root)
        {
            TextElement.SetFontFamily(root, Family);
            UseTabularFigures(root);
        }

        /// <summary>Makes every figure under root the same width; the setting inherits down the tree.</summary>
        public static void UseTabularFigures(DependencyObject root)
        {
            Typography.SetNumeralAlignment(root, FontNumeralAlignment.Tabular);
        }
    }
}
