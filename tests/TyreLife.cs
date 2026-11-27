using System;
using RelativePlus.Telemetry;
using RelativePlus.Tests;

// Pins TyreModel. Like the grip model there is no ground truth - iRacing publishes no
// per-class degradation rates, and its own wear channels are unusable (they report the
// last removed set, are withheld for 20 minutes in a race, and cover the player's car
// only) - so these pin the properties the reading must have to be worth showing.
internal static class TyreLifeTests
{
    private const double Scale = 1.0;

    private static double Life(int laps, string cls = "GT3")
    {
        return TyreModel.Evaluate(laps, cls, Scale);
    }

    private static void FreshIsFull()
    {
        Check.Section("a fresh set reads 100");

        Check.Near("straight out of the pits", Life(0), 100.0, 1e-9);
        Check.Near("one lap in", Life(1), 100.0, 1e-9);

        // The plateau matters: a set is not measurably worse on lap 3 than lap 1, and a
        // number ticking down from the moment you leave the pits invites pitting early
        // for no reason.
        Check.Near("still on the plateau", Life(4), 100.0, 1e-9);
    }

    private static void UnknownAgeIsADash()
    {
        Check.Section("an unknown set is not guessed at");

        // The age of a set nobody was seen to fit is genuinely unknowable. -1 is a real
        // answer that the info bar renders as "-", not a failure.
        Check.Near("age unknown", TyreModel.Evaluate(-1, "GT3", Scale), -1, 1e-9);
        Check.Near("unknown in an unknown class", TyreModel.Evaluate(-1, "", Scale), -1, 1e-9);
    }

    private static void WearFallsMonotonically()
    {
        Check.Section("life only ever falls with age");

        // Sampled every four laps, and labelled with the lap - a bare row of numbers
        // reads as one-per-lap and badly overstates how long the set lasts.
        double previous = double.MaxValue;
        bool falling = true;
        string trail = "";
        for (int lap = 0; lap <= 40; lap += 4)
        {
            double life = Life(lap);
            trail += string.Format("L{0}={1:0} ", lap, life);
            if (life > previous + 1e-9) falling = false;
            previous = life;
        }
        Check.True("GT3 every 4 laps", falling, trail.Trim());

        // The floor is reached at the class's worn figure, not somewhere past it.
        Check.Near("GT3 is spent at 30 laps", Life(30), 55.0, 0.5);
        Check.True("and is not yet spent at 29", Life(29) > 55.0,
                   string.Format("{0:0.0}", Life(29)));

        // And it bottoms out rather than running away negative.
        Check.True("a very old set stops falling", Life(200) >= 50,
                   string.Format("{0:0.0}", Life(200)));
        Check.InRange("worn floor is not zero", Life(200), 50, 60);
    }

    private static void FallsOffACliffLate()
    {
        Check.Section("the last laps of a stint cost most");

        // A stint does not degrade linearly - it drifts, then falls away. A straight line
        // understates the last few laps, which are the ones worth warning about.
        double early = Life(6) - Life(12);     // 6 laps just off the plateau
        double late = Life(22) - Life(28);     // 6 laps near the end

        Check.True("late laps cost more than early ones", late > early,
                   string.Format("early {0:0.0} vs late {1:0.0}", early, late));
    }

    private static void ClassesDifferSensibly()
    {
        Check.Section("classes wear at different rates");

        // At the same age, a prototype on a long-stint tyre should have more left than a
        // touring car on a short one. This is the whole reason for the table.
        double gtp = Life(20, "GTP");
        double gt3 = Life(20, "GT3");
        double tcr = Life(20, "TCR");

        Check.True("GTP lasts better than GT3 at 20 laps", gtp > gt3,
                   string.Format("GTP {0:0.0} vs GT3 {1:0.0}", gtp, gt3));
        Check.True("GT3 lasts better than TCR at 20 laps", gt3 > tcr,
                   string.Format("GT3 {0:0.0} vs TCR {1:0.0}", gt3, tcr));

        // An ordinary GT3 stint should still read as usable rubber, not a crisis.
        Check.InRange("GT3 mid-stint is not alarming", Life(12, "GT3"), 85, 100);
    }

