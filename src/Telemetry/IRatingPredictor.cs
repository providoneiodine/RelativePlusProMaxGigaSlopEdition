using System;
using System.Collections.Generic;

namespace RelativePlus.Telemetry
{
    /// <summary>
    /// One car's input to the prediction.
    /// </summary>
    internal struct IRatingEntry
    {
        /// <summary>Finishing position within the rated field, 1-based.</summary>
        public int FinishRank;

        /// <summary>iRating the driver started the session on.</summary>
        public int StartIRating;

        /// <summary>False for a car that registered but never took the start.</summary>
        public bool Started;
    }

    /// <summary>
    /// Estimates the iRating each driver would gain or lose if the race finished with the
    /// field in its current order. iRacing does not publish its formula, so this follows
    /// the community reconstruction: every driver is scored against every other, and the
    /// change is the gap between where they finished and where their rating said they
    /// should. See Turbo87/irating-rs and arrecio/ircalculator. Sign and rough size are
    /// meaningful; the exact number is indicative.
    /// </summary>
    internal static class IRatingPredictor
    {
        /// <summary>
        /// Scaling constant from the reference implementation, 1600 / ln(2) or about
        /// 2308.6. Sets how steeply a rating gap turns into a win probability.
        /// </summary>
        private static readonly double Br1 = 1600.0 / Math.Log(2.0);

        /// <summary>
        /// Probability that driver a finishes ahead of driver b, given each one's
        /// exp(-rating / Br1). Not the plain Elo logistic: this is the form
        /// the community calculators settled on, pairing two exponentials so the curve
        /// flattens at the extremes rather than running away.
        /// </summary>
        private static double Chance(double ea, double eb)
        {
            double num = (1.0 - ea) * eb;
            double den = (1.0 - eb) * ea + num;
            if (den <= 0) return 0.5;
            return num / den;
        }

        /// <summary>
        /// Predicted change for every entry, in the order given. Entries that never
        /// started share out the opposite of what the starters gained.
        /// </summary>
        public static double[] Predict(IList<IRatingEntry> entries)
        {
            int n = entries == null ? 0 : entries.Count;
            var changes = new double[n];
            if (n < 2) return changes;

            int starters = 0;
            for (int i = 0; i < n; i++) if (entries[i].Started) starters++;
            int nonStarters = n - starters;
            if (starters == 0) return changes;

            // Expected finishing score: win chances against the whole field, less the
            // half point earned against oneself.
            // Exponentials depend on one rating each, so they are taken once rather than per pair.
            var e = new double[n];
            for (int i = 0; i < n; i++) e[i] = Math.Exp(-entries[i].StartIRating / Br1);
            var expected = new double[n];
            for (int i = 0; i < n; i++)
            {
                double sum = 0;
                for (int j = 0; j < n; j++) sum += Chance(e[i], e[j]);
                expected[i] = sum - 0.5;
            }

            double sumStarterChange = 0;
            for (int i = 0; i < n; i++)
            {
                if (!entries[i].Started) continue;

                // Positional correction from the reference implementation.
                double x = n - nonStarters / 2.0;
                double fudge = (x / 2.0 - entries[i].FinishRank) / 100.0;

                changes[i] = (n - entries[i].FinishRank - expected[i] - fudge) * 200.0 / starters;
                sumStarterChange += changes[i];
            }

            if (nonStarters > 0)
            {
                double sumExpectedNon = 0;
                for (int i = 0; i < n; i++) if (!entries[i].Started) sumExpectedNon += expected[i];

                if (sumExpectedNon > 0)
                {
                    for (int i = 0; i < n; i++)
                    {
                        if (entries[i].Started) continue;
                        changes[i] = -sumStarterChange * expected[i] / sumExpectedNon;
                    }
                }
            }

            return changes;
        }
    }
}
