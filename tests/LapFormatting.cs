using System;
using System.Collections.Generic;
using RelativePlus.Telemetry;
using RelativePlus.Tests;

// Pins LapFormat and RaceDistance - everything that turns a number into the text on
// screen, plus the timed-race lap estimate.
//
// These matter more than they look. A lap time rendered wrongly is not obviously wrong
// on a moving overlay: "20.17" for a 3:20 lap reads as the fastest car on track, and
// nothing about it looks like a bug.
internal static class LapFormattingTests
{
    private static void FullTimes()
    {
        Check.Section("full lap times");

        Check.Equal("sub-minute lap", LapFormat.Full(45.32f), "0:45.32");
        Check.Equal("ordinary lap", LapFormat.Full(123.65f), "2:03.65");
        Check.Equal("exactly on a minute", LapFormat.Full(120f), "2:00.00");
        Check.Equal("Nordschleife-length lap", LapFormat.Full(487.91f), "8:07.91");

        // Blank rather than a zero, so an empty column stays empty.
        Check.Equal("no lap set", LapFormat.Full(-1f), "");
        Check.Equal("zero is not a lap", LapFormat.Full(0f), "");

        // The seconds part is always two digits, or 2:03 would render "2:3.65".
        Check.Equal("seconds are zero-padded", LapFormat.Full(123.04f), "2:03.04");

        // Rounding must carry into the minute rather than print 60 seconds.
        Check.Equal("rounds up into the minute", LapFormat.Full(119.996f), "2:00.00");
    }

    private static void SubMinuteTimes()
    {
        Check.Section("sub-minute lap times");

        Check.Equal("sub-minute lap", LapFormat.SubMinute(45.32f), "45.32");
        Check.Equal("drops the minute", LapFormat.SubMinute(123.65f), "03.65");
        Check.Equal("no lap set", LapFormat.SubMinute(-1f), "");

        // The documented hazard: this is why show_minutes defaults to true. A 3:20 lap
        // renders "20.17" and reads as the fastest thing on screen. Compare handles the
        // ambiguity; SubMinute on its own genuinely does throw the minute away.
        Check.Equal("a 3:20 lap loses its minute", LapFormat.SubMinute(200.17f), "20.17");
        Check.Equal("never prints 60 seconds", LapFormat.SubMinute(59.996f), "00.00");
    }

    private static void CompareAgainstReference()
    {
        Check.Section("comparing against a reference lap");

        bool isDelta;

        // Same minute: a plain sub-minute reading is unambiguous.
        Check.Equal("same minute reads sub-minute",
                    LapFormat.Compare(123.65f, 122.10f, out isDelta), "03.65");
        Check.Equal("  and is not a delta", isDelta, false);

        // Either side of a minute boundary the sub-minute reading would invert the
        // ordering, so it falls back to a signed delta.
        Check.Equal("across a minute becomes a delta",
                    LapFormat.Compare(121.00f, 119.00f, out isDelta), "+2.00");
        Check.Equal("  and is marked as one", isDelta, true);

        Check.Equal("faster across a boundary is negative",
                    LapFormat.Compare(119.00f, 121.00f, out isDelta), "-2.00");

        // Beyond a minute apart the delta is noise; it is marked and left.
        Check.Equal("huge positive gap is capped",
                    LapFormat.Compare(200f, 100f, out isDelta), "+60+");
        Check.Equal("huge negative gap is capped",
                    LapFormat.Compare(100f, 200f, out isDelta), "-60+");

        // No reference (we have no lap yet): show the time, do not invent a comparison.
        Check.Equal("no reference falls back to the time",
                    LapFormat.Compare(123.65f, -1f, out isDelta), "03.65");
        Check.Equal("  and is not a delta", isDelta, false);

        Check.Equal("no lap at all is blank",
                    LapFormat.Compare(-1f, 100f, out isDelta), "");
    }

    private static void PitTimes()
    {
        Check.Section("pit stop times");

        Check.Equal("ordinary stop", LapFormat.PitTime(new RelativeRow { PitTime = 24.9 }), "24.9");
        Check.Equal("one decimal only", LapFormat.PitTime(new RelativeRow { PitTime = 12.64 }), "12.6");
        Check.Equal("never pitted is blank", LapFormat.PitTime(new RelativeRow { PitTime = -1 }), "");
        Check.Equal("null row is blank", LapFormat.PitTime(null), "");

        // A long stop - a repair, or a stop-and-hold - switches to m:ss so it does not
        // read as a plausible short one. "125.4" and "2:05" are very different readings.
        Check.Equal("long stop becomes m:ss", LapFormat.PitTime(new RelativeRow { PitTime = 125.4 }), "2:05");
        Check.Equal("exactly a minute", LapFormat.PitTime(new RelativeRow { PitTime = 60.0 }), "1:00");
        Check.Equal("just under a minute stays seconds",
                    LapFormat.PitTime(new RelativeRow { PitTime = 59.9 }), "59.9");
        Check.Equal("seconds are padded in m:ss",
                    LapFormat.PitTime(new RelativeRow { PitTime = 63.0 }), "1:03");
        Check.Equal("rounds up to a minute",
                    LapFormat.PitTime(new RelativeRow { PitTime = 59.96 }), "1:00");
        Check.Equal("m:ss never prints 60",
                    LapFormat.PitTime(new RelativeRow { PitTime = 119.7 }), "2:00");
    }

