using System;
using System.Collections.Generic;
using System.IO;
using RelativePlus.Telemetry;
using RelativePlus.Tests;

/// <summary>
/// Pit exit prediction: the learned lane, the service estimate, the rejoin maths and the
/// recorded track outline. None of it is checkable live without a car actually pitting.
/// </summary>
internal static class PitPrediction
{
    private const float Lap = 100f;

    private static MapCar Car(int idx, int lap, float est, bool self = false, int cls = 1)
    {
        return new MapCar { CarIdx = idx, ClassId = cls, CarNumber = idx.ToString(), Lap = lap,
                            Est = est, Pct = est / Lap, IsSelf = self };
    }

    private static void CurveConverts()
    {
        Check.Section("EstCurve");
        var c = new EstCurve(Lap);
        Check.Near("unlearned curve is linear", c.EstAt(0.25f), 25, 0.01);

        // A slow first half: half the distance takes 70% of the lap.
        for (int i = 0; i < 1000; i++)
        {
            float p = i / 1000f;
            float est = p < 0.5f ? p * 140f : 70f + (p - 0.5f) * 60f;
            c.Add(p, est);
        }
        Check.Near("learned time at half distance", c.EstAt(0.5f), 70, 0.5);
        Check.Near("inverse at 70s", c.PctAt(70f), 0.5, 0.005);
        Check.Near("inverse wraps below zero", c.PctAt(-30f), c.PctAt(70f), 0.005);
        Check.Near("time across the line", c.Between(0.9f, 0.1f), 6 + 14, 0.5);
    }

