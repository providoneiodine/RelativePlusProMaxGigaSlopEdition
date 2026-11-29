using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace RelativePlus.Telemetry
{
    /// <summary>
    /// Track shape as Points evenly spaced by lap fraction, normalised to fit a unit square.
    /// Index i sits at pct = i / Count, so a car is placed by interpolating between points.
    /// </summary>
    internal sealed class TrackShape
    {
        public const int Count = 400;
        public readonly float[] X = new float[Count];
        public readonly float[] Y = new float[Count];

        public void At(float pct, out float x, out float y)
        {
            float f = EstCurve.Wrap01(pct) * Count;
            int a = (int)f % Count, b = (a + 1) % Count;
            float t = f - (int)f;
            x = X[a] + (X[b] - X[a]) * t;
            y = Y[a] + (Y[b] - Y[a]) * t;
        }
    }

    /// <summary>
    /// Records the track outline by dead reckoning our own car over one clean lap, since live
    /// telemetry has no world position. The loop is closed by spreading the end-point drift
    /// along the lap, then the result is cached to disk per track.
    /// </summary>
    internal sealed class TrackOutlineRecorder
    {
        private readonly string _dir;
        private string _trackKey = "";
        private TrackShape _shape;

        private bool _recording;
        private float _lastPct = -1f;
        private double _lastTime;
        private double _x, _y, _wx, _wy;
        private readonly List<double> _wxs = new List<double>();
        private readonly List<double> _wys = new List<double>();
        private readonly List<float> _pcts = new List<float>();
        private readonly List<double> _xs = new List<double>();
        private readonly List<double> _ys = new List<double>();
        private double _sideSum, _speedSum;

        public TrackOutlineRecorder(string dir) { _dir = dir; }

        /// <summary>The cached or freshly recorded shape, or null until one exists.</summary>
        public TrackShape Shape { get { return _shape; } }

        public bool IsRecording { get { return _recording; } }

        public void SetTrack(string key)
        {
            if (key == _trackKey) return;
            _trackKey = key ?? "";
            _shape = Load();
            Abort();
        }

        private void Abort()
        {
            _recording = false;
            _pcts.Clear(); _xs.Clear(); _ys.Clear(); _wxs.Clear(); _wys.Clear();
            _sideSum = _speedSum = 0;
        }

        /// <summary>
        /// Feeds our own car each tick. clean is false for anything that spoils the lap:
        /// pit road, off track, a tow, a replay.
        /// </summary>
        public void Update(float pct, double sessionTime, float velX, float velY, float yaw, bool clean)
        {
            if (_shape != null || _trackKey.Length == 0) { _lastPct = pct; return; }

            // A repeated telemetry line carries no new motion, so it is skipped rather than aborting.
            double dt = sessionTime - _lastTime;
            if (dt == 0 && pct == _lastPct) return;
            _lastTime = sessionTime;
            bool crossed = _lastPct > 0.9f && pct >= 0f && pct < 0.1f;
            float prevPct = _lastPct;
            _lastPct = pct;

            if (!clean || pct < 0f || dt <= 0 || dt > 0.25) { Abort(); return; }

            if (crossed)
            {
                if (_recording && _pcts.Count > 200) { Finish(); return; }
                Abort();
                _recording = true;
                _x = _y = _wx = _wy = 0;
            }
            if (!_recording) return;
            // Went backwards: spun or reset. The crossing tick wraps 0.99 to 0.01, so it is exempt.
            if (!crossed && pct < prevPct - 0.001f) { Abort(); return; }

            // VelocityX/Y are in the car's frame (forward, left), so rotate by heading.
            double c = Math.Cos(yaw), s = Math.Sin(yaw);
            _x += (c * velX - s * velY) * dt;
            _y += (s * velX + c * velY) * dt;
            _wx += velX * dt;
            _wy += velY * dt;
            _sideSum += Math.Abs(velY);
            _speedSum += Math.Abs(velX) + Math.Abs(velY);

            _pcts.Add(pct); _xs.Add(_x); _ys.Add(_y); _wxs.Add(_wx); _wys.Add(_wy);
        }

        private void Finish()
        {
            // In the car's frame sideways speed stays small; if it does not, the axes are
            // already world-aligned and the unrotated sum is the right one.
            bool bodyFrame = _speedSum <= 0 || _sideSum / _speedSum < 0.25;
            var shape = bodyFrame ? Build(_pcts, _xs, _ys) : Build(_pcts, _wxs, _wys);
            Abort();
            if (shape == null) return;
            _shape = shape;
            Save(shape);
        }

        /// <summary>Resamples a recorded lap by lap fraction, closes the loop and normalises it.</summary>
        public static TrackShape Build(List<float> pcts, List<double> xs, List<double> ys)
        {
            int n = pcts.Count;
            if (n < 50) return null;

            // Drift at the line, spread over the lap so start and end meet.
            double ex = xs[n - 1] - xs[0], ey = ys[n - 1] - ys[0];
            float span = pcts[n - 1] - pcts[0];
            if (span < 0.9f) return null;

            var shape = new TrackShape();
            int j = 0;
            for (int i = 0; i < TrackShape.Count; i++)
            {
                float p = i / (float)TrackShape.Count;
                while (j < n - 2 && pcts[j + 1] < p) j++;
                double t = pcts[j + 1] > pcts[j] ? (p - pcts[j]) / (pcts[j + 1] - pcts[j]) : 0;
                t = Math.Max(0, Math.Min(1, t));
                double x = xs[j] + (xs[j + 1] - xs[j]) * t;
                double y = ys[j] + (ys[j + 1] - ys[j]) * t;
                double k = (p - pcts[0]) / span;
                shape.X[i] = (float)(x - ex * k);
                shape.Y[i] = (float)(y - ey * k);
            }

            Normalise(shape);
            return shape;
        }

        /// <summary>Fits into 0..1 on the longer side, centred, with north up as recorded.</summary>
        private static void Normalise(TrackShape s)
        {
            float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
            for (int i = 0; i < TrackShape.Count; i++)
            {
                minX = Math.Min(minX, s.X[i]); maxX = Math.Max(maxX, s.X[i]);
                minY = Math.Min(minY, s.Y[i]); maxY = Math.Max(maxY, s.Y[i]);
            }
            float size = Math.Max(maxX - minX, maxY - minY);
            if (size <= 0) size = 1;
            float ox = (size - (maxX - minX)) / 2, oy = (size - (maxY - minY)) / 2;
            for (int i = 0; i < TrackShape.Count; i++)
            {
                s.X[i] = (s.X[i] - minX + ox) / size;
                // Screen y runs down, world y runs up.
                s.Y[i] = 1f - (s.Y[i] - minY + oy) / size;
            }
        }

        private string FilePath()
        {
            var sb = new StringBuilder();
            foreach (char ch in _trackKey) sb.Append(char.IsLetterOrDigit(ch) ? ch : '_');
            return Path.Combine(_dir, sb + ".track");
        }

        private TrackShape Load()
        {
            try
            {
                if (_trackKey.Length == 0) return null;
                string path = FilePath();
                if (!File.Exists(path)) return null;
                string[] lines = File.ReadAllLines(path);
                if (lines.Length < TrackShape.Count) return null;
                var s = new TrackShape();
                for (int i = 0; i < TrackShape.Count; i++)
                {
                    string[] f = lines[i].Split(',');
                    s.X[i] = float.Parse(f[0], CultureInfo.InvariantCulture);
                    s.Y[i] = float.Parse(f[1], CultureInfo.InvariantCulture);
                }
                return s;
            }
            catch (Exception) { return null; }
        }

        private void Save(TrackShape s)
        {
            try
            {
                Directory.CreateDirectory(_dir);
                var sb = new StringBuilder();
                for (int i = 0; i < TrackShape.Count; i++)
                    sb.Append(s.X[i].ToString("0.#####", CultureInfo.InvariantCulture)).Append(',')
                      .Append(s.Y[i].ToString("0.#####", CultureInfo.InvariantCulture)).AppendLine();
                File.WriteAllText(FilePath(), sb.ToString());
            }
            catch (Exception) { /* the shape still works this session */ }
        }
    }
}
