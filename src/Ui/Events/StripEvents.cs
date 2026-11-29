using System;
using System.Collections.Generic;
using System.Globalization;
using RelativePlus.Telemetry;

namespace RelativePlus.Ui.Events
{
    /// <summary>How loud a card is: critical stays until fixed, warning moves to the tray, info fades.</summary>
    internal enum Tier { Critical = 0, Warning = 1, Info = 2 }

    internal enum Glyph { Fuel, Incident, Thermo, Drop, Tyre, Trend, Flag, Wind, Pit, Road }

    /// <summary>Colour family for a glyph or tray item, resolved to brushes by the strip.</summary>
    internal enum Tone { Neutral, Wet, Hot, Cold, Warn }

    internal sealed class EventCard
    {
        public string Id;
        public Tier Tier;
        public Glyph Glyph;
        public Tone Tone;
        public string Label = "", Value = "", Unit = "";

        /// <summary>Bumped each time the card is (re)announced, so the strip knows when to pulse.</summary>
        public int Instance;
    }

    internal sealed class TrayItem
    {
        public Glyph Glyph;
        public Tone Tone;
        public string Text = "";
    }

    internal sealed class PitPanel
    {
        /// <summary>Class position on rejoining; 0 outside a race, where race order means nothing.</summary>
        public int Position;
        public bool Traffic;
        public string BehindNumber = "", AheadNumber = "";
        public float BehindGap = float.NaN, AheadGap = float.NaN;
        public bool BehindTight, AheadTight;
        /// <summary>Lane or stop time is still a default, so the gaps are estimates.</summary>
        public bool Guess;
    }

    /// <summary>Shared gap text for the rejoin panel and the pit map, so the two never disagree.</summary>
    internal static class PitText
    {
        public static string Gap(float g, bool behind, bool guess)
        {
            if (float.IsNaN(g)) return "--";
            return (guess ? "~" : "") + (behind ? "-" : "+") + g.ToString("0.0", CultureInfo.InvariantCulture);
        }
    }

    internal sealed class StripFrame
    {
        public readonly List<EventCard> Cards = new List<EventCard>();
        public readonly List<TrayItem> Tray = new List<TrayItem>();
        public PitPanel Pit;
        public bool Visible;
    }

    /// <summary>What the engine reads each tick, beyond the conditions themselves.</summary>
    internal sealed class StripInputs
    {
        public Conditions Conditions;
        public bool PitShow;
        public RejoinPrediction Prediction;
        public bool PitGuess;
        public bool IncidentsEnabled = true;
        public double PitHideDelaySec = 8;
    }

    /// <summary>
    /// Turns the conditions into event cards. Everything fires on a change, with hysteresis
    /// and cooldowns, so a value sitting on a threshold cannot flicker. Pure logic: time is
    /// passed in, so it runs the same in tests as live.
    /// </summary>
    internal sealed class StripEvents
    {
        public const int MaxCards = 3;
        public const long WarnCardMs = 10000, InfoCardMs = 6000, RainCardMs = 8000, IncidentCardMs = 5000;
        public const long CooldownMs = 60000, CrosswindCooldownMs = 300000, GripCooldownMs = 120000;
        public const long HideHoldMs = 1500, WetnessHoldMs = 30000;
        public const double BoxFuelLaps = 1.3, TrafficGapSec = 2.5, TrafficOffSec = 3.0;
        public const long TrafficHoldMs = 500;
        public const double TyreFadeOn = 75, TyreFadeOff = 80, TyreDone = 55;
        public const double GripDropPoints = 5, CrosswindMs = 8.0, StoppedMs = 1.4;
        public const long GripWindowMs = 180000, GripSampleMs = 5000;
        public const int IncidentMargin = 4;

        private sealed class Active
        {
            public EventCard Card;
            public long Since;
            public long ExpireAt = long.MaxValue;   // transient cards end here
            public long TrayAt = long.MaxValue;     // warnings leave the card row here
            public TrayItem Tray;                   // shown once TrayAt passes, while active
        }

