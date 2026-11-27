using System;
using System.Collections.Generic;

namespace RelativePlus.Telemetry
{
    internal enum PitState { None, InPits, OutLap, Pitted }

    internal sealed class RelativeRow
    {
        public int CarIdx;
        public int Position;

        /// <summary>Position within this car's class. 0 when unknown.</summary>
        public int ClassPosition;

        public string CarNumber = "";
        public string UserName = "";

        /// <summary>SDK car model id, used to look up the manufacturer icon.</summary>
        public int CarId;

        /// <summary>Session class id; iRating and race pace are scored per class.</summary>
        public int CarClassId;
        public float Delta;          // seconds, +ahead / -behind
        public int LapDelta;         // laps up/down relative to us
        public bool IsSelf;
        public bool OnPitRoad;

        public PitState Pit = PitState.None;
        public int PittedOnLap = -1; // lap number of their last pit stop

        public float LastLap = -1f;  // seconds, -1 when unknown
        public float LastLapVsSelf;  // their last lap minus the reference lap
        public bool HasLapCompare;

        /// <summary>Lap this row is compared against, for display formatting.</summary>
        public float ReferenceLap = -1f;

        /// <summary>
        /// Laps completed since their last stop, i.e. tyre age. -1 when they have not
        /// pitted, since the age of a starting set is unknowable.
        /// </summary>
        public int TyreAge = -1;

        /// <summary>
        /// Laps on the current set for the TYRE reading, which differs from
        /// <see cref="TyreAge"/> in one case: in a race, a car never seen to pit is
        /// assumed to have started on a fresh set, so this counts from lap 1 where
        /// TyreAge stays -1.
        ///
        /// The two are kept apart on purpose. TyreAge feeds the L12 column, which must
        /// stay blank for a starting set - printing "L4" there would claim a stop that
        /// was never seen. The tyre-life reading can carry the assumption because a
        /// race almost always does start on fresh rubber, and a blank cell for the whole
        /// first stint would be worse than a reading that is occasionally optimistic.
        /// </summary>
        public int TyreAgeForLife = -1;

        /// <summary>
        /// Seconds spent in the pits: rising while they are in, frozen at the stop
        /// duration once they leave. -1 when they have not pitted.
        /// </summary>
        public double PitTime = -1;

        /// <summary>True while the car is still in the pits and the clock is running.</summary>
        public bool PitTimeRunning;

        /// <summary>Best lap of the session, -1 when they have not set one.</summary>
        public float BestLap = -1f;

        /// <summary>iRating they started the session on. 0 when unrated.</summary>
        public int IRating;

        /// <summary>
        /// Points they would gain or lose if the race ended with the field in its current
        /// order. Only set in a race, and only for a rated field.
        /// </summary>
        public float IRatingChange;

        /// <summary>True once a prediction has been made for this row.</summary>
        public bool HasIRatingChange;

        /// <summary>
        /// True when the prediction came from a real race order. Outside a race the field
        /// is ranked on best lap, a far softer basis, so the reading is drawn dimmed.
        /// </summary>
        public bool IRatingFromRace;

        // ---- Race story ----

        /// <summary>
        /// Class positions gained since the start: starting class position minus current.
        /// Positive means they have moved up the order.
        /// </summary>
        public int PositionsGained;

        /// <summary>True once a starting grid position is known for this car.</summary>
        public bool HasPositionsGained;

        // ---- Multiclass ----

        /// <summary>
        /// A faster class closing from behind within the configured window: the blue
        /// flag case. Judged by the YAML's class reference lap, not by name.
        /// </summary>
        public bool FasterClassBehind;
    }

    /// <summary>
    /// Tracks per-car pit history across ticks. The SDK only exposes the last lap a car
    /// pitted on indirectly, so pit-road transitions are watched here instead.
    /// </summary>
    internal sealed class CarPitTracker
    {
        private sealed class State
        {
            public bool WasOnPitRoad;
            public int PittedOnLap = -1;
            public int LapLeftPits = -1;

            /// <summary>Session time they entered the pits, negative when not in.</summary>
            public double PitEnterTime = -1;

            /// <summary>Duration of their last completed stop, in seconds.</summary>
            public double LastPitDuration = -1;

