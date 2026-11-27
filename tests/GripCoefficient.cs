using System;
using RelativePlus.Telemetry;

// Pins the grip model's shape. There is no ground truth to test against - iRacing
// publishes no grip value - so these check the properties the number has to have to be
// worth showing, rather than exact outputs:
//
//   - ideal conditions read exactly 100, so the top of the scale means something
//   - the normal racing window is FLAT at 100, so a reading below it is always a signal
//   - degradation is monotonic in each input, so the number never moves the wrong way
//   - wetness dominates, and caps the result whatever else is favourable
//   - it stays inside 0-100 for every input, including junk
internal static class GripCoefficientTests
{
    private const double Headwind = 0.0;
    private const double Crosswind = Math.PI / 2;
    private const double Tailwind = Math.PI;

    private const int Dry = 1;
    private const int MostlyDry = 2;
    private const int VeryLightlyWet = 3;
    private const int LightlyWet = 4;
    private const int ModeratelyWet = 5;
    private const int VeryWet = 6;
    private const int ExtremelyWet = 7;

    private static int _failed;

    /// <summary>A dry, temperate, calm track: the definition of 100%.</summary>
    private static double Ideal(double trackTemp = 28, double airTemp = 20,
                                double humidity = 0.45, double wind = 0.0,
                                double windDir = Headwind, int wetness = Dry,
                                double precip = 0.0)
    {
        return GripModel.Evaluate(trackTemp, airTemp, humidity, wind, windDir, wetness, precip);
    }

    private static void Check(string what, bool ok, string detail)
    {
        if (ok)
        {
            Console.WriteLine(string.Format("  ok    {0,-44} {1}", what, detail));
        }
        else
        {
            _failed++;
            Console.WriteLine(string.Format("  FAIL  {0,-44} {1}", what, detail));
        }
    }

    private static void CheckNear(string what, double actual, double expected, double tol)
    {
        Check(what, Math.Abs(actual - expected) <= tol,
              string.Format("{0:0.0}  expected {1:0.0}", actual, expected));
    }

    private static void CheckRange(string what, double actual, double lo, double hi)
    {
        Check(what, actual >= lo && actual <= hi,
              string.Format("{0:0.0}  want {1:0}-{2:0}", actual, lo, hi));
    }

    private static void IdealIsExactlyFull()
    {
        Console.WriteLine("\n-- ideal conditions read 100 --");
        CheckNear("dry, 28C, calm", Ideal(), 100.0, 1e-9);
        CheckNear("dry, 22C (low edge of window)", Ideal(trackTemp: 22), 100.0, 1e-9);
        CheckNear("dry, 34C (high edge of window)", Ideal(trackTemp: 34), 100.0, 1e-9);
    }

    private static void NormalWindowStaysFlat()
    {
        Console.WriteLine("\n-- the normal racing window is flat, not merely high --");

        // The brief: only genuine excess should read as degraded. An ordinary session
        // anywhere in the window must not drift below full.
        for (double t = 22; t <= 34; t += 2)
            CheckNear(string.Format("track {0:0}C reads full", t), Ideal(trackTemp: t), 100.0, 1e-9);

        // A breeze is not a degradation, whatever direction it comes from.
        CheckNear("light crosswind (2 m/s)", Ideal(wind: 2.0, windDir: Crosswind), 100.0, 1e-9);

        // Ordinary humidity over a warm track is nothing.
        CheckNear("humidity 60% over a warm track", Ideal(humidity: 0.60), 100.0, 1e-9);
        CheckNear("humidity 95% over a warm track", Ideal(humidity: 0.95), 100.0, 1e-9);

        // A headwind adds downforce; it must never score as damage, nor above ideal.
        CheckNear("strong headwind", Ideal(wind: 15.0, windDir: Headwind), 100.0, 1e-9);
    }

    private static void ExcessDegrades()
    {
        Console.WriteLine("\n-- only excess degrades, and mildly at first --");

        // Just outside the window is a nudge, not an alarm.
        CheckRange("track 18C (slightly cold)", Ideal(trackTemp: 18), 97, 100);
        CheckRange("track 38C (slightly hot)", Ideal(trackTemp: 38), 97, 100);

        // Genuine extremes bite.
        CheckRange("track 5C (freezing)", Ideal(trackTemp: 5), 62, 80);
        CheckRange("track 55C (baking)", Ideal(trackTemp: 55), 55, 75);

        // A gale unsettles the car without halving its grip.
        CheckRange("strong crosswind (17 m/s)", Ideal(wind: 17.0, windDir: Crosswind), 78, 90);
    }

    private static void WetnessDominates()
    {
        Console.WriteLine("\n-- wetness dominates and caps the result --");

        CheckRange("mostly dry", Ideal(wetness: MostlyDry), 90, 96);
        CheckRange("lightly wet", Ideal(wetness: LightlyWet), 60, 70);
        CheckRange("very wet", Ideal(wetness: VeryWet), 18, 30);

        // The red-flag reading the feature exists to give.
        CheckRange("extremely wet", Ideal(wetness: ExtremelyWet), 0, 15);

        // Perfect everything else must not rescue a soaked track.
        double soakedButPleasant = GripModel.Evaluate(28, 20, 0.45, 0, Headwind, ExtremelyWet, 0);
        Check("ideal temp cannot rescue a soaked track", soakedButPleasant <= 15,
              string.Format("{0:0.0}", soakedButPleasant));

        // Falling rain is worse than the same standing water alone.
        double damp = Ideal(wetness: LightlyWet, precip: 0.0);
        double dampAndRaining = Ideal(wetness: LightlyWet, precip: 1.0);
        Check("rain on top of standing water is worse", dampAndRaining < damp,
              string.Format("{0:0.0} -> {1:0.0}", damp, dampAndRaining));
    }