    private static void TyreAge()
    {
        Check.Section("tyre age");

        Check.Equal("fresh set", LapFormat.Tyres(new RelativeRow { TyreAge = 0 }), "L0");
        Check.Equal("worn set", LapFormat.Tyres(new RelativeRow { TyreAge = 12 }), "L12");

        // The age of a starting set is not knowable, so it is blank rather than L0 -
        // which would claim they had just fitted new tyres.
        Check.Equal("never pitted is blank", LapFormat.Tyres(new RelativeRow { TyreAge = -1 }), "");
        Check.Equal("null row is blank", LapFormat.Tyres(null), "");
    }

    private static RelativeRow Car(float lastLap, bool onPitRoad = false)
    {
        return new RelativeRow { LastLap = lastLap, OnPitRoad = onPitRoad };
    }

    private static void RacePaceFromTheField()
    {
        Check.Section("race pace comes from the field");

        // The median, so one flying lap or one crawl does not move it.
        var field = new List<RelativeRow>
        {
            Car(92.0f), Car(90.0f), Car(91.0f), Car(93.0f), Car(89.0f)
        };
        Check.Near("median of the field", RaceDistance.Pace(field), 91.0, 1e-4);

        // An outlier at either end must not drag it.
        var withOutliers = new List<RelativeRow>
        {
            Car(91.0f), Car(90.0f), Car(91.5f), Car(300.0f), Car(45.0f)
        };
        Check.Near("outliers do not move the median",
                   RaceDistance.Pace(withOutliers), 91.0, 1e-4);

        // Cars in the pits have a last lap that includes the pit entry: not race pace.
        var withPitters = new List<RelativeRow>
        {
            Car(91.0f), Car(91.0f), Car(140.0f, onPitRoad: true), Car(145.0f, onPitRoad: true)
        };
        Check.Near("cars in the pits are excluded",
                   RaceDistance.Pace(withPitters), 91.0, 1e-4);

        // Nobody has run: refuse rather than guess.
        Check.Near("no laps yet gives no pace",
                   RaceDistance.Pace(new List<RelativeRow> { Car(-1f), Car(-1f) }), -1, 1e-9);
        Check.Near("empty field gives no pace",
                   RaceDistance.Pace(new List<RelativeRow>()), -1, 1e-9);
        Check.Near("null field gives no pace", RaceDistance.Pace(null), -1, 1e-9);

        // Multiclass: only our own class sets the pace.
        var multi = new List<RelativeRow>
        {
            new RelativeRow { LastLap = 100f, CarClassId = 2, IsSelf = true },
            new RelativeRow { LastLap = 101f, CarClassId = 2 },
            new RelativeRow { LastLap = 90f, CarClassId = 1 },
            new RelativeRow { LastLap = 89f, CarClassId = 1 },
            new RelativeRow { LastLap = 91f, CarClassId = 1 },
        };
        Check.Near("pace is our class only", RaceDistance.Pace(multi), 101.0, 1e-4);
    }

    private static void LapsRemainingEstimate()
    {
        Check.Section("laps remaining in a timed race");

        // The bug this was written for. A four-hour Nordschleife race, laps around
        // 8 minutes: about 30 laps, not 122 and not 160.
        Check.Equal("4h at Nordschleife pace",
                    RaceDistance.LapsRemaining(4 * 3600, 480f), 30);

        // A sprint at a short track.
        Check.Equal("20 min at 90s pace", RaceDistance.LapsRemaining(20 * 60, 90f), 14);

        // The lap in progress still has to be finished, so a part lap rounds up.
        Check.Equal("part laps round up", RaceDistance.LapsRemaining(100, 90f), 2);
        Check.Equal("an exact multiple does not gain a lap",
                    RaceDistance.LapsRemaining(180, 90f), 2);

        // No pace: no estimate. This is the guard that stopped the 122-lap reading -
        // previously a default lap time was used and the wrong answer shown confidently.
        Check.Equal("no pace gives no estimate", RaceDistance.LapsRemaining(4 * 3600, -1f), -1);
        Check.Equal("zero pace gives no estimate", RaceDistance.LapsRemaining(4 * 3600, 0f), -1);

        // No clock either.
        Check.Equal("no time remaining", RaceDistance.LapsRemaining(-1, 90f), -1);
        Check.Equal("zero time remaining", RaceDistance.LapsRemaining(0, 90f), -1);

        // SessionTimeRemain reads a sentinel in an untimed session; it must not become
        // a lap count in the millions.
        Check.Equal("absurd clock is rejected",
                    RaceDistance.LapsRemaining(9.0e9, 90f), -1);
    }

    private static void EstimateFallsWithTheClock()
    {
        Check.Section("the estimate falls as the race runs");

        // The old estimator used the driver's BEST lap, which keeps improving. The count
        // could therefore rise while the clock fell. At a fixed pace it must only ever
        // fall.
        int previous = int.MaxValue;
        bool falling = true;
        string trail = "";
        for (double remain = 4 * 3600; remain > 0; remain -= 20 * 60)
        {
            int laps = RaceDistance.LapsRemaining(remain, 480f);
            trail += laps + " ";
            if (laps > previous) falling = false;
            previous = laps;
        }
        Check.True("count only ever falls", falling, trail.Trim());
    }

    private static int Main()
    {
        Console.WriteLine("LapFormat / RaceDistance");

        FullTimes();
        SubMinuteTimes();
        CompareAgainstReference();
        PitTimes();
        TyreAge();
        RacePaceFromTheField();
        LapsRemainingEstimate();
        EstimateFallsWithTheClock();

        return Check.Report("LapFormatting");
    }
}