            /// <summary>
            /// True once the car has been seen out on track. Before that, sitting in the
            /// box is the pre-session grid, not a stop worth reporting.
            /// </summary>
            public bool HasRun;
        }

        private readonly Dictionary<int, State> _states = new Dictionary<int, State>();

        public void Reset() { _states.Clear(); }

        /// <param name="sessionTime">
        /// Session clock in seconds, used to time stops. Pass a negative value when
        /// unavailable; pit durations are then not recorded.
        /// </param>
        public void Update(int carIdx, bool onPitRoad, int lap, double sessionTime)
        {
            State st;
            if (!_states.TryGetValue(carIdx, out st))
            {
                st = new State();
                _states[carIdx] = st;
            }

            // Transitions are judged against the previous run state, so the first exit
            // from the grid box is not mistaken for an out lap.
            if (st.HasRun)
            {
                if (onPitRoad && !st.WasOnPitRoad)
                {
                    // Entered the pits on this lap; start the clock.
                    if (lap >= 0) st.PittedOnLap = lap;
                    if (sessionTime >= 0) st.PitEnterTime = sessionTime;
                }
                else if (!onPitRoad && st.WasOnPitRoad)
                {
                    // Left the pits: the lap they are on now is the out lap, and the
                    // stop is complete.
                    double duration = -1;
                    if (sessionTime >= 0 && st.PitEnterTime >= 0)
                        duration = Math.Max(0, sessionTime - st.PitEnterTime);

                    // Reject tows. A car placed in the box and pushed straight out has
                    // near-zero duration, where a real stop runs at least a few ticks of
                    // telemetry - 100ms each, so ~0.5s minimum.
                    const double minPitDuration = 0.3;
                    bool isTow = duration >= 0 && duration < minPitDuration;

                    if (!isTow)
                    {
                        if (lap >= 0) st.LapLeftPits = lap;
                        if (duration >= 0) st.LastPitDuration = duration;
                    }
                    else
                    {
                        // A tow: discard the entry rather than let it corrupt tyre age.
                        st.PittedOnLap = -1;
                    }
                    st.PitEnterTime = -1;
                }
            }

            if (!onPitRoad) st.HasRun = true;
            st.WasOnPitRoad = onPitRoad;
        }

        /// <summary>False while the car has only ever been sitting in its pit box.</summary>
        public bool HasRun(int carIdx)
        {
            State st;
            return _states.TryGetValue(carIdx, out st) && st.HasRun;
        }

        /// <summary>
        /// Time spent in the pits: counts up live while the car is in, then holds the
        /// duration of the completed stop. -1 when they have not pitted.
        /// </summary>
        public double PitTime(int carIdx, double sessionTime)
        {
            State st;
            if (!_states.TryGetValue(carIdx, out st)) return -1;

            // Still in the pits, so count up from when they entered.
            if (st.PitEnterTime >= 0 && sessionTime >= 0)
                return Math.Max(0, sessionTime - st.PitEnterTime);

            return st.LastPitDuration;
        }

        public int PittedOnLap(int carIdx)
        {
            State st;
            return _states.TryGetValue(carIdx, out st) ? st.PittedOnLap : -1;
        }

        /// <summary>True while the car is still running the lap on which it exited the pits.</summary>
        public bool IsOnOutLap(int carIdx, int currentLap)
        {
            State st;
            if (!_states.TryGetValue(carIdx, out st)) return false;
            if (st.LapLeftPits < 0) return false;
            return currentLap == st.LapLeftPits;
        }
    }

