using System;
using System.Linq;
using RelativePlus.Telemetry;
using RelativePlus.Tests;
using RelativePlus.Ui.Events;

// Pins the event strip's rules: what fires, for how long, and what never flickers.
// All of it is timing, which is impossible to judge on a moving overlay.
internal static class StripEventsTests
{
    /// <summary>A dry, calm race at speed, inside every window.</summary>
    private static Conditions Calm()
    {
        return new Conditions
        {
            Valid = true, AirTemp = 22, TrackTemp = 28, Humidity = 0.5f, WindSpeedMs = 1f,
            TrackWetness = 1, Skies = 0, IsRace = true, LapsRemaining = 12,
            HasGrip = true, GripPercent = 96, HasTyreLife = true, TyreLifePercent = 97,
            FuelLaps = 14, BurnPerLap = 2.4f, Incidents = 2, Speed = 60
        };
    }

    /// <summary>Feeds the same conditions for a span of time, in 100 ms ticks.</summary>
    private static StripFrame Run(StripEvents e, Conditions c, ref long t, long ms, StripInputs extra = null)
    {
        StripFrame f = null;
        long end = t + ms;
        for (; t < end; t += 100)
        {
            var input = extra ?? new StripInputs();
            input.Conditions = c;
            f = e.Update(input, t);
        }
        return f;
    }

    private static bool Has(StripFrame f, string id) { return f.Cards.Any(c => c.Id == id); }

    private static void Quiet()
    {
        Check.Section("Quiet race");
        var e = new StripEvents(); long t = 0;
        var f = Run(e, Calm(), ref t, 5000);
        Check.Equal("no cards", f.Cards.Count, 0);
        Check.Equal("strip hidden", f.Visible, false);
    }

    private static void Fuel()
    {
        Check.Section("Fuel");
        var e = new StripEvents(); long t = 0;
        var c = Calm();
        Run(e, c, ref t, 1000);
        c.FuelShort = true; c.FuelSavePerLap = 0.25f; c.FuelLaps = 10.6;
        var f = Run(e, c, ref t, 1000);
        Check.Equal("short needs 2 s to raise", Has(f, "fuel"), false);
        f = Run(e, c, ref t, 1500);
        Check.Equal("SAVE card raised", Has(f, "fuel"), true);
        Check.Equal("value", f.Cards[0].Value, "0.25");
        f = Run(e, c, ref t, 120000);
        Check.Equal("critical stays after 2 minutes", Has(f, "fuel"), true);
        c.FuelLaps = 1.2;
        f = Run(e, c, ref t, 1500);
        Check.Equal("box this lap replaces SAVE", Has(f, "box") && !Has(f, "fuel"), true);
        c.OnPitRoad = true;
        f = Run(e, c, ref t, 6000);
        Check.Equal("pitting clears both", Has(f, "box") || Has(f, "fuel"), false);
    }

    private static void Incidents()
    {
        Check.Section("Incidents");
        var e = new StripEvents(); long t = 0;
        var c = Calm();
        Run(e, c, ref t, 500);
        c.Incidents = 3;
        var f = Run(e, c, ref t, 200);
        Check.Equal("new incident card", Has(f, "inc"), true);
        c.Incidents = 4;
        f = Run(e, c, ref t, 200);
        Check.Equal("adds up while showing", f.Cards.First(x => x.Id == "inc").Value, "+2");
        f = Run(e, c, ref t, 5200);
        Check.Equal("gone after 5 s", Has(f, "inc"), false);
        Check.Equal("no tray for incidents", f.Tray.Count, 0);

        c.IncidentLimit = 17; c.Incidents = 13;
        f = Run(e, c, ref t, 200);
        Check.Equal("near limit is critical", f.Cards.First().Id, "inclimit");
        Check.Equal("limit value", f.Cards.First().Value, "13 / 17");
    }

    private static void Track()
    {
        Check.Section("Track window");
        var e = new StripEvents(); long t = 0;
        var c = Calm();
        Run(e, c, ref t, 500);
        c.TrackTemp = 35;
        var f = Run(e, c, ref t, 200);
        Check.Equal("hot card", Has(f, "hot"), true);
        f = Run(e, c, ref t, 10500);
        Check.Equal("card moves to the tray after 10 s", !Has(f, "hot") && f.Tray.Any(x => x.Text == "Hot"), true);
        c.TrackTemp = 33.5f;
        f = Run(e, c, ref t, 500);
        Check.Equal("hysteresis holds at 33.5", f.Tray.Any(x => x.Text == "Hot"), true);
        c.TrackTemp = 32.9f;
        f = Run(e, c, ref t, 500);
        Check.Equal("clears below 33", f.Tray.Any(x => x.Text == "Hot"), false);

        var e2 = new StripEvents(); long t2 = 0;
        var hot = Calm(); hot.TrackTemp = 38;
        f = Run(e2, hot, ref t2, 300);
        Check.Equal("hot from the start goes straight to the tray", !Has(f, "hot") && f.Tray.Any(x => x.Text == "Hot"), true);
    }

