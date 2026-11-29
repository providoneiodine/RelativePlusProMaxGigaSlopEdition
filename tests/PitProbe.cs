using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using RelativePlus.Telemetry;
using RelativePlus.Ui.Events;

// Reads the live sim for a while and prints the pit exit prediction beside an independent
// calculation from the raw SDK values, so the two can be compared. Needs the sim running.
internal static class PitProbe
{
    private static int Main(string[] args)
    {
        int seconds = args.Length > 0 ? int.Parse(args[0]) : 40;
        var svc = new TelemetryService { RowsEachSide = 4 };
        TelemetrySnapshot last = null;
        svc.SnapshotReady += s => { last = s; };
        svc.Start();

        var strip = new StripEvents();
        var sdk = new IrSdk();
        var start = DateTime.UtcNow;
        int tick = 0;
        while ((DateTime.UtcNow - start).TotalSeconds < seconds)
        {
            Thread.Sleep(1000);
            tick++;
            var snap = last;
            if (snap == null || snap.PitMap == null) { Console.WriteLine("t={0,3}s no pit data yet (connected={1})", tick, snap != null && snap.Connected); continue; }
            var pm = snap.PitMap;
            var p = pm.Prediction;
            var frame = strip.Update(new StripInputs { Conditions = snap.Conditions, PitShow = pm.ShowPit, Prediction = p }, Environment.TickCount64);

            if (tick % 5 != 1 && tick != seconds) continue;
            Console.WriteLine();
            Console.WriteLine("t={0,3}s onPit={1} showPit={2} enteredFromTrack={3} laneLearned={4} serviceLearned={5} caution={6}",
                tick, pm.PlayerOnPitRoad, pm.ShowPit, pm.PlayerEnteredFromTrack, pm.LaneLearned, pm.ServiceLearned, pm.Caution);
            Console.WriteLine("       timeLost={0:0.0}s service={1:0.0}s estPitTotal={2:0.0}s entryPct={3:0.000} exitPct={4:0.000}",
                pm.TimeLost, pm.ServiceTime, pm.EstimatedPitTime, pm.EntryPct, pm.ExitPct);
            Console.WriteLine("       PREDICTION valid={0} P{1} ahead=#{2} {3:0.0}s behind=#{4} {5:0.0}s",
                p.Valid, p.ClassPosition, p.AheadNumber, p.AheadGap, p.BehindNumber, p.BehindGap);
            Console.WriteLine("       TRAFFIC ahead=#{0} {1:0.0}s behind=#{2} {3:0.0}s (on the road, any class, pit lane excluded)",
                p.TrafficAheadNumber, p.TrafficAheadGap, p.TrafficBehindNumber, p.TrafficBehindGap);
            if (frame.Pit != null)
                Console.WriteLine("       PANEL {0}  behindTight={1} aheadTight={2}", frame.Pit.Traffic ? "INTO TRAFFIC" : "CLEAR", frame.Pit.BehindTight, frame.Pit.AheadTight);
            else Console.WriteLine("       PANEL not shown");

            // Independent check from raw values. Race-order gap is what the predictor uses;
            // on-track gap (wrapped to half a lap, any class) is who is physically near the exit.
            var self = pm.Cars.FirstOrDefault(c => c.IsSelf);
            if (self == null) { Console.WriteLine("       (no self car)"); continue; }
            float lap = EstimateLap(pm.Cars, self);
            Console.WriteLine("       lapTime~{0:0.0}s  (class est from own est curve)  self lap={1} pct={2:0.000} est={3:0.0}", lap, self.Lap, self.Pct, self.Est);
            Console.WriteLine("       {0,-5} {1,-6} {2,4} {3,6} {4,7} {5,-4} {6,9} {7,9}", "car", "class", "lap", "pct", "est", "pit", "raceGap", "trackGap");
            var rows = new List<Tuple<double, string>>();
            foreach (var c in pm.Cars)
            {
                if (c.IsSelf) continue;
                double race = (c.Lap * (double)lap + c.Est) + pm.TimeLost - (self.Lap * (double)lap + self.Est);
                double track = Wrap((c.Est + pm.TimeLost) - self.Est, lap);
                rows.Add(Tuple.Create(Math.Abs(track), string.Format("       #{0,-4} {1,-6} {2,4} {3,6:0.000} {4,7:0.0} {5,-4} {6,9:0.0} {7,9:0.0}{8}",
                    c.CarNumber, c.ClassId == self.ClassId ? "same" : c.ClassId.ToString(), c.Lap, c.Pct, c.Est, c.OnPitRoad ? "yes" : "", race, track,
                    Math.Abs(track) < StripEvents.TrafficGapSec ? "  <- near exit" : "")));
            }
            foreach (var r in rows.OrderBy(r => r.Item1).Take(10)) Console.WriteLine(r.Item2);
        }
        svc.Stop();
        return 0;
    }

    /// <summary>Lap time implied by the field: the largest Est seen is close to a lap.</summary>
    private static float EstimateLap(List<MapCar> cars, MapCar self)
    {
        float max = cars.Where(c => c.ClassId == self.ClassId).Select(c => c.Est).DefaultIfEmpty(90f).Max();
        return Math.Max(30f, max);
    }

    private static double Wrap(double d, double lap)
    {
        while (d > lap / 2) d -= lap;
        while (d < -lap / 2) d += lap;
        return d;
    }
}