        /// <summary>A boolean with separate on and off delays.</summary>
        private sealed class Latch
        {
            public bool On;
            private long _pendingSince = -1;

            public bool Update(bool raw, long now, long onMs, long offMs)
            {
                if (raw == On) { _pendingSince = -1; return On; }
                if (_pendingSince < 0) _pendingSince = now;
                if (now - _pendingSince >= (raw ? onMs : offMs)) { On = raw; _pendingSince = -1; }
                return On;
            }

            public void Reset() { On = false; _pendingSince = -1; }
        }

        private readonly Dictionary<string, Active> _active = new Dictionary<string, Active>();
        private readonly Dictionary<string, long> _lastFired = new Dictionary<string, long>();
        private readonly Latch _box = new Latch(), _short = new Latch(), _hot = new Latch(), _cold = new Latch(),
                               _tyreFade = new Latch(), _rain = new Latch(), _cross = new Latch(), _traffic = new Latch();
        private readonly List<KeyValuePair<long, double>> _grip = new List<KeyValuePair<long, double>>();
        private bool _pitShown;
        private int _instance, _lastIncidents = -1, _incidentBase = -1, _stableWet = -1, _pendingWet = -1;
        private long _pendingWetSince, _visibleUntil, _pitUntil;
        private bool _seen, _tyreDone, _lastEstimated, _rainInit;

        public void Reset()
        {
            _active.Clear(); _lastFired.Clear(); _grip.Clear();
            foreach (var l in new[] { _box, _short, _hot, _cold, _tyreFade, _rain, _cross, _traffic }) l.Reset();
            _lastIncidents = _incidentBase = _stableWet = _pendingWet = -1;
            _visibleUntil = _pitUntil = 0;
            _pitShown = false;
            _seen = _tyreDone = _lastEstimated = _rainInit = false;
        }

        public StripFrame Update(StripInputs input, long now)
        {
            var f = new StripFrame();
            var c = input.Conditions;
            if (c == null || !c.Valid) { Reset(); return f; }

            Critical(c, now);
            Warnings(c, input, now);
            Infos(c, now);
            _seen = true;

            // Pit lane: the rejoin panel replaces the cards for the whole run.
            if (input.PitShow) _pitUntil = now + (long)(Math.Max(0, input.PitHideDelaySec) * 1000);
            if (now < _pitUntil && input.Prediction != null && input.Prediction.Valid)
                f.Pit = BuildPit(input.Prediction, c.IsRace, input.PitGuess, now);
            else _pitShown = false;

            Expire(now);
            Compose(c, now, f);

            bool any = f.Cards.Count > 0 || f.Tray.Count > 0 || f.Pit != null;
            if (any) _visibleUntil = now + HideHoldMs;
            f.Visible = any || now < _visibleUntil;
            return f;
        }

        // ---- Critical: stays until the cause is fixed ----

        private void Critical(Conditions c, long now)
        {
            bool box = _box.Update(c.IsRace && c.HasFuel && c.FuelLaps < BoxFuelLaps && c.LapsRemaining > 1 && !c.OnPitRoad,
                                   now, 1000, 3000);
            Sticky("box", box, now, Tier.Critical, Glyph.Pit, Tone.Neutral, "BOX", "this lap", "");

            bool shortFuel = _short.Update(c.IsRace && c.FuelShort && c.FuelSavePerLap > 0f && !c.OnPitRoad, now, 2000, 5000);
            float save = c.Metric ? c.FuelSavePerLap : c.FuelSavePerLap * 0.264172f;
            Sticky("fuel", shortFuel && !box, now, Tier.Critical, Glyph.Fuel, Tone.Neutral, "SAVE",
                   save.ToString("0.00", CultureInfo.InvariantCulture), c.Metric ? "L/lap" : "gal/lap");

            bool limit = c.IncidentLimit > 0 && c.Incidents >= 0 && c.Incidents >= c.IncidentLimit - IncidentMargin;
            Sticky("inclimit", limit, now, Tier.Critical, Glyph.Incident, Tone.Neutral, "INC",
                   c.Incidents + " / " + c.IncidentLimit, "limit");
        }