    private static void Rain()
    {
        Check.Section("Rain and wetness");
        var e = new StripEvents(); long t = 0;
        var c = Calm();
        Run(e, c, ref t, 500);
        c.Precipitation = 0.2f;
        var f = Run(e, c, ref t, 2000);
        Check.Equal("a 2 s shower is ignored", Has(f, "rain"), false);
        f = Run(e, c, ref t, 1500);
        Check.Equal("rain starting", Has(f, "rain") && f.Cards.First(x => x.Id == "rain").Value == "starting", true);
        f = Run(e, c, ref t, 8500);
        Check.Equal("gone after 8 s", Has(f, "rain"), false);

        c.TrackWetness = 3;
        f = Run(e, c, ref t, 29000);
        Check.Equal("wetness must hold 30 s", Has(f, "wet"), false);
        f = Run(e, c, ref t, 1500);
        Check.Equal("wetter card", Has(f, "wet") && f.Cards.First(x => x.Id == "wet").Label == "WETTER", true);
        Check.Equal("damp tray while wet", f.Tray.Any(x => x.Text == "Damp"), true);
    }

    private static void Ordering()
    {
        Check.Section("Ordering and limits");
        var e = new StripEvents(); long t = 0;
        var c = Calm();
        Run(e, c, ref t, 500);
        c.TrackTemp = 36; c.Incidents = 3; c.Precipitation = 0.3f;
        c.FuelShort = true; c.FuelSavePerLap = 0.2f; c.IncidentLimit = 6;
        var f = Run(e, c, ref t, 3200);
        Check.Equal("at most three cards", f.Cards.Count <= StripEvents.MaxCards, true);
        Check.Equal("critical first", (int)f.Cards[0].Tier, (int)Tier.Critical);
        bool sorted = true;
        for (int i = 1; i < f.Cards.Count; i++) if (f.Cards[i].Tier < f.Cards[i - 1].Tier) sorted = false;
        Check.Equal("tiers in order", sorted, true);
    }

    private static void Pit()
    {
        Check.Section("Pit lane");
        var e = new StripEvents(); long t = 0;
        var c = Calm();
        c.FuelShort = true; c.FuelSavePerLap = 0.2f;
        Run(e, c, ref t, 3000);
        var pred = new RejoinPrediction { Valid = true, ClassPosition = 4, TrafficBehindNumber = "33", TrafficBehindGap = 0.6f, TrafficAheadNumber = "19", TrafficAheadGap = 6.2f };
        var input = new StripInputs { PitShow = true, Prediction = pred, PitHideDelaySec = 8 };
        c.OnPitRoad = true;
        var f = Run(e, c, ref t, 500, input);
        Check.Equal("rejoin panel", f.Pit != null, true);
        Check.Equal("cards give way to it", f.Cards.Count, 0);
        Check.Equal("tight behind means traffic", f.Pit.Traffic && f.Pit.BehindTight && !f.Pit.AheadTight, true);
        pred.TrafficBehindGap = 2.7f;
        f = Run(e, c, ref t, 1000, input);
        Check.Equal("between 2.5 and 3.0 s it stays on", f.Pit.Traffic, true);
        pred.TrafficBehindGap = 3.4f;
        f = Run(e, c, ref t, 200, input);
        Check.Equal("a brief clear gap does not flip it", f.Pit.Traffic, true);
        f = Run(e, c, ref t, 600, input);
        Check.Equal("a held clear gap clears it", f.Pit.Traffic, false);
        Check.Equal("gaps marked as guesses", PitText.Gap(0.6f, true, true), "~-0.6");
        Check.Equal("learned gaps unmarked", PitText.Gap(6.2f, false, false), "+6.2");
        pred.TrafficBehindGap = 0.6f;
        f = Run(e, c, ref t, 600, input);
        input.PitShow = false;
        f = Run(e, c, ref t, 7000, input);
        Check.Equal("held after rejoining", f.Pit != null, true);
        f = Run(e, c, ref t, 1500, input);
        Check.Equal("gone after the hide delay", f.Pit == null, true);
    }

    private static void Briefing()
    {
        Check.Section("Briefing");
        var e = new StripEvents(); long t = 0;
        var c = Calm(); c.Speed = 0;
        var f = Run(e, c, ref t, 300);
        Check.Equal("conditions while stopped", Has(f, "brief-sky") && Has(f, "brief-track"), true);
        c.Speed = 40;
        f = Run(e, c, ref t, 300);
        Check.Equal("gone once moving", Has(f, "brief-sky"), false);
        f = Run(e, c, ref t, 2000);
        Check.Equal("strip hides after its hold", f.Visible, false);
    }

    private static void Limit()
    {
        Check.Section("Incident limit parsing");
        Check.Equal("limit read", SessionInfoParser.IncidentLimit("WeekendInfo:\n WeekendOptions:\n  IncidentLimit: 17\n"), 17);
        Check.Equal("unlimited", SessionInfoParser.IncidentLimit("WeekendInfo:\n WeekendOptions:\n  IncidentLimit: unlimited\n"), -1);
        Check.Equal("missing", SessionInfoParser.IncidentLimit("WeekendInfo:\n"), -1);
    }

    public static int Main()
    {
        Quiet(); Fuel(); Incidents(); Track(); Rain(); Ordering(); Pit(); Briefing(); Limit();
        return Check.Report("StripEvents");
    }
}
