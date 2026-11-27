using System;
using RelativePlus.Telemetry;
using RelativePlus.Tests;

// Pins the fuel burn tracker and the live class order, both fed tick by tick the way
// TelemetryService feeds them. Neither is checkable live, where the truth is unknown too.
internal static class FuelAndOrderTests
{
    /// <summary>Drives one lap of ticks, burning evenly from start to end.</summary>
    private static float Lap(FuelTracker t, int lap, float fuel, float burn, bool pit)
    {
        for (int i = 0; i < 10; i++) t.Update(lap, fuel - burn * i / 10f, pit);
        return fuel - burn;
    }

    private static void BurnIsMedianOfCleanLaps()
    {
        Check.Section("Fuel burn");
        var t = new FuelTracker();
        float fuel = 60f;
        fuel = Lap(t, 0, fuel, 1.0f, false);   // partial first lap seen: no full lap yet
        Check.Equal("no burn before a complete lap", t.Samples, 0);
        fuel = Lap(t, 1, fuel, 2.0f, false);
        fuel = Lap(t, 2, fuel, 2.2f, false);
        fuel = Lap(t, 3, fuel, 9.0f, false);   // outlier
        t.Update(4, fuel, false);
        Check.Equal("three laps sampled", t.Samples, 3);
        Check.Near("median ignores the outlier", t.BurnPerLap, 2.2, 0.001);
    }

    private static void PitLapsAndRefuelsAreSkipped()
    {
        Check.Section("Dirty laps");
        var t = new FuelTracker();
        float fuel = 40f;
        fuel = Lap(t, 0, fuel, 1f, false);     // partial first lap
        fuel = Lap(t, 1, fuel, 2f, false);     // clean
        fuel = Lap(t, 2, fuel, 2f, true);      // through pit road
        t.Update(3, fuel, false);
        fuel = Lap(t, 3, fuel + 20f, 2f, false);  // refuelled mid-lap
        fuel = Lap(t, 4, fuel, 2f, false);     // clean
        t.Update(5, fuel, false);
        Check.Equal("only the two clean laps count", t.Samples, 2);
        Check.Near("burn from clean laps", t.BurnPerLap, 2.0, 0.001);

        var j = new FuelTracker();
        j.Update(5, 40f, false);
        j.Update(8, 30f, false);               // jump, not a lap
        Check.Equal("a lap jump is not a lap", j.Samples, 0);
    }

    private static void SaveToReach()
    {
        Check.Section("Save to reach");
        Check.Near("enough fuel needs no save", FuelTracker.SaveToReach(20f, 2f, 9.0), 0.0, 1e-6);
        // 20L over 11 laps is 1.818/lap, so 0.182 to save from 2.0.
        Check.Near("short by a lap", FuelTracker.SaveToReach(20f, 2f, 11.0), 2.0 - 20.0 / 11.0, 1e-5);
        Check.Near("unknown burn", FuelTracker.SaveToReach(20f, -1f, 11.0), -1.0, 1e-6);
    }

    private static void LiveOrderMovesMidLap()
    {
        Check.Section("Live order");
        var o = new LiveOrder();
        o.Update(1, 10, 3, 0.40f);
        o.Update(2, 10, 3, 0.50f);
        o.Update(3, 20, 3, 0.90f);             // other class
        Check.Equal("behind in class", o.ClassPosition(1), 2);
        o.Update(1, 10, 3, 0.55f);
        Check.Equal("passes mid-lap", o.ClassPosition(1), 1);
        Check.Equal("other class ignored", o.ClassPosition(3), 1);
        Check.Equal("unknown car", o.ClassPosition(9), 0);
    }

    private static void LineDesyncIsAbsorbed()
    {
        Check.Section("Line crossing");
        var o = new LiveOrder();
        o.Update(1, 10, 3, 0.99f);
        o.Update(2, 10, 3, 0.95f);
        // Car 2's lap ticks over before its fraction wraps: reads as 4.96 for a tick.
        o.Update(2, 10, 4, 0.96f);
        Check.Equal("lap tick before wrap", o.ClassPosition(1), 1);
        // Car 1's fraction wraps before its lap ticks: reads as 3.01 for a tick.
        o.Update(1, 10, 3, 0.01f);
        Check.Equal("wrap before lap tick", o.ClassPosition(1), 1);
        o.Update(1, 10, 4, 0.02f);
        o.Update(2, 10, 3, 0.99f);
        Check.Equal("settles after the line", o.ClassPosition(1), 1);
    }

    private static void TowedCarKeepsItsPlace()
    {
        Check.Section("Out of the world");
        var o = new LiveOrder();
        o.Update(1, 10, 5, 0.50f);
        o.Update(2, 10, 5, 0.30f);
        o.Update(1, 10, 5, -1f);               // towing
        Check.Equal("car behind gains nothing", o.ClassPosition(2), 2);
    }

    private static int Main()
    {
        Console.WriteLine("FuelTracker / LiveOrder");
        BurnIsMedianOfCleanLaps();
        PitLapsAndRefuelsAreSkipped();
        SaveToReach();
        LiveOrderMovesMidLap();
        LineDesyncIsAbsorbed();
        TowedCarKeepsItsPlace();
        return Check.Report("FuelAndOrder");
    }
}
