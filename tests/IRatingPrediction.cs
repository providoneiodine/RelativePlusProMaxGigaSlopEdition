using System;
using System.Collections.Generic;
using RelativePlus.Telemetry;
using RelativePlus.Tests;

// Pins IRatingPredictor. It reconstructs a formula iRacing does not publish, so there is
// no correct answer to test against - only the properties any such model must have. If
// one of these breaks, the column is showing confident nonsense, which is worse than
// showing nothing.
internal static class IRatingPredictionTests
{
    private static IRatingEntry E(int rank, int rating, bool started = true)
    {
        return new IRatingEntry { FinishRank = rank, StartIRating = rating, Started = started };
    }

    private static double Sum(double[] xs)
    {
        double t = 0;
        foreach (double x in xs) t += x;
        return t;
    }

    /// <summary>
    /// Total points the whole field gains, which should be zero: rating is taken from
    /// the other drivers, not created.
    ///
    /// It is actually +1, for any field size, and that is a real (inherited) quirk
    /// rather than a rounding artefact. The two large terms cancel exactly -
    /// sum(n - rank) equals sum(expected) - so the entire residual is the positional
    /// "fudge" correction, which sums to -n/200 and comes out as 200/n * n/200 = +1
    /// however many cars are entered.
    ///
    /// It is left alone deliberately. One point spread across a field is 0.017 points
    /// each on a 60-car grid, against typical swings of +/-30, so it is invisible in the
    /// column; and the fudge term is part of the community reconstruction this follows,
    /// so removing it would drift from the formula everyone else's numbers come from.
    /// Pinned here so it stays a known quirk rather than becoming a surprise.
    /// </summary>
    private const double KnownInflation = 1.0;

    private static void ZeroSum()
    {
        Check.Section("the field neither creates nor destroys rating");

        // Points come from the other drivers. A field that gained REAL points overall
        // would be inflation, and is the classic way a reconstruction like this goes
        // wrong - so the total is pinned tightly, just not to zero. See KnownInflation.
        var field = new List<IRatingEntry>
        {
            E(1, 3000), E(2, 2000), E(3, 1500), E(4, 1200), E(5, 900)
        };
        Check.Near("mixed field is flat but for the known +1",
                   Sum(IRatingPredictor.Predict(field)), KnownInflation, 1e-6);

        var equal = new List<IRatingEntry> { E(1, 1500), E(2, 1500), E(3, 1500), E(4, 1500) };
        Check.Near("equal field likewise",
                   Sum(IRatingPredictor.Predict(equal)), KnownInflation, 1e-6);

        var lopsided = new List<IRatingEntry> { E(1, 500), E(2, 9000), E(3, 800) };
        Check.Near("lopsided field likewise",
                   Sum(IRatingPredictor.Predict(lopsided)), KnownInflation, 1e-6);

        // The residual must not GROW with the field, which is what would make it matter.
        // A 60-car grid has to carry the same +1 as a 3-car one.
        var big = new List<IRatingEntry>();
        for (int i = 0; i < 60; i++) big.Add(E(i + 1, 1000 + i * 100));
        Check.Near("a full grid carries the same +1, not 60 of them",
                   Sum(IRatingPredictor.Predict(big)), KnownInflation, 1e-6);

        // Per driver, that residual has to stay far below anything readable on screen.
        Check.InRange("per-driver residual is invisible",
                      KnownInflation / 60.0, 0, 0.1);
    }

    private static void WinningBeatsLosing()
    {
        Check.Section("finishing higher is always worth more");

        // Same field, so the only difference is where each driver finished.
        var field = new List<IRatingEntry>
        {
            E(1, 2000), E(2, 2000), E(3, 2000), E(4, 2000), E(5, 2000)
        };
        double[] change = IRatingPredictor.Predict(field);

        bool ordered = true;
        string trail = "";
        for (int i = 0; i < change.Length; i++)
        {
            trail += string.Format("{0:+0;-0} ", change[i]);
            if (i > 0 && change[i] >= change[i - 1]) ordered = false;
        }
        Check.True("an equal field is ordered by finish", ordered, trail.Trim());

        // In an equal field the winner gains and the last-placed loses.
        Check.True("winner of an equal field gains", change[0] > 0,
                   string.Format("{0:+0.0}", change[0]));
        Check.True("last of an equal field loses", change[change.Length - 1] < 0,
                   string.Format("{0:+0.0}", change[change.Length - 1]));
    }

