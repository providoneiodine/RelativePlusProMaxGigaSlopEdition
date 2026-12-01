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

        /// <summary>Seconds this car is ahead of us (negative: behind) when we rejoin; NaN off the road.</summary>
        public float RejoinGap = float.NaN;
        /// <summary>Seconds until this car crosses the pit exit line; NaN off the road or with no exit learned.</summary>
        public float ToExit = float.NaN;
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

        /// <summary>
        /// Nearest cars on the road at the exit, any class and any lap, cars in the pit lane
        /// left out. This is traffic; the race-order neighbours above are not, since a lapped
        /// car or one of another class can be right on your bumper.
        /// </summary>
        public string TrafficAheadNumber = "";
        public float TrafficAheadGap = float.NaN;   // seconds, positive
        public string TrafficBehindNumber = "";
        public float TrafficBehindGap = float.NaN;  // seconds, positive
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
            Traffic(cars, self, curve, timeLost, result);
            if (bestAhead < double.MaxValue) result.AheadGap = (float)bestAhead;
            if (bestBehind < double.MaxValue) result.BehindGap = (float)bestBehind;
            result.RingPct = curve.PctAt(self.Est - timeLost);
            result.Valid = true;
            return result;
        }

        /// <summary>
        /// On-road neighbours at the exit. Positions are taken from lap fraction through our own
        /// curve, so other classes are measured in our time, and gaps wrap to half a lap.
        /// </summary>
        private static void Traffic(List<MapCar> cars, MapCar self, EstCurve curve, float timeLost, RejoinPrediction result)
        {
            float lap = curve.LapTime;
            if (lap <= 0f) return;
            double selfT = curve.EstAt(self.Pct);
            double bestAhead = double.MaxValue, bestBehind = double.MaxValue;
            foreach (var c in cars)
            {
                if (c.IsSelf || c.OnPitRoad || c.Pct < 0f) continue;
                double gap = RoadGap(curve, selfT, c.Pct, timeLost);
                if (gap > 0) { if (gap < bestAhead) { bestAhead = gap; result.TrafficAheadNumber = c.CarNumber; } }
                else if (-gap < bestBehind) { bestBehind = -gap; result.TrafficBehindNumber = c.CarNumber; }
            }
            if (bestAhead < double.MaxValue) result.TrafficAheadGap = (float)bestAhead;
            if (bestBehind < double.MaxValue) result.TrafficBehindGap = (float)bestBehind;
        }

        /// <summary>Seconds a car at pct is ahead of us at the exit, wrapped to (-lap/2, lap/2].</summary>
        public static double RoadGap(EstCurve curve, double selfT, float pct, float timeLost)
        {
            float lap = curve.LapTime;
            double gap = curve.EstAt(pct) + timeLost - selfT;
            return gap - Math.Floor(gap / lap + 0.5) * lap;
        }

        /// <summary>Race distance covered, in seconds of class pace: whole laps plus time into this one.</summary>
        public static double Progress(MapCar c, float lapTime)
        {
            return c.Lap * (double)lapTime + c.Est;
        }

        /// <summary>
        /// Time lost versus a race-pace car, read once we are back up to speed after the exit.
        /// On track it is lane loss, stop and exit loss; on pit road before the stop it is what
        /// is left of lane and stop, less the track time from here to the exit line.
        /// </summary>
        public static float TimeLost(bool onPitRoad, float laneLoss, float laneTransit,
                                     float service, double laneElapsed, double stallElapsed,
                                     float trackTimeToExit, float exitLoss)
        {
            if (!onPitRoad || laneElapsed < 0) return laneLoss + service + exitLoss;

            double moving = laneElapsed - Math.Max(0, stallElapsed);
            double laneLeft = Math.Max(0, laneTransit - moving);
            double serviceLeft = Math.Max(0, service - Math.Max(0, stallElapsed));
            return (float)(laneLeft + serviceLeft - trackTimeToExit + exitLoss);
        }

        /// <summary>
        /// Time lost from the box or from rolling out of it: stop left, the drive to the exit
        /// line less the track time it covers, and the exit loss. driveToLine counts from a standstill.
        /// </summary>
        public static float FromStall(float serviceLeft, float driveToLine, double sinceLeave,
                                      float trackTimeToExit, float exitLoss)
        {
            double drive = Math.Max(0, driveToLine - Math.Max(0, sinceLeave));
            return (float)(Math.Max(0, serviceLeft) + drive - trackTimeToExit + exitLoss);
        }

        /// <summary>Seconds to drive d metres from a standstill at a pit limit of v m/s, given the launch overhead.</summary>
        public static float DriveTime(float metres, float limit, float launch)
        {
            if (limit <= 1f) limit = 60f / 3.6f;
            return launch + Math.Max(0f, metres) / limit;
        }
    }
}
