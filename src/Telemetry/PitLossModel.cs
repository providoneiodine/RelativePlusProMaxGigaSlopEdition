using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace RelativePlus.Telemetry
{
    /// <summary>
    /// Learns, per track, where pit road starts and ends and how long the lane takes to
    /// drive excluding the stop itself. Every car's real stops feed it; garage spawns and
    /// cars leaving the world are ignored, since both toggle OnPitRoad without a stop.
    /// </summary>
    internal sealed class PitLossModel
    {
        // irsdk_TrkLoc values.
        public const int SurfNotInWorld = -1;
        public const int SurfInPitStall = 1;

        private const int MaxSamples = 15;

        private sealed class CarState
        {
            public bool WasOnPit;
            public bool Valid;          // entered from the track, so the lane run is real
            public double EntryTime;
            public float EntryPct;
            public double StallTime;
            public double LastTime;
        }

        private readonly Dictionary<int, CarState> _cars = new Dictionary<int, CarState>();
        private readonly List<float> _transit = new List<float>();
        private readonly List<float> _ownTransit = new List<float>();
        private readonly List<float> _entry = new List<float>();
        private readonly List<float> _exit = new List<float>();
        private float _savedTransit = -1f, _savedEntry = -1f, _savedExit = -1f;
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
            _savedTransit = _savedEntry = _savedExit = -1f;
            _savedCount = 0;
            LoadTrack();
        }

        /// <summary>Forgets in-progress stops, e.g. on a session change, but keeps what was learned.</summary>
        public void ResetCars() { _cars.Clear(); }

        /// <summary>Feeds one car's state for this tick.</summary>
        public void Update(int carIdx, bool isSelf, bool onPitRoad, int surface,
                           float pct, double sessionTime)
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
                if (st.Valid && surface != SurfNotInWorld && pct >= 0f)
                {
                    double transit = sessionTime - st.EntryTime - st.StallTime;
                    if (transit > 3 && transit < 300)
                    {
                        Push(_transit, (float)transit);
                        if (isSelf) Push(_ownTransit, (float)transit);
                        Push(_entry, st.EntryPct);
                        Push(_exit, pct);
                        Save();
                    }
                }
                st.Valid = false;
            }

            st.WasOnPit = onPitRoad;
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

        // ---- Persistence: one line per track, "key|entry|exit|transit|count" ----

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
                    SampleCount.ToString(CultureInfo.InvariantCulture)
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