        // ---- Warning: 10 s as a card, then the tray while still true ----

        private void Warnings(Conditions c, StripInputs input, long now)
        {
            // New incident: announced each time, no cooldown, no tray.
            if (c.Incidents >= 0)
            {
                if (_lastIncidents >= 0 && c.Incidents > _lastIncidents && input.IncidentsEnabled)
                {
                    Active a;
                    if (!_active.TryGetValue("inc", out a)) _incidentBase = _lastIncidents;
                    Fire("inc", now, Tier.Warning, Glyph.Incident, Tone.Warn, "INC",
                                    "+" + (c.Incidents - _incidentBase), c.Incidents + "x");
                    _active["inc"].ExpireAt = now + IncidentCardMs;
                }
                _lastIncidents = c.Incidents;
            }

            // Tyres: fading below 75 % (back above 80 % clears it), re-announced once below 55 %.
            if (c.HasTyreLife)
            {
                double t = c.TyreLifePercent;
                bool was = _tyreFade.On;
                bool fade = _tyreFade.Update(was ? t < TyreFadeOff : t < TyreFadeOn, now, 0, 2000);
                string pct = t.ToString("0", CultureInfo.InvariantCulture);
                if (fade && (!was || (!_tyreDone && t < TyreDone)))
                {
                    if (t < TyreDone) _tyreDone = true;
                    Fire("tyres", now, Tier.Warning, Glyph.Tyre, Tone.Warn, "TYRES", pct, _tyreDone ? "% · pit soon" : "%");
                }
                if (!fade) { _active.Remove("tyres"); _tyreDone = false; }
                Active ta;
                if (_active.TryGetValue("tyres", out ta))
                {
                    ta.Card.Value = pct;
                    ta.Tray = new TrayItem { Glyph = Glyph.Tyre, Tone = Tone.Warn, Text = pct + "%" };
                }
            }

            // Grip falling 5+ points against the best of the last 3 minutes.
            if (c.HasGrip)
            {
                if (_grip.Count == 0 || now - _grip[_grip.Count - 1].Key >= GripSampleMs)
                    _grip.Add(new KeyValuePair<long, double>(now, c.GripPercent));
                while (_grip.Count > 0 && now - _grip[0].Key > GripWindowMs) _grip.RemoveAt(0);
                double best = c.GripPercent;
                foreach (var g in _grip) if (g.Value > best) best = g.Value;
                double drop = best - c.GripPercent;
                if (drop >= GripDropPoints && Ready("grip", now, GripCooldownMs))
                {
                    Fire("grip", now, Tier.Warning, Glyph.Trend, Tone.Warn, "GRIP",
                         "-" + drop.ToString("0", CultureInfo.InvariantCulture), "3 min");
                    _active["grip"].ExpireAt = now + WarnCardMs;
                    _grip.Clear();
                }
            }

            // Track out of the grip model's window, with 1 degree of hysteresis.
            if (c.HasGrip)
            {
                double tt = c.TrackTemp;
                bool hotWas = _hot.On, coldWas = _cold.On;
                bool hot = _hot.Update(hotWas ? tt > GripModel.TrackIdealHighC - 1 : tt > GripModel.TrackIdealHighC, now, 0, 0);
                bool cold = _cold.Update(coldWas ? tt < GripModel.TrackIdealLowC + 1 : tt < GripModel.TrackIdealLowC, now, 0, 0);
                TrackState("hot", hot, hotWas, now, c, Tone.Hot, "hot", "Hot");
                TrackState("cold", cold, coldWas, now, c, Tone.Cold, "cold", "Cold");
            }
        }

