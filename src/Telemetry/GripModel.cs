using System;

namespace RelativePlus.Telemetry
{
    /// <summary>
    /// Scores how degraded the grip is against ideal conditions, as a percentage.
    /// 100 is the ideal window - dry, temperate, calm - and 0 is a track nobody should
    /// be racing on.
    ///
    /// This is a heuristic over the weather variables the SDK publishes, NOT a reading
    /// of the sim's own grip model. iRacing exposes no ground-truth grip value, so there
    /// is nothing to fit against and nothing to validate it with: treat the number as a
    /// trend and a warning, not a measurement.
    ///
    /// Every factor is a PLATEAU: flat at 1.0 across the range of conditions people
    /// normally race in, and falling only once a value leaves that band. A mild day
    /// therefore reads 100 rather than an arbitrary 85, and any reading below 100 means
    /// something genuinely left the normal envelope. The alternative - scoring every
    /// input against a single ideal point - makes the number twitch constantly and
    /// teaches people to ignore it.
    ///
    /// Factors multiply, because the failure modes genuinely compound: a wet track that
    /// is also cold is worse than either alone. Wetness additionally acts as a CEILING,
    /// so a pleasant air temperature can never lift a soaked track into a reading that
    /// looks survivable.
    ///
    /// Takes plain numbers rather than a Conditions object so it can be tested without
    /// the SDK, and so refitting it against logged data later is a change of constants
    /// rather than a rewrite.
    /// </summary>
    internal static class GripModel
    {
        // ---- Track temperature ----
        // The band where a slick is in its working window. Below it rubber never comes
        // in and the surface grains; above it the surface goes greasy and starts giving
        // up rubber as marbles. Sources for the band are qualitative - iRacing describes
        // both failure modes without publishing numbers - so these are a documented
        // convention, deliberately wide, not a measurement.
        internal const double TrackIdealLowC = 22.0;
        internal const double TrackIdealHighC = 34.0;

        // How far past the band grip keeps falling before it bottoms out. Both bottom out
        // near the edge of what the sim will actually serve up: a track at freezing, or
        // one in the mid-fifties, is as bad as that term gets.
        private const double TrackColdSpanC = 20.0;
        private const double TrackHotSpanC = 20.0;

        // Neither extreme zeroes grip on its own - a cold track is slow, not undriveable.
        private const double TrackColdFloor = 0.62;
        private const double TrackHotFloor = 0.55;

        // ---- Wind ----
        // Below this the wind is noise, and the info bar already mutes its arrow here.
        internal const double WindCalmMs = 2.0;

        // Where a crosswind has taken all it is going to take. Roughly 60 km/h.
        private const double WindStrongMs = 17.0;

        // A gale unsettles the car but does not halve its grip; the number has to leave
        // room for the conditions that genuinely do.
        private const double WindFloor = 0.80;

        // A headwind adds downforce and is mildly welcome, so only the crosswind and
        // tailwind components are penalised, and the tailwind the harder of the two.
        private const double WindCrossWeight = 1.0;
        private const double WindTailWeight = 0.7;

        // ---- Humidity ----
        // Humidity alone changes little; it matters as damp air over a cold surface,
        // which is why the penalty is scaled by how cold the track already is.
        private const double HumidIdeal = 0.60;
        private const double HumidFloor = 0.93;

        // ---- Wetness ----
        // irsdk_TrackWetness, 1 = dry through 7 = extremely wet. Indexed by the enum
        // value, so entry 0 is unused padding for an unreported reading.
        //
        // The step from Dry to Mostly Dry is deliberately small - a drying line is still
        // quick - and the steps widen from there. Extremely Wet sits at 0.08 because it
        // is the red-flag reading the brief asks for: aquaplaning, not slow lap times.
        private static readonly double[] WetFactor =
        {
            1.00,   // 0 - not reported
            1.00,   // 1 Dry
            0.94,   // 2 Mostly Dry
            0.82,   // 3 Very Lightly Wet
            0.66,   // 4 Lightly Wet
            0.45,   // 5 Moderately Wet
            0.24,   // 6 Very Wet
            0.08,   // 7 Extremely Wet
        };

        // Falling rain on top of standing water: a line that is drying is still getting
        // worse while it rains. Full precipitation takes a further fifth off.
        private const double RainPenalty = 0.20;