    /// <summary>
    /// Works out how much of a timed race is left to run. Split out of TelemetryService
    /// so it can be tested without the SDK: the estimate was wrong in a way that only
    /// showed up over a long race, which is the hardest place to notice it.
    /// </summary>
    internal static class RaceDistance
    {
        /// <summary>
        /// Sustained race pace for the field, in seconds, or -1 while nobody has set a
        /// representative lap.
        ///
        /// The median of the field's last laps, not our own time and not anyone's best.
        /// Three reasons, each of which was a real error:
        ///
        ///   - Our own last lap is whatever we just did. An out lap, a spin or a stint in
        ///     traffic is not the pace the race will be run at.
        ///   - A BEST lap is optimistic by definition, so it inflates the lap count; and
        ///     because it keeps improving while the clock runs down, the estimate can
        ///     RISE as the race shortens, which is what made the countdown lurch.
        ///   - The median ignores the tail at both ends - a flying qualifying-style lap
        ///     at one end, a car limping to the pits at the other.
        ///
        /// Cars in the pits are excluded: their last lap includes the pit entry and is
        /// not race pace.
        /// </summary>
        public static float Pace(List<RelativeRow> rows)
        {
            if (rows == null || rows.Count == 0) return -1f;

            // Multiclass fields are timed on our own class, since another class's laps
            // say nothing about how many we will run. Falls back to the whole field.
            int selfClass = 0;
            foreach (var r in rows) if (r.IsSelf) { selfClass = r.CarClassId; break; }
            var laps = ClassLaps(rows, selfClass);
            if (laps.Count == 0 && selfClass != 0) laps = ClassLaps(rows, 0);

            if (laps.Count == 0) return -1f;

            laps.Sort();
            return laps[laps.Count / 2];
        }

        /// <summary>Representative last laps for one class, or every class when 0.</summary>
        private static List<float> ClassLaps(List<RelativeRow> rows, int classId)
        {
            var laps = new List<float>();
            foreach (var r in rows)
            {
                if (r.LastLap <= 0f) continue;
                if (r.OnPitRoad) continue;
                if (classId != 0 && r.CarClassId != classId) continue;
                laps.Add(r.LastLap);
            }
            return laps;
        }

        /// <summary>
        /// Laps left to run in a timed race, or -1 when there is no honest answer yet.
        /// Rounds up, because the lap in progress still has to be finished.
        /// </summary>
        public static int LapsRemaining(double timeRemainSeconds, float pace)
        {
            if (timeRemainSeconds <= 0 || timeRemainSeconds > 7 * 24 * 3600) return -1;
            if (pace <= 0f) return -1;
            return (int)Math.Ceiling(timeRemainSeconds / pace);
        }
    }

    internal static class LapFormat
    {
        /// <summary>Renders only the sub-minute part of a laptime.</summary>
        public static string SubMinute(float seconds)
        {
            if (seconds <= 0f) return "";
            // Rounded to hundredths before splitting, so 59.996 cannot print as "60.00".
            long cs = (long)Math.Round(seconds * 100.0);
            double s = (cs % 6000) / 100.0;
            return s.ToString("00.00", System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Full laptime with the minute included: 123.65 -> "2:03.65". Unambiguous however
        /// far apart two laps are, and the default now the column has room for it. Colour
        /// still carries the faster/slower signal, so the minute never has to be read.
        /// </summary>
        public static string Full(float seconds)
        {
            if (seconds <= 0f) return "";
            long cs = (long)Math.Round(seconds * 100.0);
            long mins = cs / 6000;
            double rem = (cs % 6000) / 100.0;
            return mins.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" +
                   rem.ToString("00.00", System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>How a lap should be shown relative to a reference lap (ours).</summary>
        public static string Compare(float lap, float reference, out bool isDelta)
        {
            isDelta = false;
            if (lap <= 0f) return "";
            if (reference <= 0f) return SubMinute(lap);

            if (Math.Floor(lap / 60.0) == Math.Floor(reference / 60.0))
                return SubMinute(lap);

            isDelta = true;
            double d = lap - reference;

            // Beyond a minute apart even a delta is noise; mark it and move on.
            if (Math.Abs(d) >= 60.0) return d > 0 ? "+60+" : "-60+";

            return (d >= 0 ? "+" : "") +
                   d.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Pit time as m:ss when a stop runs long, otherwise seconds with a tenth. Blank
        /// when the car has not pitted.
        /// </summary>
        public static string PitTime(RelativeRow r)
        {
            if (r == null || r.PitTime < 0) return "";
            // Rounded before choosing a format, so 59.96 reads "1:00" rather than "60.0".
            double t = Math.Round(r.PitTime, 1);
            if (t >= 60.0)
            {
                long whole = (long)Math.Round(t);
                return (whole / 60).ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" +
                       (whole % 60).ToString("00", System.Globalization.CultureInfo.InvariantCulture);
            }
            return t.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>Tyre age in laps, blank when they have not pitted.</summary>
        public static string Tyres(RelativeRow r)
        {
            if (r == null || r.TyreAge < 0) return "";
            return "L" + r.TyreAge.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
