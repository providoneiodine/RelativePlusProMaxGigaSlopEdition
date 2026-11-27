using System;
using System.Collections.Generic;

namespace RelativePlus.Telemetry
{
    /// <summary>
    /// Learns our burn per lap from fuel level at each line crossing. Laps that touched
    /// pit road or gained fuel are skipped, and the median of recent clean laps is used.
    /// </summary>
    internal sealed class FuelTracker
    {
        /// <summary>Clean laps the median is taken over.</summary>
        public const int Window = 5;

        private readonly List<float> _burns = new List<float>();
        private int _lap = -1;
        private float _fuelAtStart = -1f;
        private bool _dirty;

        public void Reset()
        {
            _burns.Clear();
            _lap = -1;
            _fuelAtStart = -1f;
            _dirty = false;
        }

        /// <summary>Feeds one tick of our own car.</summary>
        public void Update(int lap, float fuel, bool onPitRoad)
        {
            if (lap < 0 || fuel < 0f) return;

            if (lap != _lap)
            {
                // Only a single forward step is a completed lap; anything else is a reset or a jump.
                if (lap == _lap + 1 && _fuelAtStart >= 0f && !_dirty)
                {
                    float burn = _fuelAtStart - fuel;
                    if (burn > 0.01f)
                    {
                        _burns.Add(burn);
                        if (_burns.Count > Window) _burns.RemoveAt(0);
                    }
                }
                // The first lap seen may have started before we were watching.
                _dirty = _lap < 0;
                _lap = lap;
                _fuelAtStart = fuel;
            }

            if (onPitRoad) _dirty = true;
            if (fuel > _fuelAtStart + 0.05f) _dirty = true;   // refuelled
        }

        /// <summary>Litres per lap, or -1 before a clean lap.</summary>
        public float BurnPerLap
        {
            get
            {
                if (_burns.Count == 0) return -1f;
                var s = new List<float>(_burns);
                s.Sort();
                int n = s.Count;
                return n % 2 == 1 ? s[n / 2] : (s[n / 2 - 1] + s[n / 2]) / 2f;
            }
        }

        public int Samples { get { return _burns.Count; } }

        /// <summary>
        /// Litres per lap to save to cover <paramref name="lapsNeeded"/> on what is aboard.
        /// Zero when it already reaches, -1 when unknown.
        /// </summary>
        public static float SaveToReach(float fuel, float burn, double lapsNeeded)
        {
            if (burn <= 0f || lapsNeeded <= 0) return -1f;
            double target = fuel / lapsNeeded;
            return (float)Math.Max(0.0, burn - target);
        }
    }
}