        /// <summary>
        /// Grip as a percentage, 0 to 100.
        /// </summary>
        /// <param name="trackTempC">Track surface temperature, Celsius.</param>
        /// <param name="airTempC">Air temperature, Celsius.</param>
        /// <param name="humidity">Relative humidity, 0-1.</param>
        /// <param name="windSpeedMs">Wind speed, metres per second.</param>
        /// <param name="windRelativeToCar">
        /// Wind bearing relative to the car, radians: 0 is a headwind onto the nose,
        /// +/-PI a tailwind. Already computed for the info bar's arrow.
        /// </param>
        /// <param name="trackWetness">irsdk_TrackWetness, 1 = dry.</param>
        /// <param name="precipitation">Falling rain, 0-1.</param>
        public static double Evaluate(double trackTempC, double airTempC, double humidity,
                                      double windSpeedMs, double windRelativeToCar,
                                      int trackWetness, double precipitation)
        {
            double wet = WetnessFactor(trackWetness, precipitation);

            double grip = wet
                        * TemperatureFactor(trackTempC)
                        * WindFactor(windSpeedMs, windRelativeToCar)
                        * HumidityFactor(humidity, trackTempC, airTempC);

            // Wetness caps the result as well as scaling it. Without this a warm, calm,
            // soaked track reads higher than a merely damp cold one, which is exactly
            // backwards - standing water is the thing that ends races.
            if (grip > wet) grip = wet;

            return Clamp(grip, 0.0, 1.0) * 100.0;
        }

        /// <summary>
        /// Flat across the working window, tailing off outside it. Cold and hot are kept
        /// as separate terms because they fail differently - a hot track bottoms out
        /// lower, actively shedding rubber where a cold one is merely slow to switch on.
        /// </summary>
        private static double TemperatureFactor(double trackTempC)
        {
            // A track reading exactly 0 is the SDK saying nothing rather than a frozen
            // circuit, and guessing "no grip" from a missing value would be worse than
            // ignoring the term.
            if (trackTempC <= 0.0) return 1.0;

            if (trackTempC < TrackIdealLowC)
            {
                double below = TrackIdealLowC - trackTempC;
                return Taper(below, TrackColdSpanC, TrackColdFloor);
            }

            if (trackTempC > TrackIdealHighC)
            {
                double above = trackTempC - TrackIdealHighC;
                return Taper(above, TrackHotSpanC, TrackHotFloor);
            }

            return 1.0;
        }

        /// <summary>
        /// Only the crosswind and tailwind components count. A headwind presses the car
        /// down and is no worse than calm, so it is left at 1.0 rather than credited -
        /// the scale tops out at ideal, and nothing may score above it.
        /// </summary>
        private static double WindFactor(double windSpeedMs, double windRelativeToCar)
        {
            if (windSpeedMs <= WindCalmMs) return 1.0;

            // 0 radians is wind onto the nose. Its component along the car is +1 for a
            // pure headwind and -1 for a pure tailwind; across the car it is the sine.
            double along = Math.Cos(windRelativeToCar);
            double across = Math.Abs(Math.Sin(windRelativeToCar));

            double tail = along < 0 ? -along : 0.0;

            // The unsettling part of the wind, as a fraction of its full speed.
            double disturbing = WindCrossWeight * across + WindTailWeight * tail;
            if (disturbing > 1.0) disturbing = 1.0;

            double effective = (windSpeedMs - WindCalmMs) * disturbing;
            return Taper(effective, WindStrongMs - WindCalmMs, WindFloor);
        }

        /// <summary>
        /// Damp air is only really a problem over a surface too cold to burn it off, so
        /// the penalty is scaled by how far below the working window the track sits and
        /// disappears entirely on a warm one. Air temperature is read as dew-point
        /// proximity: air close to the track temperature keeps moisture on the surface.
        /// </summary>
        private static double HumidityFactor(double humidity, double trackTempC, double airTempC)
        {
            if (humidity <= HumidIdeal) return 1.0;

            // 0 at the ideal, 1 at saturation.
            double excess = (humidity - HumidIdeal) / (1.0 - HumidIdeal);
            excess = Clamp(excess, 0.0, 1.0);

            // Full weight at freezing, none once the track is in its window.
            double coldness = trackTempC > 0.0
                ? Clamp((TrackIdealLowC - trackTempC) / TrackIdealLowC, 0.0, 1.0)
                : 0.0;

            // A track no warmer than the air cannot dry itself.
            if (airTempC > 0.0 && trackTempC > 0.0 && trackTempC <= airTempC)
                coldness = Math.Max(coldness, 0.5);

            return 1.0 - (1.0 - HumidFloor) * excess * coldness;
        }

        private static double WetnessFactor(int trackWetness, double precipitation)
        {
            double wet = trackWetness >= 0 && trackWetness < WetFactor.Length
                ? WetFactor[trackWetness]
                : 1.0;

            if (precipitation > 0.0)
                wet *= 1.0 - RainPenalty * Clamp(precipitation, 0.0, 1.0);

            return wet;
        }

        /// <summary>
        /// Falls from 1.0 to <paramref name="floor"/> across <paramref name="span"/>, on
        /// a curve rather than a straight line so the first few degrees outside the
        /// window cost little and the extremes bite. Flat at the floor beyond the span.
        /// </summary>
        private static double Taper(double excess, double span, double floor)
        {
            if (excess <= 0.0) return 1.0;
            if (span <= 0.0) return floor;

            double t = Clamp(excess / span, 0.0, 1.0);
            return 1.0 - (1.0 - floor) * (t * t);
        }

        private static double Clamp(double v, double lo, double hi)
        {
            if (v < lo) return lo;
            if (v > hi) return hi;
            return v;
        }
    }
}