    private static void LaneLearnsRealStops()
    {
        Check.Section("PitLossModel");
        string path = Path.Combine(Path.GetTempPath(), "rp_pitlane_test.dat");
        if (File.Exists(path)) File.Delete(path);

        var m = new PitLossModel(path);
        m.SetTrack("1_test");
        Check.Equal("nothing learned at first", m.IsLearned, false);

        // Garage spawn: NotInWorld straight into the stall, then drives out.
        m.Update(5, false, false, -1, -1f, -1f * Lap, Lap, 0);
        m.Update(5, false, true, 1, 0.1f, 0.1f * Lap, Lap, 1);
        m.Update(5, false, true, 1, 0.1f, 0.1f * Lap, Lap, 30);
        m.Update(5, false, true, 2, 0.04f, 0.04f * Lap, Lap, 39.9);
        m.Update(5, false, false, 3, 0.05f, 0.05f * Lap, Lap, 40);
        Check.Equal("garage spawn is not a stop", m.IsLearned, false);
        Check.Near("but it teaches the exit line", m.ExitPct, 0.05, 1e-4);

        // Real stop: enters at 0.95, 10s stopped, exits at 0.05 after 40s.
        double t = 100;
        m.Update(7, false, false, 3, 0.94f, 0.94f * Lap, Lap, t);
        m.Update(7, false, true, 2, 0.95f, 0.95f * Lap, Lap, t += 0.1);
        for (int i = 0; i < 100; i++) m.Update(7, false, true, 3, 0.97f, 0.97f * Lap, Lap, t += 0.1);
        for (int i = 0; i < 100; i++) m.Update(7, false, true, 1, 0.99f, 0.99f * Lap, Lap, t += 0.1);
        for (int i = 0; i < 199; i++) m.Update(7, false, true, 3, 0.02f, 0.02f * Lap, Lap, t += 0.1);
        m.Update(7, false, false, 3, 0.05f, 0.05f * Lap, Lap, t += 0.1);
        Check.Equal("real stop is learned", m.IsLearned, true);
        Check.Near("transit excludes the stop", m.LaneTransit, 30, 0.2);
        Check.Near("entry learned", m.EntryPct, 0.95, 1e-4);
        Check.Near("exit learned", m.ExitPct, 0.05, 1e-4);

        var curve = new EstCurve(Lap);
        Check.Near("lane loss is transit less racing", m.LaneLoss(curve, 25), 30 - 10, 0.2);

        // Leaving the world mid-stop (tow, disconnect) is discarded.
        m.Update(8, false, false, 3, 0.94f, 0.94f * Lap, Lap, 200);
        m.Update(8, false, true, 2, 0.95f, 0.95f * Lap, Lap, 200.1);
        m.Update(8, false, true, -1, -1f, -1f * Lap, Lap, 200.2);
        m.Update(8, false, false, -1, -1f, -1f * Lap, Lap, 200.3);
        Check.Equal("vanished car adds no sample", m.SampleCount, 1);

        // Exit loss: a car leaves the line at 0.05, runs 3 s on the exit road covering 1 s of
        // race time, then merges and keeps race pace. It should read 2 s lost.
        var x = new PitLossModel(path);
        x.SetTrack("3_exit");
        Check.True("exit loss unknown at first", float.IsNaN(x.ExitLoss), "");
        double tx = 0;
        x.Update(4, true, true, 1, 0.04f, 4f, Lap, tx);
        x.Update(4, true, true, 2, 0.045f, 4.5f, Lap, tx += 0.1);
        x.Update(4, true, false, 2, 0.05f, 5f, Lap, tx += 0.1);
        for (int i = 1; i <= 30; i++) x.Update(4, true, false, 2, 0.05f + i * 0.01f / 30, 5f + i / 30f, Lap, tx += 0.1);
        float p = 0.06f;
        for (int i = 0; i < 200; i++) { p += 0.001f; x.Update(4, true, false, 3, p, p * Lap, Lap, tx += 0.1); }
        Check.Near("exit loss read after merging", x.ExitLoss, 2, 0.15);

        // A car that parks on the exit road to wait for a gap gives no sample.
        tx = 500;
        x.Update(6, false, true, 2, 0.045f, 4.5f, Lap, tx);
        x.Update(6, false, false, 2, 0.05f, 5f, Lap, tx += 0.1);
        for (int i = 0; i < 40; i++) x.Update(6, false, false, 2, 0.051f, 5.1f, Lap, tx += 0.1);
        p = 0.051f;
        for (int i = 0; i < 200; i++) { p += 0.001f; x.Update(6, false, false, 3, p, p * Lap, Lap, tx += 0.1); }
        x.AddLaunch(1.1f);
        x.AddLaunch(9f);
        Check.Near("parked car ignored, own exit still wins", x.ExitLoss, 2, 0.15);
        Check.Near("launch learned, silly one dropped", x.Launch, 1.1, 1e-4);
        var x2 = new PitLossModel(path);
        x2.SetTrack("3_exit");
        Check.Near("exit loss persists", x2.ExitLoss, 2, 0.15);
        Check.Near("launch persists", x2.Launch, 1.1, 1e-4);

        var again = new PitLossModel(path);
        again.SetTrack("1_test");
        Check.Near("persists across runs", again.LaneTransit, 30, 0.2);
        again.SetTrack("2_other");
        Check.Equal("other track starts empty", again.IsLearned, false);
        File.Delete(path);
    }