    private static void RatingSetsExpectation()
    {
        Check.Section("a higher rating is expected to do better");

        // The favourite winning gains less than the underdog winning, because it was
        // expected. This is the whole point of the model.
        var favouriteWins = new List<IRatingEntry> { E(1, 4000), E(2, 1000) };
        var underdogWins = new List<IRatingEntry> { E(1, 1000), E(2, 4000) };

        double favourite = IRatingPredictor.Predict(favouriteWins)[0];
        double underdog = IRatingPredictor.Predict(underdogWins)[0];

        Check.True("beating a weaker field gains less", favourite < underdog,
                   string.Format("favourite {0:+0.0} vs underdog {1:+0.0}", favourite, underdog));
        Check.True("the favourite still gains for winning", favourite > 0,
                   string.Format("{0:+0.0}", favourite));

        // And losing to someone you were expected to beat costs more.
        double favouriteLost = IRatingPredictor.Predict(underdogWins)[1];
        Check.True("the favourite losing drops points", favouriteLost < 0,
                   string.Format("{0:+0.0}", favouriteLost));
    }

    private static void DegenerateFields()
    {
        Check.Section("fields too small or empty to score");

        Check.Equal("null field", IRatingPredictor.Predict(null).Length, 0);
        Check.Equal("empty field", IRatingPredictor.Predict(new List<IRatingEntry>()).Length, 0);

        // One car has nobody to be scored against, so it cannot move.
        double[] single = IRatingPredictor.Predict(new List<IRatingEntry> { E(1, 2000) });
        Check.Equal("a single car returns one entry", single.Length, 1);
        Check.Near("  and it does not move", single[0], 0.0, 1e-9);

        // Nobody started: nothing to share out, and no crash.
        var noStarters = new List<IRatingEntry>
        {
            E(1, 2000, started: false), E(2, 1800, started: false)
        };
        double[] none = IRatingPredictor.Predict(noStarters);
        Check.Near("no starters means no change", Sum(none), 0.0, 1e-9);
    }

    private static void NonStartersAbsorbTheDifference()
    {
        Check.Section("non-starters");

        // Drivers who never took the start share out the opposite of what the starters
        // gained, so the field still balances.
        var field = new List<IRatingEntry>
        {
            E(1, 2500), E(2, 2000), E(3, 1500),
            E(4, 1800, started: false),
            E(5, 1200, started: false)
        };
        double[] change = IRatingPredictor.Predict(field);

        Check.Near("field still sums to zero", Sum(change), 0.0, 1e-6);

        double starters = change[0] + change[1] + change[2];
        double absent = change[3] + change[4];
        Check.Near("non-starters offset the starters", absent, -starters, 1e-6);
    }

    private static void UnratedAndExtremeInputs()
    {
        Check.Section("odd ratings do not break it");

        // TelemetryService filters unrated drivers out before calling this, but a zero
        // must not produce NaN if one ever slips through.
        var withZero = new List<IRatingEntry> { E(1, 0), E(2, 2000), E(3, 1500) };
        double[] zero = IRatingPredictor.Predict(withZero);
        bool finite = true;
        foreach (double c in zero) if (double.IsNaN(c) || double.IsInfinity(c)) finite = false;
        Check.True("a zero rating stays finite", finite, "");
        Check.Near("  and stays flat but for the known +1", Sum(zero), KnownInflation, 1e-6);

        // A huge spread must not overflow the exponentials.
        var extreme = new List<IRatingEntry> { E(1, 1), E(2, 30000), E(3, 15000) };
        double[] ex = IRatingPredictor.Predict(extreme);
        finite = true;
        foreach (double c in ex) if (double.IsNaN(c) || double.IsInfinity(c)) finite = false;
        Check.True("an extreme spread stays finite", finite, "");
        Check.Near("  and stays flat but for the known +1", Sum(ex), KnownInflation, 1e-6);
    }

    private static void BigFieldStaysSane()
    {
        Check.Section("a full grid");

        // A 60-car split, ratings spread across the range.
        var field = new List<IRatingEntry>();
        for (int i = 0; i < 60; i++) field.Add(E(i + 1, 800 + i * 120));

        double[] change = IRatingPredictor.Predict(field);
        Check.Equal("one result per car", change.Length, 60);
        Check.Near("stays flat but for the known +1", Sum(change), KnownInflation, 1e-6);

        // Nothing should move by an implausible amount in a single race.
        double biggest = 0;
        foreach (double c in change) biggest = Math.Max(biggest, Math.Abs(c));
        Check.InRange("no absurd single-race swing", biggest, 0, 500);
    }

    private static int Main()
    {
        Console.WriteLine("IRatingPredictor");

        ZeroSum();
        WinningBeatsLosing();
        RatingSetsExpectation();
        DegenerateFields();
        NonStartersAbsorbTheDifference();
        UnratedAndExtremeInputs();
        BigFieldStaysSane();

        return Check.Report("IRatingPrediction");
    }
}
