using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace RelativePlus.Telemetry
{
    /// <summary>
    /// Learns, per track, where pit road starts and ends, how long the lane takes to drive
    /// excluding the stop, and the exit loss: time given away from the exit line until the
    /// car is back at race pace. Every car feeds it; garage spawns teach the exit side only.
    /// </summary>
    internal sealed class PitLossModel
    {
        // irsdk_TrkLoc values.
        public const int SurfNotInWorld = -1;
        public const int SurfInPitStall = 1;
        public const int SurfOnTrack = 3;

        private const int MaxSamples = 15;

        /// <summary>Race-pace seconds after merging onto the track at which the exit loss is read.</summary>
        public const float ExitWindow = 15f;

        private sealed class CarState
        {
            public bool WasOnPit;
            public bool Valid;          // entered from the track, so the lane run is real
            public double EntryTime;
            public float EntryPct;
            public double StallTime;
            public double LastTime;

            // Exit loss measurement, from the exit line until ExitWindow after merging.
            public bool Tracking;
            public double LineTime, MergeTime, MoveTime;
            public float LineEst, MergeEst, LastPct;
            public bool Merged;
        }

        private readonly Dictionary<int, CarState> _cars = new Dictionary<int, CarState>();
        private readonly List<float> _transit = new List<float>();
        private readonly List<float> _ownTransit = new List<float>();
        private readonly List<float> _entry = new List<float>();
        private readonly List<float> _exit = new List<float>();
        private readonly List<float> _exitLoss = new List<float>();
        private readonly List<float> _ownExitLoss = new List<float>();
        private readonly List<float> _launch = new List<float>();
        private float _savedTransit = -1f, _savedEntry = -1f, _savedExit = -1f;
        private float _savedExitLoss = float.NaN, _savedLaunch = -1f;
        private int _savedCount;

        private readonly string _path;
        private string _trackKey = "";

        public PitLossModel(string path) { _path = path; }

        public string TrackKey { get { return _trackKey; } }

        /// <summary>Switches track, loading what was learned there before.</summary>
        public void SetTrack(string key)
        {
            if (key == _trackKey) return;
            _trackKey = key ?? "";
            _cars.Clear();
            _transit.Clear(); _ownTransit.Clear(); _entry.Clear(); _exit.Clear();
            _exitLoss.Clear(); _ownExitLoss.Clear(); _launch.Clear();
            _savedTransit = _savedEntry = _savedExit = _savedLaunch = -1f;
            _savedExitLoss = float.NaN;
            _savedCount = 0;
            LoadTrack();
        }

        /// <summary>Forgets in-progress stops, e.g. on a session change, but keeps what was learned.</summary>
        public void ResetCars() { _cars.Clear(); }

        /// <summary>Feeds one car's state for this tick; est is CarIdxEstTime and classLap its class lap.</summary>
        public void Update(int carIdx, bool isSelf, bool onPitRoad, int surface,
                           float pct, float est, float classLap, double sessionTime)
        {
            CarState st;
            if (!_cars.TryGetValue(carIdx, out st))
            {
                // First sight: take the current state as given, never as a transition.
                _cars[carIdx] = new CarState { WasOnPit = onPitRoad, LastTime = sessionTime };
                return;
            }

            double dt = sessionTime - st.LastTime;
            st.LastTime = sessionTime;
            if (st.Tracking) TrackExit(st, isSelf, onPitRoad, surface, pct, est, classLap, sessionTime, dt);

            if (onPitRoad && !st.WasOnPit)
            {
                // A spawn into the box arrives from NotInWorld straight into the stall.
                st.Valid = surface != SurfInPitStall && surface != SurfNotInWorld && pct >= 0f;
                st.EntryTime = sessionTime;
                st.EntryPct = pct;
                st.StallTime = 0;
            }
            else if (onPitRoad && st.Valid)
            {
                if (surface == SurfNotInWorld || pct < 0f || dt > 1.0) st.Valid = false;
                else if (surface == SurfInPitStall) st.StallTime += dt;
            }
            else if (!onPitRoad && st.WasOnPit)
            {
                // Any drive out counts for the exit side, a garage spawn included.
                if (surface != SurfNotInWorld && pct >= 0f && dt < 1.0)
                {
                    Push(_exit, pct);
                    st.Tracking = true; st.Merged = false;
                    st.LineTime = st.MoveTime = sessionTime; st.LineEst = est; st.LastPct = pct;

                    double transit = sessionTime - st.EntryTime - st.StallTime;
                    if (st.Valid && transit > 3 && transit < 300)
                    {
                        Push(_transit, (float)transit);
                        if (isSelf) Push(_ownTransit, (float)transit);
                        Push(_entry, st.EntryPct);
                    }
                    Save();
                }
                st.Valid = false;
            }

            st.WasOnPit = onPitRoad;
        }

        /// <summary>
        /// Follows a car from the exit line until it has run ExitWindow at race pace after
        /// merging, then records how far behind a race-pace car it fell. A car that stops,
        /// goes back in, leaves the world or never merges gives no sample.
        /// </summary>
        private void TrackExit(CarState st, bool isSelf, bool onPitRoad, int surface, float pct,
                               float est, float classLap, double now, double dt)
        {
            if (onPitRoad || surface == SurfNotInWorld || pct < 0f || dt > 1.0 || classLap <= 1f
                || now - st.LineTime > 60) { st.Tracking = false; return; }

            if (Math.Abs(pct - st.LastPct) > 1e-5f) { st.MoveTime = now; st.LastPct = pct; }
            if (now - st.MoveTime > 1.5) { st.Tracking = false; return; }   // parked, e.g. waiting for a gap

            if (!st.Merged)
            {
                if (surface != SurfOnTrack) return;
                st.Merged = true; st.MergeTime = now; st.MergeEst = est;
            }

            float sinceMerge = Wrap(est - st.MergeEst, classLap);
            if (sinceMerge < ExitWindow) return;

            st.Tracking = false;
            float race = Wrap(est - st.LineEst, classLap);
            float loss = (float)(now - st.LineTime) - race;
            if (loss < -5f || loss > 20f) return;
            Push(_exitLoss, loss);
            if (isSelf) Push(_ownExitLoss, loss);
            Save();
        }

        private static float Wrap(float d, float lap)
        {
            if (d < -lap * 0.5f) d += lap;
            return d;
        }

        /// <summary>Records our own launch overhead: drive time from standstill to the line less distance at the limit.</summary>
        public void AddLaunch(float seconds)
        {
            if (seconds <= 0f || seconds > 3f) return;
            Push(_launch, seconds);
            Save();
        }

        /// <summary>Seconds spent stationary in the current stop, or -1 when the car is not in one.</summary>
        public double StallElapsed(int carIdx)
        {
            CarState st;
            if (!_cars.TryGetValue(carIdx, out st) || !st.WasOnPit) return -1;
            return st.StallTime;
        }

        /// <summary>Seconds since the car crossed onto pit road, or -1.</summary>
        public double LaneElapsed(int carIdx, double sessionTime)
        {
            CarState st;
            if (!_cars.TryGetValue(carIdx, out st) || !st.WasOnPit || !st.Valid) return -1;
            return sessionTime - st.EntryTime;
        }

        /// <summary>Lane drive time with the stop excluded. Own stops win over the field's.</summary>
        public float LaneTransit
        {
            get
            {
                if (_ownTransit.Count > 0) return Median(_ownTransit);
                if (_transit.Count > 0) return Median(_transit);
                return _savedTransit;
            }
        }

        public float EntryPct { get { return _entry.Count > 0 ? Median(_entry) : _savedEntry; } }
        public float ExitPct { get { return _exit.Count > 0 ? Median(_exit) : _savedExit; } }

        /// <summary>Seconds lost from the exit line until back at race pace; NaN until measured. Own exits win.</summary>
        public float ExitLoss
        {
            get
            {
                if (_ownExitLoss.Count > 0) return Median(_ownExitLoss);
                if (_exitLoss.Count > 0) return Median(_exitLoss);
                return _savedExitLoss;
            }
        }

        /// <summary>Our launch overhead in seconds; -1 until measured.</summary>
        public float Launch { get { return _launch.Count > 0 ? Median(_launch) : _savedLaunch; } }

        /// <summary>True once at least one real stop has been timed here, this session or before.</summary>
        public bool IsLearned { get { return LaneTransit > 0f && EntryPct >= 0f && ExitPct >= 0f; } }

        public int SampleCount { get { return _savedCount + _transit.Count; } }

        /// <summary>
        /// Time lost driving the lane rather than the track, for a class with this curve.
        /// Uses the fallback when nothing is learned yet.
        /// </summary>
        public float LaneLoss(EstCurve curve, float fallback)
        {
            if (!IsLearned || curve == null) return fallback;
            float racing = curve.Between(EntryPct, ExitPct);
            return Math.Max(0f, LaneTransit - racing);
        }

        private static void Push(List<float> list, float v)
        {
            list.Add(v);
            if (list.Count > MaxSamples) list.RemoveAt(0);
        }

        /// <summary>Median, so one stop with a drive-through or a spin does not drag the figure.</summary>
        public static float Median(List<float> values)
        {
            var copy = new List<float>(values);
            copy.Sort();
            int n = copy.Count;
            if (n == 0) return -1f;
            return n % 2 == 1 ? copy[n / 2] : 0.5f * (copy[n / 2 - 1] + copy[n / 2]);
        }

        // ---- Persistence: one line per track, "key|entry|exit|transit|count|exitLoss|launch" ----

        private Dictionary<string, string> ReadAll()
        {
            var all = new Dictionary<string, string>(StringComparer.Ordinal);
            try
            {
                if (string.IsNullOrEmpty(_path) || !File.Exists(_path)) return all;
                foreach (string line in File.ReadAllLines(_path))
                {
                    int bar = line.IndexOf('|');
                    if (bar > 0) all[line.Substring(0, bar)] = line;
                }
            }
            catch (Exception) { }
            return all;
        }

        private void LoadTrack()
        {
            if (_trackKey.Length == 0) return;
            string line;
            if (!ReadAll().TryGetValue(_trackKey, out line)) return;
            string[] f = line.Split('|');
            if (f.Length < 5) return;
            _savedEntry = ParseF(f[1]);
            _savedExit = ParseF(f[2]);
            _savedTransit = ParseF(f[3]);
            int.TryParse(f[4], out _savedCount);
            if (f.Length >= 7)
            {
                float loss;
                if (float.TryParse(f[5], NumberStyles.Float, CultureInfo.InvariantCulture, out loss)) _savedExitLoss = loss;
                _savedLaunch = ParseF(f[6]);
            }
        }

        private void Save()
        {
            if (_trackKey.Length == 0 || string.IsNullOrEmpty(_path)) return;
            try
            {
                var all = ReadAll();
                all[_trackKey] = string.Join("|", new[]
                {
                    _trackKey, F(EntryPct), F(ExitPct), F(LaneTransit),
                    SampleCount.ToString(CultureInfo.InvariantCulture),
                    float.IsNaN(ExitLoss) ? "-" : F(ExitLoss), F(Launch)
                });
                var sb = new StringBuilder();
                foreach (string l in all.Values) sb.AppendLine(l);
                File.WriteAllText(_path, sb.ToString());
            }
            catch (Exception) { /* learning is best-effort */ }
        }

        private static string F(float v) { return v.ToString("0.#####", CultureInfo.InvariantCulture); }

        private static float ParseF(string s)
        {
            float v;
            return float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : -1f;
        }
    }
}
