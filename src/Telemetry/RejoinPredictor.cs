using System;
using System.Collections.Generic;

namespace RelativePlus.Telemetry
{
    /// <summary>One car as the map and the rejoin maths need it.</summary>
    internal sealed class MapCar
    {
        public int CarIdx;
        public int ClassId;
        public string CarNumber = "";
        public int Lap;
        public float Pct;
        public float Est;
        public bool OnPitRoad;
        public bool IsSelf;
        public uint ClassColor;   // 0xRRGGBB, 0 when the sim gave none
    }

    internal sealed class RejoinPrediction
    {
        public bool Valid;

        /// <summary>Where on track, as lap fraction, we would be now had the time already been lost.</summary>
        public float RingPct;

        /// <summary>Class position we would hold on rejoining.</summary>
        public int ClassPosition;

        public string AheadNumber = "";
        public float AheadGap = float.NaN;   // seconds, positive
        public string BehindNumber = "";
        public float BehindGap = float.NaN;  // seconds, positive
    }

    /// <summary>
    /// Projects where we rejoin after losing timeLost seconds against the field. Every car of
    /// our class is assumed to keep circulating at class pace, so a car less than timeLost
    /// behind us now is ahead of us when we come out.
    /// </summary>
    internal static class RejoinPredictor
    {
        /// <param name="timeLost">Seconds lost from here to the pit exit line versus staying on track.</param>
        public static RejoinPrediction Predict(List<MapCar> cars, EstCurve curve, float timeLost)
        {
            var result = new RejoinPrediction();
            if (cars == null || curve == null) return result;

            MapCar self = null;
            foreach (var c in cars) if (c.IsSelf) { self = c; break; }
            if (self == null || self.Lap < 0) return result;

            float lap = curve.LapTime;
            double selfProg = Progress(self, lap);

            int ahead = 0;
            double bestAhead = double.MaxValue, bestBehind = double.MaxValue;
            foreach (var c in cars)
            {
                if (c.IsSelf || c.ClassId != self.ClassId || c.Lap < 0) continue;

                // Positive: this car is in front of us when we rejoin.
                double gap = Progress(c, lap) + timeLost - selfProg;
                if (gap > 0)
                {
                    ahead++;
                    if (gap < bestAhead) { bestAhead = gap; result.AheadNumber = c.CarNumber; }
                }
                else if (-gap < bestBehind)
                {
                    bestBehind = -gap;
                    result.BehindNumber = c.CarNumber;
                }
            }

            result.ClassPosition = ahead + 1;
            if (bestAhead < double.MaxValue) result.AheadGap = (float)bestAhead;
            if (bestBehind < double.MaxValue) result.BehindGap = (float)bestBehind;
            result.RingPct = curve.PctAt(self.Est - timeLost);
            result.Valid = true;
            return result;
        }

        /// <summary>Race distance covered, in seconds of class pace: whole laps plus time into this one.</summary>
        public static double Progress(MapCar c, float lapTime)
        {
            return c.Lap * (double)lapTime + c.Est;
        }

        /// <summary>
        /// Time lost from now to the exit line while on track: lane loss plus the stop. On pit
        /// road it is what is left of both, less the track time from here to the exit line.
        /// </summary>
        public static float TimeLost(bool onPitRoad, float laneLoss, float laneTransit,
                                     float service, double laneElapsed, double stallElapsed,
                                     bool serviceDone, float trackTimeToExit)
        {
            if (!onPitRoad || laneElapsed < 0) return laneLoss + service;

            double moving = laneElapsed - Math.Max(0, stallElapsed);
            double laneLeft = Math.Max(0, laneTransit - moving);
            double serviceLeft = serviceDone ? 0 : Math.Max(0, service - Math.Max(0, stallElapsed));
            return (float)(laneLeft + serviceLeft - trackTimeToExit);
        }
    }
}
