using System;
using RelativePlus.Telemetry;
using RelativePlus.Tests;

// Pins CarPitTracker, which is the most stateful thing in the app and the least
// observable: it derives pit laps, stop durations and out-lap windows from a stream of
// per-tick pit-road booleans, and every one of those readings is only ever seen against
// a live session where the truth is not known either.
//
// The tracker is fed here the way TelemetryService feeds it - one Update per car per
// tick - so these exercise the real calling pattern rather than the methods in isolation.
internal static class PitTrackingTests
{
    private const int Car = 7;

    /// <summary>
    /// Runs the tracker over a scripted stint. Each step is one telemetry tick.
    /// Time advances 0.1s per tick, matching the sim's 60Hz-ish publish rate closely
    /// enough for durations to be meaningful.
    /// </summary>
    private sealed class Sim
    {
        public readonly CarPitTracker Tracker = new CarPitTracker();
        public double Time;
        public int Lap;

        public Sim(int startLap) { Lap = startLap; Time = 100.0; }

        /// <summary>Runs <paramref name="ticks"/> ticks at the current lap and pit state.</summary>
        public Sim Run(bool onPitRoad, int ticks)
        {
            for (int i = 0; i < ticks; i++)
            {
                Tracker.Update(Car, onPitRoad, Lap, Time);
                Time += 0.1;
            }
            return this;
        }

        public Sim NextLap() { Lap++; return this; }
    }

    private static void GridStintIsNotAStop()
    {
        Check.Section("sitting on the grid is not a pit stop");

        // Everyone starts in their box. Until a car has been seen on track, being in the
        // pits is the pre-session grid, and reporting it as a stop would put a bogus
        // tyre age on the whole field before the green flag.
        var s = new Sim(0).Run(true, 50);

        Check.Equal("HasRun false while never out", s.Tracker.HasRun(Car), false);
        Check.Equal("no pit lap recorded", s.Tracker.PittedOnLap(Car), -1);
        Check.Near("no pit time", s.Tracker.PitTime(Car, s.Time), -1, 1e-9);

        // Leaving the box for the first time must not count as leaving a stop.
        s.Run(false, 10);
        Check.Equal("HasRun true once out", s.Tracker.HasRun(Car), true);
        Check.Equal("still no pit lap after first exit", s.Tracker.PittedOnLap(Car), -1);
        Check.Equal("not on an out lap", s.Tracker.IsOnOutLap(Car, s.Lap), false);
    }

    private static void NormalStop()
    {
        Check.Section("a normal stop");

        var s = new Sim(0).Run(false, 20);      // out on track first
        s.NextLap().Run(false, 20);             // lap 1
        s.NextLap();                            // lap 2

        // Enter the pits on lap 2 and sit for 250 ticks - 25 seconds.
        s.Run(true, 250);

        Check.Equal("pit lap recorded on entry", s.Tracker.PittedOnLap(Car), 2);
        Check.InRange("clock runs while stopped", s.Tracker.PitTime(Car, s.Time), 24.5, 25.5);

        // Leave the pits, still on lap 2.
        s.Run(false, 5);

        Check.Equal("pit lap unchanged after exit", s.Tracker.PittedOnLap(Car), 2);
        Check.InRange("duration frozen at the stop length", s.Tracker.PitTime(Car, s.Time), 24.5, 25.5);
        Check.Equal("on the out lap", s.Tracker.IsOnOutLap(Car, s.Lap), true);

        // The frozen duration must not drift as the session clock runs on. This is the
        // whole point of freezing it: the number stays readable for laps afterwards.
        double atExit = s.Tracker.PitTime(Car, s.Time);
        s.Run(false, 300);
        Check.Near("duration does not drift after the stop",
                   s.Tracker.PitTime(Car, s.Time), atExit, 1e-9);

        // Out lap ends when the lap counter moves on.
        s.NextLap().Run(false, 5);
        Check.Equal("out lap ends on the next lap", s.Tracker.IsOnOutLap(Car, s.Lap), false);
        Check.Equal("pit lap still remembered", s.Tracker.PittedOnLap(Car), 2);
    }

    private static void TowIsRejected()
    {
        Check.Section("a tow is not a stop");

        // A car placed in the box and pushed straight out registers as a pit visit
        // lasting almost no time. Counting it would reset tyre age on a car that never
        // changed tyres, which is worse than missing a real stop.
        var s = new Sim(0).Run(false, 20);
        s.NextLap().NextLap();

        s.Run(true, 2);     // 0.2s, under the 0.3s floor
        s.Run(false, 5);

        Check.Equal("tow leaves no pit lap", s.Tracker.PittedOnLap(Car), -1);
        Check.Equal("tow is not an out lap", s.Tracker.IsOnOutLap(Car, s.Lap), false);

        // A real stop after a tow must still register.
        s.NextLap().Run(true, 200).Run(false, 5);
        Check.Equal("a real stop after a tow still counts", s.Tracker.PittedOnLap(Car), s.Lap);
    }

