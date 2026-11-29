using System;
using System.Collections.Generic;
using System.Globalization;

namespace RelativePlus.Telemetry
{
    internal sealed class DriverEntry
    {
        public int CarIdx;
        public string UserName = "";
        public string CarNumber = "";
        public bool IsSpectator;
        public bool IsPaceCar;
        public int CarClassId;

        /// <summary>
        /// Class name as the sim writes it: "GT3", "LMP2", "TCR". Used to pick a tyre
        /// degradation rate. Preferred over CarClassId, which is a numeric id that moves
        /// between seasons and would silently stop matching.
        /// </summary>
        public string CarClassShortName = "";

        /// <summary>SDK car model id, used to look up the manufacturer icon.</summary>
        public int CarId;

        /// <summary>iRating at the start of the session. 0 when not rated.</summary>
        public int IRating;

        /// <summary>
        /// The sim's estimated lap for this car's class, seconds. CarIdxEstTime runs on
        /// this base, so it is what converts EstTime between classes. 0 when missing.
        /// </summary>
        public float CarClassEstLapTime;

        /// <summary>Class colour as 0xRRGGBB, 0 when the YAML has none.</summary>
        public uint CarClassColor;
    }

    /// <summary>
    /// Extracts the DriverInfo block from the session YAML. The string is well-formed but
    /// large, so it is scanned linearly rather than through a full YAML parser.
    /// </summary>
    internal static class SessionInfoParser
    {
        public static Dictionary<int, DriverEntry> ParseDrivers(string yaml, out int playerCarIdx)
        {
            var result = new Dictionary<int, DriverEntry>();
            playerCarIdx = -1;
            if (string.IsNullOrEmpty(yaml)) return result;

            int di = yaml.IndexOf("\nDriverInfo:", StringComparison.Ordinal);
            if (di < 0) return result;

            // DriverCarIdx sits in the DriverInfo block before the Drivers list.
            int pIdx = yaml.IndexOf("DriverCarIdx:", di, StringComparison.Ordinal);
            if (pIdx >= 0) playerCarIdx = ReadIntAfter(yaml, pIdx + "DriverCarIdx:".Length);

            int driversStart = yaml.IndexOf("\n Drivers:", di, StringComparison.Ordinal);
            if (driversStart < 0) return result;

            // Where DriverInfo ends, so the scan knows when it has walked out of the
            // Drivers list. Fixed for the whole scan, so it is found once rather than
            // per driver record.
            int nextTop = IndexOfNextTopLevelKey(yaml, driversStart + 1);

            // Each driver record starts with " - CarIdx:" at this indent level.
            int pos = driversStart;
            while (true)
            {
                int rec = yaml.IndexOf("\n - CarIdx:", pos, StringComparison.Ordinal);
                if (rec < 0) break;

                // Walked out of DriverInfo into the next top-level block.
                if (nextTop >= 0 && rec > nextTop) break;

                int recEnd = yaml.IndexOf("\n - CarIdx:", rec + 1, StringComparison.Ordinal);
                if (recEnd < 0) recEnd = nextTop >= 0 ? nextTop : yaml.Length;
                if (nextTop >= 0 && recEnd > nextTop) recEnd = nextTop;

                var d = new DriverEntry();
                d.CarIdx = ReadIntAfter(yaml, rec + "\n - CarIdx:".Length);
                d.UserName = ReadStringField(yaml, rec, recEnd, "UserName:");
                d.CarNumber = ReadStringField(yaml, rec, recEnd, "CarNumber:").Trim('"');
                d.IsSpectator = ReadIntField(yaml, rec, recEnd, "IsSpectator:") != 0;
                d.CarClassId = ReadIntField(yaml, rec, recEnd, "CarClassID:");
                d.CarClassShortName =
                    ReadStringField(yaml, rec, recEnd, "CarClassShortName:").Trim('"');
                d.CarId = ReadIntField(yaml, rec, recEnd, "CarID:");
                d.IsPaceCar = ReadIntField(yaml, rec, recEnd, "CarIsPaceCar:") != 0;
                d.IRating = ReadIntField(yaml, rec, recEnd, "IRating:");
                d.CarClassEstLapTime = ReadFloatField(yaml, rec, recEnd, "CarClassEstLapTime:");
                d.CarClassColor = ReadHexField(yaml, rec, recEnd, "CarClassColor:");

                if (d.CarIdx >= 0) result[d.CarIdx] = d;
                pos = rec + 1;
            }

            return result;
        }

        /// <summary>
        /// SessionType for the given session number - "Race", "Practice", "Qualify",
        /// "Warmup". Empty when it cannot be found.
        /// </summary>
        public static string SessionType(string yaml, int sessionNum)
        {
            if (string.IsNullOrEmpty(yaml)) return "";
            int si = yaml.IndexOf("\nSessionInfo:", StringComparison.Ordinal);
            if (si < 0) return "";

            string marker = "\n - SessionNum: " + sessionNum.ToString(CultureInfo.InvariantCulture);
            int rec = yaml.IndexOf(marker, si, StringComparison.Ordinal);
            if (rec < 0) return "";

            int next = yaml.IndexOf("\n - SessionNum:", rec + 1, StringComparison.Ordinal);
            if (next < 0) next = yaml.Length;

            return ReadStringField(yaml, rec, next, "SessionType:");
        }

