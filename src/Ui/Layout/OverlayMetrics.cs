namespace RelativePlus.Ui.Layout
{
    /// <summary>
    /// Where every element of the overlay sits, in pixels within the window.
    ///
    /// A plain value: <see cref="LayoutCalculator"/> produces one from the config and
    /// the window size, and the window holds it. Row pitch is re-measured from the
    /// screen while the overlay runs, so the window updates its own copy rather than
    /// asking for a fresh calculation.
    /// </summary>
    internal struct OverlayMetrics
    {
        /// <summary>Vertical distance between driver rows.</summary>
        public double RowPitch;

        /// <summary>Centre of the player's own row.</summary>
        public double SelfRowY;

        /// <summary>Rows drawn above and below the player's row.</summary>
        public int RowsEachSide;

        /// <summary>Vertical bounds of the driver rows: below the title, above the footer.</summary>
        public double BandTop;
        public double BandBottom;

        public double CarIconX, CarIconW;
        public double PitX, PitW;
        public double ExtraX, ExtraW;
        public double LastX, LastW;
        public double IrX, IrW;
    }
}