        private void TrackState(string id, bool on, bool was, long now, Conditions c, Tone tone, string unit, string tray)
        {
            if (on && !was && _seen && Ready(id, now, CooldownMs))
                Fire(id, now, Tier.Warning, Glyph.Thermo, tone, "TRACK", Deg(c, c.TrackTemp), unit);
            else if (on && !was)
                Fire(id, now - WarnCardMs, Tier.Warning, Glyph.Thermo, tone, "TRACK", Deg(c, c.TrackTemp), unit); // already true at start: tray only
            if (!on) _active.Remove(id);
            Active a;
            if (_active.TryGetValue(id, out a))
            {
                a.Card.Value = Deg(c, c.TrackTemp);
                a.Tray = new TrayItem { Glyph = Glyph.Thermo, Tone = tone, Text = tray };
            }
        }

        // ---- Info: a few seconds, then gone ----

        private void Infos(Conditions c, long now)
        {
            bool rainWas = _rain.On;
            bool rain = _rain.Update(c.Precipitation > 0.001f, now, 3000, 10000);
            if (!_rainInit) { _rainInit = true; }
            else if (rain != rainWas && Ready("rain", now, CooldownMs))
            {
                Fire("rain", now, Tier.Info, Glyph.Drop, Tone.Wet, "RAIN", rain ? "starting" : "stopped", "");
                _active["rain"].ExpireAt = now + RainCardMs;
            }

            // Wetness: one step that holds 30 s.
            if (c.TrackWetness > 0)
            {
                if (_stableWet < 0) _stableWet = c.TrackWetness;
                else if (c.TrackWetness != _stableWet)
                {
                    if (c.TrackWetness != _pendingWet) { _pendingWet = c.TrackWetness; _pendingWetSince = now; }
                    else if (now - _pendingWetSince >= WetnessHoldMs)
                    {
                        bool wetter = c.TrackWetness > _stableWet;
                        _stableWet = c.TrackWetness; _pendingWet = -1;
                        Fire("wet", now, Tier.Info, Glyph.Drop, Tone.Wet, wetter ? "WETTER" : "DRYING", c.WetnessShort, "");
                        _active["wet"].ExpireAt = now + InfoCardMs;
                    }
                }
                else _pendingWet = -1;
            }

            // Crosswind: the side-on part of the wind, rising edge only.
            double cross = Math.Abs(Math.Sin(c.WindRelativeToCar)) * c.WindSpeedMs;
            bool crossWas = _cross.On;
            bool strong = _cross.Update(crossWas ? cross > CrosswindMs * 0.8 : cross >= CrosswindMs, now, 1000, 3000);
            if (strong && !crossWas && Ready("wind", now, CrosswindCooldownMs))
            {
                Fire("wind", now, Tier.Info, Glyph.Wind, Tone.Neutral, "CROSSWIND",
                     c.WindSpeedDisplay.ToString("0", CultureInfo.InvariantCulture), c.WindUnit);
                _active["wind"].ExpireAt = now + InfoCardMs;
            }

            // A timed race switching to a counted finish.
            if (c.IsRace && c.LapsRemaining >= 0)
            {
                if (_lastEstimated && !c.LapsAreEstimated)
                {
                    Fire("laps", now, Tier.Info, Glyph.Flag, Tone.Neutral, "LAPS",
                         c.LapsRemaining.ToString(CultureInfo.InvariantCulture), "fixed");
                    _active["laps"].ExpireAt = now + InfoCardMs;
                }
                _lastEstimated = c.LapsAreEstimated;
            }
        }

        // ---- Plumbing ----

        private void Sticky(string id, bool on, long now, Tier tier, Glyph g, Tone tone, string label, string value, string unit)
        {
            Active a;
            if (!on) { _active.Remove(id); return; }
            if (_active.TryGetValue(id, out a)) { a.Card.Value = value; a.Card.Unit = unit; return; }
            Fire(id, now, tier, g, tone, label, value, unit);
        }

        private EventCard Fire(string id, long now, Tier tier, Glyph g, Tone tone, string label, string value, string unit)
        {
            var card = new EventCard { Id = id, Tier = tier, Glyph = g, Tone = tone, Label = label, Value = value, Unit = unit, Instance = ++_instance };
            var a = new Active { Card = card, Since = now };
            if (tier == Tier.Warning) a.TrayAt = now + WarnCardMs;
            if (tier == Tier.Info) a.ExpireAt = now + InfoCardMs;
            _active[id] = a;
            _lastFired[id] = now;
            return card;
        }