        /// <summary>
        /// WeekendOptions IncidentLimit, the count that disqualifies. -1 when the session
        /// is unlimited or the field is missing.
        /// </summary>
        public static int IncidentLimit(string yaml)
        {
            if (string.IsNullOrEmpty(yaml)) return -1;
            int i = yaml.IndexOf("IncidentLimit:", StringComparison.Ordinal);
            if (i < 0) return -1;
            int end = yaml.IndexOf('\n', i);
            if (end < 0) end = yaml.Length;
            string v = yaml.Substring(i + 14, end - i - 14).Trim();
            int n;
            return int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) && n > 0 ? n : -1;
        }

        /// <summary>
        /// Each car's class position at the start of the race, keyed by CarIdx. Empty
        /// when no grid can be found: practice and qualifying have none, nor does a race
        /// joined partway through. QualifyResultsInfo.Results carries the grid for a
        /// normal weekend; some formats, heat races among them, leave that empty and put
        /// it on the race session as QualifyPositions. Both are 0-based in the sim's YAML.
        /// </summary>
        public static Dictionary<int, int> StartingClassPositions(string yaml, int raceSessionNum)
        {
            var result = new Dictionary<int, int>();
            if (string.IsNullOrEmpty(yaml)) return result;

            // A results-style list starts each record with "- Position:", CarIdx a few
            // fields down; ResultsPositions, QualifyPositions and QualifyResultsInfo.Results
            // all share that shape. Indent is one space at the top level, three when
            // nested inside a session.
            int qi = yaml.IndexOf("\nQualifyResultsInfo:", StringComparison.Ordinal);
            if (qi >= 0)
            {
                int resultsStart = yaml.IndexOf("\n Results:", qi, StringComparison.Ordinal);
                if (resultsStart >= 0)
                {
                    int resultsEnd = IndexOfNextTopLevelKey(yaml, qi + 1);
                    ReadPositionRecords(yaml, resultsStart, resultsEnd, " - Position:", "ClassPosition:", 1, result);
                }
            }
            if (result.Count > 0) return result;

            // Fall back to the race session's own QualifyPositions.
            int si = yaml.IndexOf("\nSessionInfo:", StringComparison.Ordinal);
            if (si < 0) return result;

            string marker = "\n - SessionNum: " + raceSessionNum.ToString(CultureInfo.InvariantCulture);
            int rec = yaml.IndexOf(marker, si, StringComparison.Ordinal);
            if (rec < 0) return result;

            int nextSession = yaml.IndexOf("\n - SessionNum:", rec + 1, StringComparison.Ordinal);
            if (nextSession < 0) nextSession = yaml.Length;

            int qpStart = yaml.IndexOf("\n   QualifyPositions:", rec, StringComparison.Ordinal);
            if (qpStart < 0 || qpStart > nextSession) return result;

            // 0-based, like QualifyResultsInfo.Results above.
            ReadPositionRecords(yaml, qpStart, nextSession, "   - Position:", "ClassPosition:", 1, result);
            return result;
        }

        /// <summary>
        /// Walks the records between start and end, each opening with the given
        /// "- Position:" marker and carrying a CarIdx a few lines in, reading one further
        /// integer field from each into a CarIdx-keyed map.
        /// </summary>
        private static void ReadPositionRecords(string yaml, int start, int end,
                                                 string recordMarker, string field, int addToValue,
                                                 Dictionary<int, int> into)
        {
            int pos = start;
            while (true)
            {
                int rec = yaml.IndexOf("\n" + recordMarker, pos, StringComparison.Ordinal);
                if (rec < 0 || rec >= end) break;

                int recEnd = yaml.IndexOf("\n" + recordMarker, rec + 1, StringComparison.Ordinal);
                if (recEnd < 0 || recEnd > end) recEnd = end;

                int carIdx = ReadIntField(yaml, rec, recEnd, "CarIdx:");
                int value = ReadIntField(yaml, rec, recEnd, field) + addToValue;
                into[carIdx] = value;

                pos = rec + 1;
            }
        }

        private static int IndexOfNextTopLevelKey(string s, int from)
        {
            // A top-level key is a newline followed immediately by a non-space char.
            for (int i = from; i < s.Length - 1; i++)
            {
                if (s[i] != '\n') continue;
                char c = s[i + 1];
                if (c != ' ' && c != '\r' && c != '\n' && c != '-') return i;
            }
            return -1;
        }

        private static string ReadStringField(string s, int start, int end, string key)
        {
            int k = s.IndexOf(key, start, StringComparison.Ordinal);
            if (k < 0 || k >= end) return "";
            int v = k + key.Length;
            int eol = s.IndexOf('\n', v);
            if (eol < 0) eol = s.Length;
            if (eol > end) eol = end;
            return s.Substring(v, Math.Max(0, eol - v)).Trim().Trim('\r');
        }

        private static uint ReadHexField(string s, int start, int end, string key)
        {
            string raw = ReadStringField(s, start, end, key);
            if (raw.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) raw = raw.Substring(2);
            uint val;
            return uint.TryParse(raw, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out val) ? val : 0;
        }

        private static int ReadIntField(string s, int start, int end, string key)
        {
            string raw = ReadStringField(s, start, end, key);
            int val;
            return int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out val) ? val : 0;
        }

        private static float ReadFloatField(string s, int start, int end, string key)
        {
            string raw = ReadStringField(s, start, end, key);
            float val;
            return float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out val) ? val : 0f;
        }

        private static int ReadIntAfter(string s, int from)
        {
            int eol = s.IndexOf('\n', from);
            if (eol < 0) eol = s.Length;
            string raw = s.Substring(from, eol - from).Trim().Trim('\r');
            int val;
            return int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out val) ? val : -1;
        }
    }
}
