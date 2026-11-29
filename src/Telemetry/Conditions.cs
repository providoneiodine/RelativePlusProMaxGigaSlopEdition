using System;
using System.Globalization;

namespace RelativePlus.Telemetry
{
    /// <summary>
    /// Track and weather state for the conditions bar. Angles are radians as the SDK
    /// reports them; conversion to a screen bearing happens at render time.
    /// </summary>
    internal sealed class Conditions
    {
        public bool Valid;

        public float AirTemp;          // C
        public float TrackTemp;        // C
        public float Humidity;         // 0-1
        public float WindSpeedMs;      // m/s
        public float WindDir;          // radians, direction the wind blows FROM, world frame
        public float CarYawNorth;      // radians, car heading relative to north
        public int TrackWetness;       // irsdk_TrackWetness, 1 = dry
        public int Skies;              // 0 clear .. 3 overcast
        public float Precipitation;    // 0-1
        public bool Metric = true;


        // ---- Race distance ----

        /// <summary>Laps left to run, estimated for timed races. -1 when unknown.</summary>
        public int LapsRemaining = -1;

        /// <summary>True when the figure is an estimate from the clock, not a hard count.</summary>
        public bool LapsAreEstimated;

        /// <summary>True in a race session; the estimate is meaningless elsewhere.</summary>
        public bool IsRace;

        public string LapsRemainingText
        {
            get
            {
                if (!IsRace || LapsRemaining < 0) return "-";
                return (LapsAreEstimated ? "~" : "") +
                       LapsRemaining.ToString(CultureInfo.InvariantCulture);
            }
        }

        /// <summary>Wind speed in the unit we display.</summary>
        public float WindSpeedDisplay
        {
            get { return Metric ? WindSpeedMs * 3.6f : WindSpeedMs * 2.23694f; }
        }

        public string WindUnit { get { return Metric ? "km/h" : "mph"; } }

        /// <summary>
        /// Wind bearing relative to the car: 0 comes straight at the nose, PI pushes from
        /// directly behind. Used to rotate the arrow.
        /// </summary>
        public double WindRelativeToCar
        {
            get
            {
                double d = WindDir - CarYawNorth;
                while (d > Math.PI) d -= 2 * Math.PI;
                while (d < -Math.PI) d += 2 * Math.PI;
                return d;
            }
        }

        public string SkiesText
        {
            get
            {
                switch (Skies)
                {
                    case 0: return "Clear";
                    case 1: return "Part Cloudy";
                    case 2: return "Mostly Cloudy";
                    case 3: return "Overcast";
                    default: return "-";
                }
            }
        }

        /// <summary>Track wetness, using the SDK enum ordering.</summary>
        public string WetnessText
        {
            get
            {
                switch (TrackWetness)
                {
                    case 1: return "Dry";
                    case 2: return "Mostly Dry";
                    case 3: return "Vy Lt Wet";
                    case 4: return "Lightly Wet";
                    case 5: return "Mod Wet";
                    case 6: return "Very Wet";
                    case 7: return "Extremely Wet";
                    default: return "-";
                }
            }
        }

        public bool IsWet { get { return TrackWetness >= 3; } }

        /// <summary>Plain-language wetness for event cards, where "Vy Lt Wet" reads as code.</summary>
        public string WetnessShort
        {
            get
            {
                switch (TrackWetness)
                {
                    case 1: return "Dry";
                    case 2: return "Mostly dry";
                    case 3: return "Damp";
                    case 4: return "Light wet";
                    case 5: return "Wet";
                    case 6: return "Very wet";
                    case 7: return "Flooded";
                    default: return "-";
                }
            }
        }


        // ---- Driving state, for the event strip ----

        /// <summary>Car speed in m/s; the strip briefs conditions while stopped.</summary>
        public float Speed;

        /// <summary>True while we are on pit road.</summary>
        public bool OnPitRoad;

