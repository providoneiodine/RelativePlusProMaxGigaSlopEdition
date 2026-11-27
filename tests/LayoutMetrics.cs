using System;
using RelativePlus.Configuration;
using RelativePlus.Ui.Layout;

// Pins LayoutCalculator against values computed by hand from the config, so the
// derived layout cannot drift silently. Nothing else covers this: the numbers only
// show up as columns landing in the wrong place over a running sim.
//
// Every expectation below is worked out from the config independently of the
// implementation - a fraction times the box size - rather than copied from a run.
internal static class LayoutMetricsTests
{
    private const double Tol = 1e-9;

    /// <summary>Never read or written: these tests only compute from the defaults.</summary>
    private const string Unused = "layout-metrics-tests.cfg";

    private static int _failed;

    private static void Check(string what, double actual, double expected)
    {
        if (Math.Abs(actual - expected) <= Tol)
        {
            Console.WriteLine(string.Format("  ok    {0,-18} {1,10:0.0000}", what, actual));
        }
        else
        {
            _failed++;
            Console.WriteLine(string.Format("  FAIL  {0,-18} {1,10:0.0000}  expected {2:0.0000}",
                                            what, actual, expected));
        }
    }

    private static void CheckInt(string what, int actual, int expected)
    {
        if (actual == expected)
        {
            Console.WriteLine(string.Format("  ok    {0,-18} {1,10}", what, actual));
        }
        else
        {
            _failed++;
            Console.WriteLine(string.Format("  FAIL  {0,-18} {1,10}  expected {2}",
                                            what, actual, expected));
        }
    }

    private static int Main()
    {
        DerivedLayout();
        AbsoluteLayout();
        DegenerateSize();
        OddRowCount();

        Console.WriteLine();
        if (_failed > 0)
        {
            Console.WriteLine(_failed + " CHECK(S) FAILED");
            return 1;
        }
        Console.WriteLine("layout metrics OK");
        return 0;
    }

    /// <summary>
    /// The shipped defaults on a 600x400 box. Fractions are multiplied out by hand.
    /// </summary>
    private static void DerivedLayout()
    {
        Console.WriteLine("== derived layout, 600x400, shipped defaults ==");
        var cfg = new OverlayConfig(Unused);
        var m = LayoutCalculator.Compute(cfg, 600, 400);

        // Title 0.02 and footer 0.02 of 400 leave the rows between 8 and 392.
        double top = 400 * 0.02;            // 8
        double bottom = 400 * (1.0 - 0.02); // 392
        double band = bottom - top;         // 384

        Check("BandTop", m.BandTop, top);
        Check("BandBottom", m.BandBottom, bottom);

        // 11 visible rows across the band.
        Check("RowPitch", m.RowPitch, band / 11.0);
        Check("SelfRowY", m.SelfRowY, top + band / 2.0);
        CheckInt("RowsEachSide", m.RowsEachSide, 5);

        // Columns are fractions of the 600px width.
        Check("CarIconX", m.CarIconX, 600 * 0.09);
        Check("CarIconW", m.CarIconW, 600 * (0.13 - 0.09));
        Check("LastX", m.LastX, 600 * 0.40);
        Check("LastW", m.LastW, 600 * (0.55 - 0.40));
        Check("PitX", m.PitX, 600 * 0.51);
        Check("PitW", m.PitW, 600 * (0.58 - 0.51));
        Check("ExtraX", m.ExtraX, 600 * 0.61);
        Check("ExtraW", m.ExtraW, 600 * (0.68 - 0.61));
        Check("IrX", m.IrX, 600 * 0.810);
        Check("IrW", m.IrW, 600 * (0.881 - 0.810));
        Console.WriteLine();
    }

    /// <summary>
    /// With DeriveLayout off the columns are stacked in fixed pixels instead.
    /// </summary>
    private static void AbsoluteLayout()
    {
        Console.WriteLine("== absolute layout ==");
        var cfg = new OverlayConfig(Unused);
        cfg.DeriveLayout = false;
        var m = LayoutCalculator.Compute(cfg, 600, 400);

        Check("RowPitch", m.RowPitch, cfg.RowPitch);
        Check("SelfRowY", m.SelfRowY, cfg.FirstRowOffset);
        CheckInt("RowsEachSide", m.RowsEachSide, cfg.RowsEachSide);
        Check("BandTop", m.BandTop, 0);
        Check("BandBottom", m.BandBottom, 400);

        // No icon column in the fixed-pixel layout.
        Check("CarIconW", m.CarIconW, 0);

        // PIT, then the clock, then LAST, then iRating - each a gap apart.
        double gap = cfg.ColumnGap;
        Check("PitX", m.PitX, 0);
        Check("PitW", m.PitW, cfg.PitWidth);
        Check("ExtraX", m.ExtraX, cfg.PitWidth + gap);
        Check("ExtraW", m.ExtraW, cfg.PitWidth);
        Check("LastX", m.LastX, cfg.PitWidth + gap + cfg.PitWidth + gap);
        Check("LastW", m.LastW, cfg.LastWidth);
        Check("IrX", m.IrX, cfg.PitWidth + gap + cfg.PitWidth + gap + cfg.LastWidth + gap);
        Check("IrW", m.IrW, cfg.PitWidth);
        Console.WriteLine();
    }

    /// <summary>
    /// A zero-sized window falls through to the absolute branch rather than dividing
    /// by a zero band, which is what happens before the frame has been measured.
    /// </summary>
    private static void DegenerateSize()
    {
        Console.WriteLine("== zero size falls back to absolute ==");
        var cfg = new OverlayConfig(Unused);
        var m = LayoutCalculator.Compute(cfg, 0, 0);

        Check("RowPitch", m.RowPitch, cfg.RowPitch);
        Check("SelfRowY", m.SelfRowY, cfg.FirstRowOffset);
        CheckInt("RowsEachSide", m.RowsEachSide, cfg.RowsEachSide);
        Console.WriteLine();
    }

    /// <summary>
    /// RowsEachSide is the half either side, so an even row count loses the remainder
    /// and a single row leaves none.
    /// </summary>
    private static void OddRowCount()
    {
        Console.WriteLine("== row count halving ==");
        var cfg = new OverlayConfig(Unused);

        cfg.VisibleRows = 7;
        CheckInt("rows 7", LayoutCalculator.Compute(cfg, 600, 400).RowsEachSide, 3);

        cfg.VisibleRows = 8;
        CheckInt("rows 8", LayoutCalculator.Compute(cfg, 600, 400).RowsEachSide, 3);

        cfg.VisibleRows = 1;
        CheckInt("rows 1", LayoutCalculator.Compute(cfg, 600, 400).RowsEachSide, 0);

        // Guarded, so a nonsense count still produces one row rather than dividing by zero.
        cfg.VisibleRows = 0;
        var m = LayoutCalculator.Compute(cfg, 600, 400);
        CheckInt("rows 0", m.RowsEachSide, 0);
        Check("rows 0 pitch", m.RowPitch, 400 * (1.0 - 0.02) - 400 * 0.02);
        Console.WriteLine();
    }
}
