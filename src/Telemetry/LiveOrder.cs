using System;
using System.Collections.Generic;

namespace RelativePlus.Telemetry
{
    /// <summary>
    /// Live class order from distance run (lap + lap fraction), which moves mid-lap where
    /// CarIdxClassPosition only updates at the line. Cars that drop out of the world keep
    /// their last known distance, so a tow does not hand everyone behind a place.
    /// </summary>
    internal sealed class LiveOrder
    {
        private sealed class Car { public double Progress; public int ClassId; }

        private readonly Dictionary<int, Car> _cars = new Dictionary<int, Car>();

        public void Reset() { _cars.Clear(); }

        /// <summary>Feeds one car's raw lap and fraction; a negative fraction means not in the world.</summary>
        public void Update(int carIdx, int classId, int lap, float pct)
        {
            if (lap < 0 || pct < 0f) return;
            double raw = lap + pct;

            Car c;
            if (!_cars.TryGetValue(carIdx, out c))
            {
                _cars[carIdx] = new Car { Progress = raw, ClassId = classId };
                return;
            }

            // At the line the lap counter and the fraction can turn over on different ticks,
            // which reads as a one-lap jump. Only corrected near the line, so a tow is not.
            bool nearLine = pct < 0.1f || pct > 0.9f;
            double d = raw - c.Progress;
            if (nearLine && d > 0.5) raw -= 1.0;
            else if (nearLine && d < -0.5) raw += 1.0;

            c.Progress = raw;
            c.ClassId = classId;
        }

        /// <summary>1-based place in its class, or 0 when the car is unknown.</summary>
        public int ClassPosition(int carIdx)
        {
            Car me;
            if (!_cars.TryGetValue(carIdx, out me)) return 0;
            int ahead = 0;
            foreach (var kv in _cars)
            {
                if (kv.Key == carIdx || kv.Value.ClassId != me.ClassId) continue;
                if (kv.Value.Progress > me.Progress) ahead++;
            }
            return ahead + 1;
        }
    }
}
