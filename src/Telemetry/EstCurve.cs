using System;

namespace RelativePlus.Telemetry
{
    /// <summary>
    /// Maps lap fraction to a class's estimated time from the line (CarIdxEstTime), learned
    /// from every car of that class as it drives. Lets track distance and race time convert
    /// both ways, which a straight pct * lap gets wrong on tracks with slow and fast halves.
    /// </summary>
    internal sealed class EstCurve
    {
        public const int Nodes = 200;

        private readonly float[] _est = new float[Nodes];
        private readonly bool[] _has = new bool[Nodes];
        private float _lap;

        public EstCurve(float lapTime) { Reset(lapTime); }

        public float LapTime { get { return _lap; } }

        public void Reset(float lapTime)
        {
            _lap = lapTime > 1f ? lapTime : 90f;
            Array.Clear(_has, 0, Nodes);
        }

        /// <summary>Records one car's position; the sample is projected back to the node it is closest to.</summary>
        public void Add(float pct, float est)
        {
            if (pct < 0f || pct >= 1f || est < 0f || est > _lap * 1.5f) return;
            int n = (int)Math.Round(pct * Nodes);
            if (n >= Nodes) return;   // node 0 is the line itself, always 0
            float nodeEst = est - (pct - n / (float)Nodes) * _lap;
            if (nodeEst < 0f) return;
            _est[n] = nodeEst;
            _has[n] = true;
        }

        private float Node(int n)
        {
            if (n <= 0) return 0f;
            if (n >= Nodes) return _lap;
            return _has[n] ? _est[n] : n / (float)Nodes * _lap;
        }

        /// <summary>Estimated time from the line to this lap fraction.</summary>
        public float EstAt(float pct)
        {
            pct = Wrap01(pct);
            float f = pct * Nodes;
            int n = (int)f;
            float a = Node(n), b = Node(n + 1);
            if (b < a) b = a;   // a stale node must never make time run backwards
            return a + (b - a) * (f - n);
        }

        /// <summary>Lap fraction reached after this many seconds from the line, wrapping by lap.</summary>
        public float PctAt(float est)
        {
            est = est % _lap;
            if (est < 0f) est += _lap;

            float prev = 0f;
            for (int n = 1; n <= Nodes; n++)
            {
                float cur = Math.Max(prev, Node(n));
                if (est <= cur)
                {
                    float span = cur - prev;
                    float t = span > 1e-4f ? (est - prev) / span : 0f;
                    return ((n - 1) + t) / Nodes;
                }
                prev = cur;
            }
            return 0f;
        }

        /// <summary>Time to drive forward from one lap fraction to another, at race pace.</summary>
        public float Between(float fromPct, float toPct)
        {
            float d = EstAt(toPct) - EstAt(fromPct);
            if (d < 0f) d += _lap;
            return d;
        }

        public static float Wrap01(float p)
        {
            p = p % 1f;
            return p < 0f ? p + 1f : p;
        }
    }
}