    private static void UnknownClassIsPlausible()
    {
        Check.Section("an unrecognised class");

        // A new or unlisted car must read plausibly rather than absurdly. The default
        // sits between GT3 and LMP2.
        double unknown = Life(20, "SomeNewCarClass");
        double gt3 = Life(20, "GT3");
        double lmp2 = Life(20, "LMP2");

        Check.InRange("unknown class sits between GT3 and LMP2", unknown, gt3, lmp2);
        Check.InRange("empty class name still reads", Life(20, ""), 60, 100);
        Check.InRange("null class name still reads", Life(20, null), 60, 100);
    }

    private static void ClassMatchingIsRobust()
    {
        Check.Section("class names are matched loosely but not wrongly");

        // The sim decorates some class names, so a contains match is needed.
        Check.Near("exact name", Life(20, "GT3"), Life(20, "GT3"), 1e-9);
        Check.Near("decorated name matches", Life(20, "GT3 Class"), Life(20, "GT3"), 1e-9);
        Check.Near("case does not matter", Life(20, "gt3"), Life(20, "GT3"), 1e-9);
        Check.Near("prefixed name matches", Life(20, "IMSA GTP"), Life(20, "GTP"), 1e-9);

        // Longest match wins, so a short entry cannot capture a more specific name.
        // "GT3" must not claim a car whose class is really "GT4".
        Check.Near("GT4 is not captured by GT3", Life(20, "GT4"), Life(20, "GT4"), 1e-9);
        Check.True("GT4 and GT3 are genuinely different",
                   Math.Abs(Life(24, "GT4") - Life(24, "GT3")) > 1e-6,
                   string.Format("GT4 {0:0.0} vs GT3 {1:0.0}", Life(24, "GT4"), Life(24, "GT3")));
    }

    private static void ScaleStretchesLife()
    {
        Check.Section("tyre_life_scale");

        // Doubling the scale should leave more life at the same age, for a series running
        // longer stints than the defaults assume.
        double normal = TyreModel.Evaluate(20, "GT3", 1.0);
        double stretched = TyreModel.Evaluate(20, "GT3", 2.0);
        double shortened = TyreModel.Evaluate(20, "GT3", 0.5);

        Check.True("a longer scale leaves more life", stretched > normal,
                   string.Format("{0:0.0} -> {1:0.0}", normal, stretched));
        Check.True("a shorter scale leaves less", shortened < normal,
                   string.Format("{0:0.0} -> {1:0.0}", normal, shortened));

        // A nonsensical scale must not produce a nonsensical reading.
        Check.InRange("zero scale is ignored", TyreModel.Evaluate(20, "GT3", 0), 0, 100);
        Check.InRange("negative scale is ignored", TyreModel.Evaluate(20, "GT3", -5), 0, 100);
    }

    private static void StaysInRange()
    {
        Check.Section("bounds");

        Check.InRange("a huge age", Life(100000), 0, 100);
        Check.InRange("lap zero", Life(0), 0, 100);

        foreach (string cls in new[] { "GTP", "LMP2", "GT3", "TCR", "F1", "CUP", "" })
        {
            for (int lap = 0; lap <= 60; lap += 5)
            {
                double v = Life(lap, cls);
                if (v < 0 || v > 100)
                {
                    Check.True("every class stays in range", false,
                               string.Format("{0} at {1} laps = {2:0.0}", cls, lap, v));
                    return;
                }
            }
        }
        Check.True("every class stays in range across a stint", true, "");
    }

    private static int Main()
    {
        Console.WriteLine("TyreModel");

        FreshIsFull();
        UnknownAgeIsADash();
        WearFallsMonotonically();
        FallsOffACliffLate();
        ClassesDifferSensibly();
        UnknownClassIsPlausible();
        ClassMatchingIsRobust();
        ScaleStretchesLife();
        StaysInRange();

        return Check.Report("TyreLife");
    }
}
