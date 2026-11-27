using System;

namespace RelativePlus.Tests
{
    /// <summary>
    /// Shared check helpers, so every suite reports the same way and a failure reads the
    /// same wherever it comes from. Kept deliberately small - a test that needs more than
    /// this is usually asking the wrong question.
    ///
    /// Not used by the three original suites (SnapAccuracy, LayoutMetrics,
    /// ConfigRoundTrip), which predate it and carry their own printing.
    /// </summary>
    internal static class Check
    {
        public static int Failed;

        private static string _section = "";

        /// <summary>Starts a named group. Purely for reading the output.</summary>
        public static void Section(string name)
        {
            _section = name;
            Console.WriteLine();
            Console.WriteLine("-- " + name + " --");
        }

        public static void True(string what, bool ok, string detail)
        {
            if (ok)
            {
                Console.WriteLine(string.Format("  ok    {0,-52} {1}", what, detail));
            }
            else
            {
                Failed++;
                Console.WriteLine(string.Format("  FAIL  {0,-52} {1}", what, detail));
            }
        }

        public static void Equal(string what, string actual, string expected)
        {
            True(what, actual == expected,
                 string.Format("\"{0}\"{1}", actual,
                               actual == expected ? "" : "  expected \"" + expected + "\""));
        }

        public static void Equal(string what, int actual, int expected)
        {
            True(what, actual == expected,
                 string.Format("{0}{1}", actual,
                               actual == expected ? "" : "  expected " + expected));
        }

        public static void Equal(string what, bool actual, bool expected)
        {
            True(what, actual == expected,
                 string.Format("{0}{1}", actual,
                               actual == expected ? "" : "  expected " + expected));
        }

        public static void Near(string what, double actual, double expected, double tol)
        {
            bool ok = Math.Abs(actual - expected) <= tol;
            True(what, ok,
                 string.Format("{0:0.####}{1}", actual,
                               ok ? "" : "  expected " + expected.ToString("0.####")));
        }

        public static void InRange(string what, double actual, double lo, double hi)
        {
            bool ok = actual >= lo && actual <= hi;
            True(what, ok,
                 string.Format("{0:0.##}{1}", actual,
                               ok ? "" : string.Format("  want {0:0.##}-{1:0.##}", lo, hi)));
        }

        /// <summary>Prints the tally and returns the process exit code.</summary>
        public static int Report(string suite)
        {
            Console.WriteLine();
            if (Failed > 0)
            {
                Console.WriteLine(string.Format("{0}: {1} CHECK(S) FAILED", suite, Failed));
                return 1;
            }
            Console.WriteLine(suite + ": all checks passed");
            return 0;
        }
    }
}