        private bool Ready(string id, long now, long cooldown)
        {
            long t;
            return !_lastFired.TryGetValue(id, out t) || now - t >= cooldown;
        }

        private void Expire(long now)
        {
            var gone = new List<string>();
            foreach (var kv in _active) if (now >= kv.Value.ExpireAt) gone.Add(kv.Key);
            foreach (var id in gone) _active.Remove(id);
        }

        private void Compose(Conditions c, long now, StripFrame f)
        {
            var cards = new List<Active>();
            var tray = new List<Active>();
            foreach (var a in _active.Values)
            {
                if (now >= a.TrayAt) { if (a.Tray != null) tray.Add(a); }
                else cards.Add(a);
            }

            // Briefing while stopped or under caution: the full picture, as info cards.
            if (f.Pit == null && (c.Caution || c.Speed < StoppedMs))
            {
                cards.Add(new Active { Since = long.MinValue, Card = new EventCard { Id = "brief-sky", Tier = Tier.Info, Glyph = Glyph.Flag,
                    Label = c.Caution ? "CAUTION" : "CONDITIONS", Value = c.WetnessShort + " · " + c.SkiesText } });
                cards.Add(new Active { Since = long.MinValue, Card = new EventCard { Id = "brief-track", Tier = Tier.Info, Glyph = Glyph.Thermo,
                    Label = "TRACK", Value = Deg(c, c.TrackTemp),
                    Unit = "window " + Deg(c, (float)GripModel.TrackIdealLowC) + "–" + Deg(c, (float)GripModel.TrackIdealHighC) } });
            }

            cards.Sort((a, b) => a.Card.Tier != b.Card.Tier ? a.Card.Tier.CompareTo(b.Card.Tier) : b.Since.CompareTo(a.Since));
            if (f.Pit == null)
                for (int i = 0; i < cards.Count && f.Cards.Count < MaxCards; i++) f.Cards.Add(cards[i].Card);

            foreach (var id in new[] { "hot", "cold", "tyres" })
                foreach (var a in tray) if (a.Card.Id == id) f.Tray.Add(a.Tray);
            if (c.IsWet) f.Tray.Add(new TrayItem { Glyph = Glyph.Drop, Tone = Tone.Wet, Text = c.WetnessShort });
        }

        private PitPanel BuildPit(RejoinPrediction p, bool isRace, bool guess, long now)
        {
            // Gaps and the verdict come from cars on the road; race order says nothing about
            // traffic, and in practice it says nothing at all.
            var pit = new PitPanel
            {
                Position = isRace ? p.ClassPosition : 0,
                BehindNumber = p.TrafficBehindNumber ?? "", BehindGap = p.TrafficBehindGap,
                AheadNumber = p.TrafficAheadNumber ?? "", AheadGap = p.TrafficAheadGap,
                Guess = guess
            };
            // On under 2.5 s, off over 3.0 s, and each change must hold half a second.
            double limit = _traffic.On ? TrafficOffSec : TrafficGapSec;
            pit.BehindTight = !float.IsNaN(pit.BehindGap) && pit.BehindGap < limit;
            pit.AheadTight = !float.IsNaN(pit.AheadGap) && pit.AheadGap < limit;
            // The first frame shows the real verdict at once; only later changes wait.
            if (!_pitShown) { _traffic.Reset(); _traffic.On = pit.BehindTight || pit.AheadTight; }
            _pitShown = true;
            pit.Traffic = _traffic.Update(pit.BehindTight || pit.AheadTight, now, TrafficHoldMs, TrafficHoldMs);
            if (!pit.Traffic) pit.BehindTight = pit.AheadTight = false;
            return pit;
        }

        private static string Deg(Conditions c, float celsius)
        {
            float v = c.Metric ? celsius : celsius * 9f / 5f + 32f;
            return v.ToString("0", CultureInfo.InvariantCulture) + "°";
        }
    }
}