    private static void ServiceEstimate()
    {
        Check.Section("PitServiceModel");
        var s = new PitServiceModel { DefaultFuelRate = 2.0, DefaultTyreTime = 20 };
        int four = PitServiceModel.TyreLF | PitServiceModel.TyreRF | PitServiceModel.TyreLR | PitServiceModel.TyreRR;
        Check.Near("fuel only", s.Estimate(PitServiceModel.FuelFill, 50, 10, 0, 0), 25, 1e-6);
        Check.Near("fuel clamped to tank", s.Estimate(PitServiceModel.FuelFill, 50, 80, 100, 0), 10, 1e-6);
        Check.Near("tyres longer than fuel", s.Estimate(four | PitServiceModel.FuelFill, 10, 0, 0, 0), 20, 1e-6);
        Check.Near("repair adds", s.Estimate(0, 0, 0, 0, 12), 12, 1e-6);
        Check.Near("fast repair skips it", s.Estimate(PitServiceModel.FastRepair, 0, 0, 0, 12), 0, 1e-6);
        Check.Near("fuel flag off ignores fuel", s.Estimate(0, 50, 0, 0, 0), 0, 1e-6);

        // Measure a stop: 3 L/s for 10s, no tyres.
        double t = 0, fuel = 20;
        s.Update(false, t, fuel, PitServiceModel.FuelFill);
        s.Update(true, t += 0.1, fuel, PitServiceModel.FuelFill);
        for (int i = 0; i < 100; i++) s.Update(true, t += 0.1, fuel += 0.3, 0);
        s.Update(false, t += 0.1, fuel, 0);
        Check.Near("fuel rate learned", s.FuelRate, 3.0, 0.05);

        s.ManualServiceTime = 33;
        Check.Near("manual override wins", s.Estimate(four, 0, 0, 0, 0), 33, 1e-6);
    }

    private static void RejoinMaths()
    {
        Check.Section("RejoinPredictor");
        var curve = new EstCurve(Lap);
        var cars = new List<MapCar>
        {
            Car(1, 5, 60f),            // 10s ahead
            Car(0, 5, 50f, true),      // us
            Car(2, 5, 45f),            // 5s behind
            Car(3, 5, 25f),            // 25s behind
            Car(4, 4, 90f),            // 60s behind, last lap
            Car(9, 5, 48f, false, 2),  // other class, ignored for position
        };

        var r = RejoinPredictor.Predict(cars, curve, 30f);
        Check.Equal("valid", r.Valid, true);
        Check.Equal("three cars ahead after the stop", r.ClassPosition, 4);
        Check.Equal("nearest ahead after rejoin", r.AheadNumber, "3");
        Check.Near("gap to it", r.AheadGap, 5, 1e-3);
        Check.Equal("nearest behind after rejoin", r.BehindNumber, "4");
        Check.Near("gap to that one", r.BehindGap, 30, 1e-3);
        Check.Near("ring 30s back down the road", r.RingPct, 0.20, 1e-3);

        Check.Equal("traffic ahead is the nearest on the road", r.TrafficAheadNumber, "3");
        Check.Near("traffic ahead gap", r.TrafficAheadGap, 5, 1e-3);
        Check.Equal("traffic behind wraps across the line", r.TrafficBehindNumber, "4");
        Check.Near("traffic behind gap", r.TrafficBehindGap, 30, 1e-3);

        // A lapped car and another class right at the exit are traffic; a car parked in the pit lane is not.
        var parked = Car(5, 5, 21f); parked.OnPitRoad = true;
        var t2 = RejoinPredictor.Predict(new List<MapCar> { Car(0, 5, 50f, true), Car(6, 2, 21f), Car(7, 5, 18.5f, false, 2), parked }, curve, 30f);
        Check.Equal("lapped car 1 s ahead is traffic", t2.TrafficAheadNumber, "6");
        Check.Near("its gap", t2.TrafficAheadGap, 1, 1e-3);
        Check.Equal("other class 1.5 s behind is traffic", t2.TrafficBehindNumber, "7");
        Check.Near("its gap", t2.TrafficBehindGap, 1.5, 1e-3);

        var wrap = RejoinPredictor.Predict(new List<MapCar> { Car(0, 3, 10f, true) }, curve, 30f);
        Check.Near("ring wraps across the line", wrap.RingPct, 0.80, 1e-3);
        Check.Equal("alone on track is P1", wrap.ClassPosition, 1);

        Check.Near("on track: loss, service and exit loss",
                   RejoinPredictor.TimeLost(false, 20, 30, 15, -1, -1, 0, 2), 37, 1e-4);
        Check.Near("at entry: same as on track",
                   RejoinPredictor.TimeLost(true, 20, 30, 15, 0, 0, 10, 2), 37, 1e-4);
        Check.Near("mid stop: what is left",
                   RejoinPredictor.TimeLost(true, 20, 30, 15, 20, 5, 3, 2), 15 + 10 - 3 + 2, 1e-4);

        Check.Near("drive time: launch plus distance at the limit",
                   RejoinPredictor.DriveTime(100, 20, 1.2f), 6.2, 1e-4);
        Check.Near("from the box: drive less track time, plus exit loss",
                   RejoinPredictor.FromStall(0, 6.2f, 0, 4, 2), 4.2, 1e-4);
        Check.Near("from the box with service left",
                   RejoinPredictor.FromStall(10, 6.2f, 0, 4, 2), 14.2, 1e-4);
        Check.Near("rolling out: drive already done drops off",
                   RejoinPredictor.FromStall(0, 6.2f, 3, 2, 2), 3.2 + 2 - 2, 1e-4);
    }