    private static void ShortButRealStopCounts()
    {
        Check.Section("a short stop is still a stop");

        // The tow rejection is a floor, not a judgement about drive-throughs. A stop
        // just over the threshold has to survive, or a splash-and-dash disappears.
        var s = new Sim(0).Run(false, 20);
        s.NextLap();
        s.Run(true, 5);     // 0.5s, over the 0.3s floor
        s.Run(false, 5);

        Check.Equal("0.5s stop is recorded", s.Tracker.PittedOnLap(Car), 1);
        Check.InRange("its duration is kept", s.Tracker.PitTime(Car, s.Time), 0.3, 0.8);
    }

    private static void RepeatStopsReplaceTheLast()
    {
        Check.Section("a second stop replaces the first");

        var s = new Sim(0).Run(false, 20);
        s.NextLap().Run(true, 200).Run(false, 5);       // stop on lap 1
        Check.Equal("first stop on lap 1", s.Tracker.PittedOnLap(Car), 1);
        double first = s.Tracker.PitTime(Car, s.Time);

        for (int i = 0; i < 10; i++) s.NextLap().Run(false, 5);
        s.Run(true, 400).Run(false, 5);                 // longer stop on lap 11

        Check.Equal("second stop replaces the lap", s.Tracker.PittedOnLap(Car), 11);
        Check.True("duration replaced, not accumulated",
                   s.Tracker.PitTime(Car, s.Time) > first,
                   string.Format("{0:0.0} then {1:0.0}", first, s.Tracker.PitTime(Car, s.Time)));
        Check.InRange("second duration is its own length",
                      s.Tracker.PitTime(Car, s.Time), 39.0, 41.0);
    }

    private static void ResetClearsEverything()
    {
        Check.Section("reset drops the session");

        // Pit history belongs to one session. Carrying it across would show a warmup
        // stop on the race grid.
        var s = new Sim(0).Run(false, 20);
        s.NextLap().Run(true, 200).Run(false, 5);
        Check.Equal("stop recorded before reset", s.Tracker.PittedOnLap(Car), 1);

        s.Tracker.Reset();

        Check.Equal("pit lap cleared", s.Tracker.PittedOnLap(Car), -1);
        Check.Equal("HasRun cleared", s.Tracker.HasRun(Car), false);
        Check.Near("pit time cleared", s.Tracker.PitTime(Car, s.Time), -1, 1e-9);
        Check.Equal("out lap cleared", s.Tracker.IsOnOutLap(Car, s.Lap), false);
    }

    private static void UnknownCarIsSafe()
    {
        Check.Section("a car never seen");

        var t = new CarPitTracker();
        Check.Equal("HasRun false", t.HasRun(99), false);
        Check.Equal("no pit lap", t.PittedOnLap(99), -1);
        Check.Near("no pit time", t.PitTime(99, 500.0), -1, 1e-9);
        Check.Equal("not on an out lap", t.IsOnOutLap(99, 5), false);
    }

    private static void MissingSessionClock()
    {
        Check.Section("no session clock");

        // TelemetryService passes -1 when SessionTime is unavailable. The stop must
        // still be recorded; only its duration is unknown.
        var t = new CarPitTracker();
        for (int i = 0; i < 20; i++) t.Update(Car, false, 3, -1.0);
        for (int i = 0; i < 50; i++) t.Update(Car, true, 3, -1.0);
        for (int i = 0; i < 5; i++) t.Update(Car, false, 3, -1.0);

        Check.Equal("stop still recorded without a clock", t.PittedOnLap(Car), 3);
        Check.Equal("out lap still known", t.IsOnOutLap(Car, 3), true);
        Check.Near("duration stays unknown", t.PitTime(Car, -1.0), -1, 1e-9);
    }

    private static void CarsAreIndependent()
    {
        Check.Section("cars do not bleed into each other");

        var t = new CarPitTracker();
        double time = 100;

        // Two cars, ticked together the way the service does. One pits, one does not.
        for (int i = 0; i < 20; i++, time += 0.1)
        {
            t.Update(1, false, 4, time);
            t.Update(2, false, 4, time);
        }
        for (int i = 0; i < 200; i++, time += 0.1)
        {
            t.Update(1, true, 4, time);     // car 1 pits
            t.Update(2, false, 4, time);    // car 2 stays out
        }
        for (int i = 0; i < 5; i++, time += 0.1)
        {
            t.Update(1, false, 4, time);
            t.Update(2, false, 4, time);
        }

        Check.Equal("car 1 pitted", t.PittedOnLap(1), 4);
        Check.Equal("car 2 did not", t.PittedOnLap(2), -1);
        Check.Equal("car 1 on out lap", t.IsOnOutLap(1, 4), true);
        Check.Equal("car 2 not on out lap", t.IsOnOutLap(2, 4), false);
    }

    private static int Main()
    {
        Console.WriteLine("CarPitTracker");

        GridStintIsNotAStop();
        NormalStop();
        TowIsRejected();
        ShortButRealStopCounts();
        RepeatStopsReplaceTheLast();
        ResetClearsEverything();
        UnknownCarIsSafe();
        MissingSessionClock();
        CarsAreIndependent();

        return Check.Report("PitTracking");
    }
}