        /// <summary>True under a caution flag.</summary>
        public bool Caution;


        // ---- Grip ----

        /// <summary>
        /// How degraded the grip is against ideal conditions, 0-100. See GripModel: it
        /// is a heuristic over the published weather variables, not the sim's own grip
        /// figure, which is not exposed.
        /// </summary>
        public double GripPercent = 100.0;

        /// <summary>
        /// False until there is real weather to score, so the bar shows a dash rather
        /// than a confident 100% while disconnected.
        /// </summary>
        public bool HasGrip;

        public string GripText
        {
            get
            {
                if (!HasGrip) return "-";
                return GripPercent.ToString("0", CultureInfo.InvariantCulture) + "%";
            }
        }


        // ---- Tyre life ----

        /// <summary>
        /// Grip left in your own tyres, 0-100, as a share of a fresh set. Separate from
        /// GripPercent because it is a property of your car rather than of the track -
        /// see TyreModel.
        /// </summary>
        public double TyreLifePercent = 100.0;

        /// <summary>False while the age of the set is unknown, which is a real answer.</summary>
        public bool HasTyreLife;

        public string TyreLifeText
        {
            get
            {
                if (!HasTyreLife) return "-";
                return TyreLifePercent.ToString("0", CultureInfo.InvariantCulture) + "%";
            }
        }

        // ---- Fuel ----

        /// <summary>Litres aboard.</summary>
        public float FuelLevel;

        /// <summary>Litres per lap from clean laps; -1 until one is measured.</summary>
        public float BurnPerLap = -1f;

        /// <summary>Laps the fuel aboard covers, unfloored; -1 when unknown.</summary>
        public double FuelLaps = -1;

        /// <summary>True when the fuel aboard will not reach the end of the race.</summary>
        public bool FuelShort;

        /// <summary>Laps of fuel over (positive) or short of (negative) the finish; NaN when unknown.</summary>
        public double FuelMarginLaps = double.NaN;

        /// <summary>Litres per lap to save to reach the end; 0 when not short, -1 when unknown.</summary>
        public float FuelSavePerLap = -1f;

        public bool HasFuel { get { return FuelLaps >= 0; } }

        public string FuelText
        {
            get
            {
                if (!HasFuel) return "-";
                // Floored, so 7.96 never reads as a lap that is not there.
                return (Math.Floor(FuelLaps * 10.0) / 10.0).ToString("0.0", CultureInfo.InvariantCulture);
            }
        }

        /// <summary>The save figure in display units, e.g. "-0.12L", or empty when there is none.</summary>
        public string FuelSaveText
        {
            get
            {
                if (!FuelShort || FuelSavePerLap <= 0f) return "";
                float v = Metric ? FuelSavePerLap : FuelSavePerLap * 0.264172f;
                return "-" + v.ToString("0.00", CultureInfo.InvariantCulture) + (Metric ? "L" : "gal");
            }
        }


        // ---- Incidents ----

        /// <summary>Our incident count this session; -1 when the sim does not report it.</summary>
        public int Incidents = -1;

        /// <summary>Incident limit for the session (DQ point); -1 when unlimited or unknown.</summary>
        public int IncidentLimit = -1;

        /// <summary>Incidents since our last pit exit; -1 before a stop.</summary>
        public int IncidentsSinceStop = -1;

        public string IncidentText
        {
            get
            {
                if (Incidents < 0) return "-";
                string s = Incidents.ToString(CultureInfo.InvariantCulture) + "x";
                if (IncidentsSinceStop >= 0)
                    s += " (" + IncidentsSinceStop.ToString(CultureInfo.InvariantCulture) + ")";
                return s;
            }
        }

        public string TempText(float c)
        {
            if (Metric) return c.ToString("0", CultureInfo.InvariantCulture) + "°C";
            return (c * 9f / 5f + 32f).ToString("0", CultureInfo.InvariantCulture) + "°F";
        }
    }
}