    private static void OutlineCloses()
    {
        Check.Section("TrackOutline");
        // A circle driven with 2% drift, which the builder must close.
        var pcts = new List<float>(); var xs = new List<double>(); var ys = new List<double>();
        for (int i = 0; i <= 600; i++)
        {
            float p = i / 600f * 0.999f;
            double a = p * 2 * Math.PI;
            pcts.Add(p);
            xs.Add(Math.Cos(a) * 100 + p * 2);
            ys.Add(Math.Sin(a) * 100 - p * 2);
        }
        var s = TrackOutlineRecorder.Build(pcts, xs, ys);
        Check.True("built", s != null, "");
        float x0, y0, x1, y1;
        s.At(0f, out x0, out y0);
        s.At(0.9999f, out x1, out y1);
        Check.Near("closes at the line (x)", x1, x0, 0.01);
        Check.Near("closes at the line (y)", y1, y0, 0.01);
        float minX = 1, maxX = 0;
        for (int i = 0; i < TrackShape.Count; i++) { minX = Math.Min(minX, s.X[i]); maxX = Math.Max(maxX, s.X[i]); }
        Check.InRange("fits the unit square", maxX - minX, 0.95, 1.0001);
        Check.True("too short a lap is rejected",
                   TrackOutlineRecorder.Build(pcts.GetRange(0, 300), xs.GetRange(0, 300), ys.GetRange(0, 300)) == null, "");
    }

    private static void OutlineRecordsLive()
    {
        Check.Section("TrackOutline live recording");
        // Two laps of a 90 s circle at 60 Hz, each line repeated once as a fast poll would see it.
        string dir = Path.Combine(Path.GetTempPath(), "rp_outline_test_" + Guid.NewGuid().ToString("N"));
        var rec = new TrackOutlineRecorder(dir);
        rec.SetTrack("1_test");
        double lap = 90, dt = 1 / 60.0, speed = 2 * Math.PI * 100 / lap;
        for (double t = lap * 0.95; t < lap * 2.6; t += dt)
        {
            float pct = (float)((t / lap) % 1.0);
            float yaw = (float)(pct * 2 * Math.PI + Math.PI / 2);
            rec.Update(pct, t, (float)speed, 0f, yaw, true);
            rec.Update(pct, t, (float)speed, 0f, yaw, true);
        }
        Check.True("shape recorded after one clean lap", rec.Shape != null, "");
        Check.True("cached to disk", Directory.Exists(dir) && Directory.GetFiles(dir, "*.track").Length == 1, "");
        try { Directory.Delete(dir, true); } catch (Exception) { }
    }

    private static int Main()
    {
        Console.WriteLine("PitPrediction");
        CurveConverts();
        LaneLearnsRealStops();
        ServiceEstimate();
        RejoinMaths();
        OutlineCloses();
        OutlineRecordsLive();
        return Check.Report("PitPrediction");
    }
}
