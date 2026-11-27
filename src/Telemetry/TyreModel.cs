using System;

namespace RelativePlus.Telemetry
{
    /// <summary>
    /// How much grip the tyres themselves have left, as a percentage of a fresh set.
    ///
    /// Deliberately SEPARATE from GripModel. Grip is a property of the world - the track
    /// everyone is sharing - while this is a property of your car right now. Folding them
    /// into one number would mean a reading of 78% could not tell you whether the track
    /// had gone greasy (drive around it) or your tyres were finished (pit), which are
    /// opposite responses.
    ///
    /// ---- Why this is derived from lap count and not from telemetry ----
    ///
    /// The SDK does publish per-tyre tread percentages (LFwearL, RFwearM and so on), and
    /// they are the obvious thing to reach for. They are unusable here for three separate
    /// reasons, any one of which would be fatal:
    ///
    ///   1. They report the LAST REMOVED SET, not the tyres currently fitted. During a
    ///      stint they describe rubber that is already off the car.
    ///   2. iRacing withholds live car telemetry for 20 minutes during race sessions.
    ///      Tools that read wear properly work around this by swapping the driver out
    ///      during a stop, which an overlay cannot and should not do.
    ///   3. They exist for the player's car only. There is no CarIdx-indexed wear array,
    ///      so they could never cover the field.
    ///
    /// So the age of the set, in laps, is the only signal actually available - and even
    /// that is inferred from watching pit-road transitions.
    ///
    /// Takes plain numbers so it can be tested without the SDK, exactly like GripModel.
    /// </summary>
    internal static class TyreModel
    {
        /// <summary>
        /// Laps a set stays essentially fresh, and laps until it is fully worn, per class.
        ///
        /// There is NO public dataset of iRacing per-class degradation rates - this was
        /// searched for specifically and does not exist - so these are a documented
        /// convention derived from typical stint lengths in each category, not
        /// measurements. They are the numbers most likely to want tuning, which is why
        /// tyre_life_scale exists in the config: it stretches or shrinks every entry at
        /// once for a series that runs longer or shorter stints than the default.
        ///
        /// Matched on CarClassShortName, the string the sim writes ("GT3", "LMP2"),
        /// rather than CarClassID, which is a numeric id that moves between seasons and
        /// would silently stop matching.
        /// </summary>
        private struct ClassLife
        {
            public string Name;
            public double PlateauLaps;   // fresh through here
            public double WornLaps;      // fully degraded by here

            public ClassLife(string name, double plateau, double worn)
            {
                Name = name; PlateauLaps = plateau; WornLaps = worn;
            }
        }

        private static readonly ClassLife[] Classes =
        {
            // Prototypes: long stints, and tyres engineered to last them.
            new ClassLife("GTP", 6, 44),
            new ClassLife("LMP1", 6, 44),
            new ClassLife("LMP2", 6, 40),
            new ClassLife("LMP3", 5, 34),

            // GT: shorter stints, more load through the tyre for the grip available.
            new ClassLife("GTE", 5, 34),
            new ClassLife("GT2", 5, 32),
            new ClassLife("GT3", 4, 30),
            new ClassLife("GT4", 4, 28),

            // Touring cars: front-drive wear, short races.
            new ClassLife("TCR", 3, 24),

            // Open wheel: peaky, and punished hardest by a worn set.
            new ClassLife("F1", 3, 22),
            new ClassLife("F2", 3, 22),
            new ClassLife("F3", 3, 24),
            new ClassLife("FF1600", 4, 30),

            // Ovals run enormous stints on hard compounds.
            new ClassLife("CUP", 5, 40),
            new ClassLife("XFINITY", 5, 40),
            new ClassLife("TRUCK", 5, 36),
        };

        /// <summary>
        /// Used when the class is not in the table - an unknown or new car, or a session
        /// whose YAML has no class name. Sits between GT3 and LMP2, so an unrecognised
        /// car reads plausibly rather than absurdly in either direction.
        /// </summary>
        private static readonly ClassLife Default = new ClassLife("", 4, 32);

        /// <summary>
        /// Grip left in the tyres once fully worn. Never zero: a set at the end of its
        /// life is slow and greasy, not undriveable, and reserving the bottom of the
        /// scale for nothing at all would waste it.
        /// </summary>
        private const double WornFloor = 0.55;

        /// <summary>
        /// Tyre life as a percentage, 0-100, or -1 when the age of the set is unknown.
        ///
        /// -1 is a real answer, not a failure: the age of a set nobody was seen to fit is
        /// genuinely unknowable, and inventing a number for it would be worse than the
        /// dash the info bar shows instead.
        /// </summary>
        /// <param name="tyreAgeLaps">Laps on the current set, or negative when unknown.</param>
        /// <param name="carClassShortName">Class name from the session YAML; may be empty.</param>
        /// <param name="scale">
        /// Multiplies the expected life, for a series running longer or shorter stints
        /// than the class default. 1.0 leaves the table alone.
        /// </param>
        public static double Evaluate(int tyreAgeLaps, string carClassShortName, double scale)
        {
            if (tyreAgeLaps < 0) return -1;

            ClassLife life = Lookup(carClassShortName);

            if (scale <= 0) scale = 1.0;
            double plateau = life.PlateauLaps * scale;
            double worn = life.WornLaps * scale;
            if (worn <= plateau) worn = plateau + 1;

            return Clamp(Remaining(tyreAgeLaps, plateau, worn), 0.0, 1.0) * 100.0;
        }

        /// <summary>
        /// Flat while the set is still fresh, then falling away to the worn floor. The
        /// plateau matters: a set is not measurably worse on lap 3 than lap 1, and a
        /// number that ticks down from the moment you leave the pits invites people to
        /// pit early for no reason.
        ///
        /// The falloff is quadratic rather than linear because that is how a stint
        /// actually feels - a slow drift through the middle, then falling off a cliff at
        /// the end. A straight line understates the last few laps, which are the ones
        /// worth warning about.
        /// </summary>
        private static double Remaining(double ageLaps, double plateau, double worn)
        {
            if (ageLaps <= plateau) return 1.0;
            if (ageLaps >= worn) return WornFloor;

            double t = (ageLaps - plateau) / (worn - plateau);
            return 1.0 - (1.0 - WornFloor) * (t * t);
        }

        private static ClassLife Lookup(string carClassShortName)
        {
            if (string.IsNullOrEmpty(carClassShortName)) return Default;

            // Exact match first, so "GT3" cannot be captured by a substring rule.
            foreach (var c in Classes)
                if (string.Equals(c.Name, carClassShortName, StringComparison.OrdinalIgnoreCase))
                    return c;

            // Then a contains match, since the sim decorates some class names - "GT3
            // Class", "IMSA GTP" and so on. Longest entry wins, so "GT3" cannot claim a
            // name that a more specific entry also matches.
            ClassLife best = Default;
            int bestLength = 0;
            foreach (var c in Classes)
            {
                if (c.Name.Length <= bestLength) continue;
                if (carClassShortName.IndexOf(c.Name, StringComparison.OrdinalIgnoreCase) < 0) continue;
                best = c;
                bestLength = c.Name.Length;
            }
            return best;
        }

        private static double Clamp(double v, double lo, double hi)
        {
            if (v < lo) return lo;
            if (v > hi) return hi;
            return v;
        }
    }
}