    private static void MonotonicInEveryInput()
    {
        Console.WriteLine("\n-- each input moves the number one way only --");

        // Wetness: strictly worse at every stage.
        int[] stages = { Dry, MostlyDry, VeryLightlyWet, LightlyWet, ModeratelyWet, VeryWet, ExtremelyWet };
        bool falling = true;
        string trail = "";
        double prev = double.MaxValue;
        foreach (int w in stages)
        {
            double g = Ideal(wetness: w);
            trail += string.Format("{0:0} ", g);
            if (g >= prev) falling = false;
            prev = g;
        }
        Check("wetness stages fall strictly", falling, trail.Trim());

        // Cold: colder is never better.
        falling = true; prev = double.MaxValue; trail = "";
        for (double t = 22; t >= 0; t -= 2)
        {
            double g = Ideal(trackTemp: Math.Max(t, 0.1));
            trail += string.Format("{0:0} ", g);
            if (g > prev + 1e-9) falling = false;
            prev = g;
        }
        Check("colder never scores higher", falling, trail.Trim());

        // Heat: hotter is never better.
        falling = true; prev = double.MaxValue; trail = "";
        for (double t = 34; t <= 60; t += 3)
        {
            double g = Ideal(trackTemp: t);
            trail += string.Format("{0:0} ", g);
            if (g > prev + 1e-9) falling = false;
            prev = g;
        }
        Check("hotter never scores higher", falling, trail.Trim());

        // Wind direction: a crosswind is worse than a headwind of the same speed, and a
        // tailwind worse than a headwind.
        double head = Ideal(wind: 12, windDir: Headwind);
        double cross = Ideal(wind: 12, windDir: Crosswind);
        double tail = Ideal(wind: 12, windDir: Tailwind);
        Check("crosswind worse than headwind", cross < head,
              string.Format("head {0:0.0} vs cross {1:0.0}", head, cross));
        Check("tailwind worse than headwind", tail < head,
              string.Format("head {0:0.0} vs tail {1:0.0}", head, tail));
    }

    private static void CompoundsAndClamps()
    {
        Console.WriteLine("\n-- compounding and bounds --");

        // Two problems are worse than either alone.
        double coldOnly = Ideal(trackTemp: 8);
        double wetOnly = Ideal(wetness: ModeratelyWet);
        double both = Ideal(trackTemp: 8, wetness: ModeratelyWet);
        Check("cold + wet worse than either alone", both < coldOnly && both < wetOnly,
              string.Format("cold {0:0.0}, wet {1:0.0}, both {2:0.0}", coldOnly, wetOnly, both));

        // The worst case the sim can report is a red flag, and still in range.
        double worst = GripModel.Evaluate(2, 1, 1.0, 30, Crosswind, ExtremelyWet, 1.0);
        CheckRange("worst case stays in range", worst, 0, 5);

        // Junk must never escape the scale. A missing track temperature reads 0, which
        // is the SDK saying nothing rather than a frozen circuit.
        CheckRange("no data (all zero)", GripModel.Evaluate(0, 0, 0, 0, 0, 0, 0), 0, 100);
        CheckRange("negative temps", GripModel.Evaluate(-40, -40, 0, 0, 0, Dry, 0), 0, 100);
        CheckRange("absurd wind", GripModel.Evaluate(28, 20, 0.5, 500, Crosswind, Dry, 0), 0, 100);
        CheckRange("out-of-range wetness", GripModel.Evaluate(28, 20, 0.5, 0, 0, 99, 0), 0, 100);
        CheckRange("out-of-range humidity", GripModel.Evaluate(28, 20, 5.0, 0, 0, Dry, 0), 0, 100);
    }

    private static void RealWorldSanity()
    {
        Console.WriteLine("\n-- sanity against documented real sessions --");

        // Not calibration - there is no dataset to calibrate against - but a check that
        // reported real conditions land somewhere a driver would recognise.

        // Le Mans 2024 race day: cloudy, cool, dry. A good day, if not a perfect one.
        CheckRange("Le Mans 2024 (17C air, ~20C track, dry)",
                   GripModel.Evaluate(20, 17, 0.70, 3, Crosswind, Dry, 0), 92, 100);

        // Le Mans 2019 practice: sunny, track to 38C. Warm but perfectly raceable.
        CheckRange("Le Mans 2019 (38C track, sunny)",
                   GripModel.Evaluate(38, 26, 0.40, 3, Headwind, Dry, 0), 95, 100);

        // A wet session should be unmistakably a warning, not a mild note.
        CheckRange("wet race (moderately wet, cool)",
                   GripModel.Evaluate(15, 12, 0.95, 6, Crosswind, ModeratelyWet, 0.4), 20, 40);
    }

    private static int Main()
    {
        Console.WriteLine("GripModel");

        IdealIsExactlyFull();
        NormalWindowStaysFlat();
        ExcessDegrades();
        WetnessDominates();
        MonotonicInEveryInput();
        CompoundsAndClamps();
        RealWorldSanity();

        Console.WriteLine();
        if (_failed > 0)
        {
            Console.WriteLine(string.Format("{0} CHECK(S) FAILED", _failed));
            return 1;
        }
        Console.WriteLine("all checks passed");
        return 0;
    }
}
