using System;
using System.Collections.Generic;
using System.Globalization;
using RelativePlus.Configuration;

namespace RelativePlus.Ui
{
    /// <summary>
    /// The set of values edit mode can tune. Tab picks one, then , and . step it.
    /// </summary>
    internal sealed class EditParameter
    {
        /// <summary>Label shown in the hint bar.</summary>
        public string Name;

        /// <summary>Reads the current value, for display and for stepping.</summary>
        public Func<OverlayConfig, double> Get;

        /// <summary>Writes a new value back, after clamping.</summary>
        public Action<OverlayConfig, double> Set;

        /// <summary>Amount one press moves the value.</summary>
        public double Step;

        /// <summary>Inclusive bounds. A value outside them is clamped, not rejected.</summary>
        public double Min = double.NegativeInfinity;
        public double Max = double.PositiveInfinity;

        /// <summary>Format string for the hint bar readout.</summary>
        public string Format = "0.000";

        /// <summary>
        /// True when the value only makes sense whole, so the readout drops its decimals
        /// and the step is forced to at least one.
        /// </summary>
        public bool Integral;

        public double Read(OverlayConfig cfg) { return Get(cfg); }

        /// <summary>Moves the value by <paramref name="direction"/> steps, clamped.</summary>
        public void Nudge(OverlayConfig cfg, int direction)
        {
            double step = Integral ? Math.Max(1, Step) : Step;
            double v = Get(cfg) + direction * step;
            if (Integral) v = Math.Round(v);
            Set(cfg, Math.Max(Min, Math.Min(Max, v)));
        }

        public string Display(OverlayConfig cfg)
        {
            return Get(cfg).ToString(Integral ? "0" : Format, CultureInfo.InvariantCulture);
        }
    }

    /// <summary>
    /// Builds the parameter list for the active layout mode. Derived and absolute
    /// layouts expose different values, so each gets its own list rather than one list
    /// carrying entries that quietly do nothing.
    /// </summary>
    internal static class EditParameters
    {
        public static List<EditParameter> For(OverlayConfig cfg)
        {
            return cfg.DeriveLayout ? Derived() : Absolute();
        }

        private static List<EditParameter> Derived()
        {
            return new List<EditParameter>
            {
                // Vertical grid. Alignment measures rows and bands; these are manual
                // touch-ups only.
                new EditParameter
                {
                    Name = "row trim",
                    Get = c => c.RowOffsetTrim,
                    Set = (c, v) => c.RowOffsetTrim = v,
                    Step = 0.5, Min = -40, Max = 40, Format = "0.#"
                },
                new EditParameter
                {
                    Name = "title band",
                    Get = c => c.TitleFrac,
                    Set = (c, v) => c.TitleFrac = v,
                    Step = 0.002, Min = 0, Max = 0.4
                },
                new EditParameter
                {
                    Name = "footer band",
                    Get = c => c.FooterFrac,
                    Set = (c, v) => c.FooterFrac = v,
                    Step = 0.002, Min = 0, Max = 0.4
                },
                // Columns, each a left/right pair. Slide entries move both edges
                // together; width entries move only the right one.
                Slide("icon x", c => c.CarIconLeftFrac, (c, v) => c.CarIconLeftFrac = v,
                                c => c.CarIconRightFrac, (c, v) => c.CarIconRightFrac = v),
                Width("icon w", c => c.CarIconLeftFrac,
                                c => c.CarIconRightFrac, (c, v) => c.CarIconRightFrac = v),

                Slide("lap time x", c => c.PitLeftFrac, (c, v) => c.PitLeftFrac = v,
                                    c => c.LastRightFrac, (c, v) => c.LastRightFrac = v),
                Width("lap time w", c => c.PitLeftFrac,
                                    c => c.LastRightFrac, (c, v) => c.LastRightFrac = v),

                Slide("pit state x", c => c.PitStateLeftFrac, (c, v) => c.PitStateLeftFrac = v,
                                     c => c.PitStateRightFrac, (c, v) => c.PitStateRightFrac = v),
                Width("pit state w", c => c.PitStateLeftFrac,
                                     c => c.PitStateRightFrac, (c, v) => c.PitStateRightFrac = v),

                Slide("stop clock x", c => c.PitClockLeftFrac, (c, v) => c.PitClockLeftFrac = v,
                                      c => c.PitClockRightFrac, (c, v) => c.PitClockRightFrac = v),
                Width("stop clock w", c => c.PitClockLeftFrac,
                                      c => c.PitClockRightFrac, (c, v) => c.PitClockRightFrac = v),

                // Shared by race story and the iRating predictor; whichever is switched
                // on draws here.
                Slide("story x", c => c.IRatingLeftFrac, (c, v) => c.IRatingLeftFrac = v,
                                 c => c.IRatingRightFrac, (c, v) => c.IRatingRightFrac = v),
                Width("story w", c => c.IRatingLeftFrac,
                                 c => c.IRatingRightFrac, (c, v) => c.IRatingRightFrac = v),

                // Presentation.
                new EditParameter
                {
                    Name = "font size",
                    Get = c => c.FontSize,
                    Set = (c, v) => c.FontSize = v,
                    Step = 1, Min = 8, Max = 28, Integral = true
                },
                new EditParameter
                {
                    Name = "info bar h",
                    Get = c => c.InfoBarHeight,
                    Set = (c, v) => c.InfoBarHeight = v,
                    Step = 1, Min = 0, Max = 120, Integral = true
                },
                new EditParameter
                {
                    Name = "opacity",
                    Get = c => c.Opacity,
                    Set = (c, v) => c.Opacity = v,
                    Step = 0.02, Min = 0.1, Max = 1.0, Format = "0.00"
                },
            };
        }

        private static List<EditParameter> Absolute()
        {
            return new List<EditParameter>
            {
                new EditParameter
                {
                    Name = "row pitch",
                    Get = c => c.RowPitch,
                    Set = (c, v) => c.RowPitch = v,
                    Step = 0.5, Min = 6, Max = 80, Format = "0.#"
                },
                new EditParameter
                {
                    Name = "self row y",
                    Get = c => c.FirstRowOffset,
                    Set = (c, v) => c.FirstRowOffset = v,
                    Step = 1, Min = -200, Max = 400, Format = "0.#"
                },
                new EditParameter
                {
                    Name = "pit width",
                    Get = c => c.PitWidth,
                    Set = (c, v) => c.PitWidth = v,
                    Step = 1, Min = 10, Max = 200, Integral = true
                },
                new EditParameter
                {
                    Name = "last width",
                    Get = c => c.LastWidth,
                    Set = (c, v) => c.LastWidth = v,
                    Step = 1, Min = 10, Max = 200, Integral = true
                },
                new EditParameter
                {
                    Name = "column gap",
                    Get = c => c.ColumnGap,
                    Set = (c, v) => c.ColumnGap = v,
                    Step = 1, Min = 0, Max = 60, Integral = true
                },
                new EditParameter
                {
                    Name = "font size",
                    Get = c => c.FontSize,
                    Set = (c, v) => c.FontSize = v,
                    Step = 1, Min = 8, Max = 28, Integral = true
                },
                new EditParameter
                {
                    Name = "opacity",
                    Get = c => c.Opacity,
                    Set = (c, v) => c.Opacity = v,
                    Step = 0.02, Min = 0.1, Max = 1.0, Format = "0.00"
                },
            };
        }

        /// <summary>
        /// A column's position. Both edges move together so the width is preserved, and
        /// the readout is the left edge - what you line up against the box.
        /// </summary>
        private static EditParameter Slide(string name,
                                           Func<OverlayConfig, double> getLeft,
                                           Action<OverlayConfig, double> setLeft,
                                           Func<OverlayConfig, double> getRight,
                                           Action<OverlayConfig, double> setRight)
        {
            return new EditParameter
            {
                Name = name,
                Get = getLeft,
                Set = (c, v) =>
                {
                    // Set() receives the clamped left edge, so the right follows by the
                    // same delta and the column keeps its width even at a bound.
                    double delta = v - getLeft(c);
                    setLeft(c, v);
                    setRight(c, getRight(c) + delta);
                },
                Step = 0.002, Min = 0, Max = 1
            };
        }

        /// <summary>
        /// A column's width, moving only the right edge. Floored just above the left edge,
        /// so a column can never invert or collapse to nothing.
        /// </summary>
        private static EditParameter Width(string name,
                                           Func<OverlayConfig, double> getLeft,
                                           Func<OverlayConfig, double> getRight,
                                           Action<OverlayConfig, double> setRight)
        {
            const double minSpan = 0.01;
            return new EditParameter
            {
                Name = name,
                Get = c => getRight(c) - getLeft(c),
                Set = (c, v) => setRight(c, getLeft(c) + Math.Max(minSpan, v)),
                Step = 0.002, Min = minSpan, Max = 1
            };
        }
    }
}
