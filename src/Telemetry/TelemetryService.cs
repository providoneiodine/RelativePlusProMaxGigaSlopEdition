using System;
using System.Collections.Generic;
using System.Threading;

namespace RelativePlus.Telemetry
{
    internal sealed class TelemetrySnapshot
    {
        public bool Connected;
        public bool InSession;
        public List<RelativeRow> Rows = new List<RelativeRow>();
        public float SelfLastLap = -1f;

        /// <summary>Lap time the LAST column is coloured against.</summary>
        public float ReferenceLap = -1f;

        /// <summary>Track and weather state for the conditions bar.</summary>
        public Conditions Conditions = new Conditions();

        /// <summary>Pit exit map data; null when not in a session.</summary>
        public PitMapData PitMap;

        /// <summary>
        /// Which HUD layout the sim is showing: driving, garage or replay each place the
        /// black box separately, so a change here means the box may have moved.
        /// </summary>
        public int HudContext;
    }

    /// <summary>
    /// Polls the SDK on a background thread and publishes immutable snapshots.
    /// </summary>
    internal sealed class TelemetryService : IDisposable
    {
        private const int MaxCars = 64;

        private readonly IrSdk _sdk = new IrSdk();
        private readonly CarPitTracker _pits = new CarPitTracker();
        private readonly FuelTracker _fuel = new FuelTracker();
        private readonly LiveOrder _liveOrder = new LiveOrder();

        /// <summary>Incident count at our last pit exit, -1 before one; and whether we were on pit road last tick.</summary>
        private int _incidentsAtStop = -1;
        private bool _selfWasOnPitRoad;

        /// <summary>Class reference laps closer than this are the same class.</summary>
        private const float SameClassToleranceSec = 1.0f;
        private Dictionary<int, DriverEntry> _drivers = new Dictionary<int, DriverEntry>();
        private int _playerCarIdx = -1;
        private string _sessionType = "";
        private int _incidentLimit = -1;
        private int _sessionTypeForNum = -1;

        /// <summary>
        /// Each car's starting class position, keyed by CarIdx. Fixed for the session,
        /// so the YAML is parsed once rather than every tick.
        /// </summary>
        private Dictionary<int, int> _startingClassPositions = new Dictionary<int, int>();

        /// <summary>
        /// Session the collected data belongs to. Pit history, stop times and out-lap
        /// state are all per-session and dropped when it changes, or warmup stops would
        /// still be showing on the grid.
        /// </summary>
        private int _currentSessionNum = -1;

        private Thread _thread;
        private volatile bool _running;

        public event Action<TelemetrySnapshot> SnapshotReady;

        /// <summary>How many rows to show above and below our own car.</summary>
        public int RowsEachSide = 3;

        /// <summary>
        /// Stretches or shrinks the expected tyre life for every class at once, for a
        /// series running longer or shorter stints than the class defaults assume.
        /// </summary>
        public double TyreLifeScale = 1.0;

        /// <summary>Seconds behind us a faster-class car is flagged within; 0 turns it off.</summary>
        public float FasterClassWindow = 3.0f;

        /// <summary>Pit exit prediction, learned data kept beside the exe.</summary>
        public readonly PitMapService PitMap = new PitMapService(AppDomain.CurrentDomain.BaseDirectory);

        public void Start()
        {
            if (_running) return;
            _running = true;
            _thread = new Thread(Loop);
            _thread.IsBackground = true;
            _thread.Name = "RelativePlus.Telemetry";
            _thread.Start();
        }

        public void Stop()
        {
            _running = false;
            if (_thread != null) { _thread.Join(500); _thread = null; }
        }

        private void Loop()
        {
            while (_running)
            {
                try
                {
                    bool fresh = _sdk.WaitForData(100);
                    if (!_sdk.IsConnected)
                    {
                        _drivers.Clear();
                        _playerCarIdx = -1;
                        _pits.Reset();
                        ResetSessionTrackers();
                        // Forget the session too, so reconnecting re-reads it rather than
                        // assuming the one we left.
                        _currentSessionNum = -1;
                        _sessionTypeForNum = -1;
                        _sessionType = "";
                        Publish(new TelemetrySnapshot { Connected = false });
                        Thread.Sleep(250);
                        continue;
                    }
                    if (!fresh) continue;

                    int sessionNum = _sdk.GetInt("SessionNum", 0, 0);

                    // Moving between sessions - warmup to race, practice to qualifying -
                    // invalidates everything accumulated, so no stale stop or lap carries
                    // across.
                    if (sessionNum != _currentSessionNum)
                    {
                        _pits.Reset();
                        ResetSessionTrackers();
                        PitMap.OnSessionChange();
                        _currentSessionNum = sessionNum;
                        _sessionTypeForNum = -1;   // re-read the type for the new session
                        _startingClassPositions = new Dictionary<int, int>();
                    }

                    if (_sdk.SessionInfoChanged)
                    {
                        int pIdx;
                        _drivers = SessionInfoParser.ParseDrivers(_sdk.SessionInfoYaml, out pIdx);
                        if (pIdx >= 0) _playerCarIdx = pIdx;
                        _sessionTypeForNum = -1;   // force a re-read below
                        PitMap.OnSessionInfo(_sdk.SessionInfoYaml);

                        // The grid only appears once qualifying finishes, so this is
                        // re-checked on every YAML reload until found.
                        _startingClassPositions =
                            SessionInfoParser.StartingClassPositions(_sdk.SessionInfoYaml, sessionNum);
                    }

                    // The session type advances from practice to qualifying to race
                    // without the YAML necessarily reloading.
                    if (sessionNum != _sessionTypeForNum)
                    {
                        _sessionType = SessionInfoParser.SessionType(_sdk.SessionInfoYaml, sessionNum);
                        _incidentLimit = SessionInfoParser.IncidentLimit(_sdk.SessionInfoYaml);
                        _sessionTypeForNum = sessionNum;
                    }

                    Publish(Build());
                }
                catch (Exception)
                {
                    // A torn read or a session teardown must never kill the loop.
                    Thread.Sleep(250);
                }
            }
        }

        private void ResetSessionTrackers()
        {
            _fuel.Reset();
            _liveOrder.Reset();
            _incidentsAtStop = -1;
            _selfWasOnPitRoad = false;
        }

        private void Publish(TelemetrySnapshot snap)
        {
            var h = SnapshotReady;
            if (h != null) h(snap);
        }

        private TelemetrySnapshot Build()
        {
            var snap = new TelemetrySnapshot { Connected = true };
            snap.Conditions = ReadConditions();
            snap.HudContext = (_sdk.GetBool("IsOnTrack") ? 1 : 0) |
                              (_sdk.GetBool("IsGarageVisible") ? 2 : 0) |
                              (_sdk.GetBool("IsReplayPlaying") ? 4 : 0);

            if (_playerCarIdx < 0 || _drivers.Count == 0) return snap;
            snap.InSession = true;

            // SessionTime is monotonic, unlike SessionTimeRemain which resets between
            // sessions - the right basis for timing pit stops.
            double sessionTime = _sdk.GetDouble("SessionTime", 0, -1.0);

            snap.SelfLastLap = _sdk.GetFloat("CarIdxLastLapTime", _playerCarIdx, -1f);

            var rows = ReadRows(sessionTime);

            // Needs the field, so it cannot run inside ReadConditions above: race pace
            // is taken from everyone's laps, not just ours.
            ReadRaceDistance(snap.Conditions, rows);

            // Needs our own row and the class we are driving, so likewise.
            ReadTyreLife(snap.Conditions, rows);

            // Fuel needs TO GO from ReadRaceDistance above.
            ReadFuel(snap.Conditions);
            ReadIncidents(snap.Conditions);

            ApplyReferenceLap(snap, rows);

            // Both score a driver against the rest of the field, so they need every car;
            // the list is windowed only afterwards.
            PredictIRating(rows);
            ComputeRaceStory(rows);

            snap.Rows = WindowAroundSelf(rows);

            // Its own failure must never take the relative down with it.
            try
            {
                snap.PitMap = PitMap.Build(_sdk, _drivers, _playerCarIdx, sessionTime);
                if (snap.PitMap != null) snap.PitMap.IsRace = _sessionType.IndexOf("Race", StringComparison.OrdinalIgnoreCase) >= 0;
            }
            catch (Exception) { snap.PitMap = null; }
            return snap;
        }

        /// <summary>
        /// Builds one row per car on track, in track-position order relative to us,
        /// furthest ahead first - the order the Relative box lists them in.
        /// </summary>
        private List<RelativeRow> ReadRows(double sessionTime)
        {
            int selfLap = _sdk.GetInt("CarIdxLap", _playerCarIdx, -1);
            float selfPct = _sdk.GetFloat("CarIdxLapDistPct", _playerCarIdx, 0f);
            float selfEst = _sdk.GetFloat("CarIdxEstTime", _playerCarIdx, 0f);

            // EstTime runs on each car's class estimated lap, so that is the base used
            // to unwrap across the line and to convert between classes.
            float selfClassLap = ClassLapTime(_playerCarIdx);

            var rows = new List<RelativeRow>();
            var sortKeys = new Dictionary<RelativeRow, float>();

            for (int i = 0; i < MaxCars; i++)
            {
                DriverEntry drv;
                if (!_drivers.TryGetValue(i, out drv)) continue;
                if (drv.IsSpectator) continue;

                int lap = _sdk.GetInt("CarIdxLap", i, -1);
                if (lap < 0) continue;

                // Pit transitions are tracked for every car, pace car included: skipping
                // it below must not skip its history.
                bool onPitRoad = _sdk.GetBool("CarIdxOnPitRoad", i);
                _pits.Update(i, onPitRoad, lap, sessionTime);

                if (drv.IsPaceCar) continue;

                float pct = _sdk.GetFloat("CarIdxLapDistPct", i, -1f);
                _liveOrder.Update(i, drv.CarClassId, lap, pct);
                if (pct < 0f) continue;   // not in the world (towing, garage)
                float est = _sdk.GetFloat("CarIdxEstTime", i, 0f);
                float carClassLap = ClassLapTime(i);

                // A car the far side of the line is close on track but a lap away in the
                // raw figures, so a lap is added back. The gap is timed for whichever car
                // is behind: ours to a car ahead, theirs to us for a car behind.
                float rel = pct - selfPct;
                int wrapAdj = rel > 0.5f ? -1 : (rel < -0.5f ? 1 : 0);
                bool ahead = rel + wrapAdj > 0f;
                float delta = ahead
                    ? est * (selfClassLap / carClassLap) - selfEst + wrapAdj * selfClassLap
                    : est - selfEst * (carClassLap / selfClassLap) + wrapAdj * carClassLap;
                int lapDelta = lap - selfLap - wrapAdj;

                var row = new RelativeRow();
                row.CarIdx = i;
                row.UserName = drv.UserName;
                row.CarNumber = drv.CarNumber;
                row.CarId = drv.CarId;
                row.CarClassId = drv.CarClassId;
                row.IRating = drv.IRating;
                row.ClassPosition = _sdk.GetInt("CarIdxClassPosition", i, 0);

                // Overall position reads 0 before a race starts, so fall back to class
                // position and keep the column filled in practice and qualifying.
                row.Position = _sdk.GetInt("CarIdxPosition", i, 0);
                if (row.Position <= 0) row.Position = row.ClassPosition;

                row.Delta = delta;
                row.LapDelta = lapDelta;
                row.IsSelf = (i == _playerCarIdx);
                row.OnPitRoad = onPitRoad;
                row.LastLap = _sdk.GetFloat("CarIdxLastLapTime", i, -1f);
                row.BestLap = _sdk.GetFloat("CarIdxBestLapTime", i, -1f);

                ApplyPitState(row, i, lap, onPitRoad, sessionTime);

                // Blue flag case: a faster class closing from behind, by class reference lap.
                row.FasterClassBehind = FasterClassWindow > 0f && !ahead && !row.IsSelf && !onPitRoad &&
                    drv.CarClassEstLapTime > 0f && selfClassLap > 0f &&
                    drv.CarClassEstLapTime < selfClassLap - SameClassToleranceSec &&
                    -delta <= FasterClassWindow;

                rows.Add(row);
                sortKeys[row] = pct + wrapAdj;
            }

            rows.Sort(delegate(RelativeRow a, RelativeRow b)
            {
                return sortKeys[b].CompareTo(sortKeys[a]);
            });
            return rows;
        }

        /// <summary>Fills in the pit state, tyre age and stop clock for one row.</summary>
        private void ApplyPitState(RelativeRow row, int carIdx, int lap,
                                   bool onPitRoad, double sessionTime)
        {
            row.PittedOnLap = _pits.PittedOnLap(carIdx);
            // Tyre age only means something once they have been seen to stop.
            row.TyreAge = row.PittedOnLap >= 0 ? Math.Max(0, lap - row.PittedOnLap) : -1;

            // The tyre-life reading may assume a race started on fresh rubber, which the
            // L12 column above must not - see RelativeRow.TyreAgeForLife.
            bool isRace = _sessionType.IndexOf("Race", StringComparison.OrdinalIgnoreCase) >= 0;
            row.TyreAgeForLife = row.TyreAge >= 0
                ? row.TyreAge
                : (isRace && lap >= 1 ? lap : -1);
            row.PitTime = _pits.PitTime(carIdx, sessionTime);
            row.PitTimeRunning = onPitRoad && row.PitTime >= 0;

            if (!_pits.HasRun(carIdx)) row.Pit = PitState.None;   // still on the pre-session grid
            else if (onPitRoad) row.Pit = PitState.InPits;
            else if (_pits.IsOnOutLap(carIdx, lap)) row.Pit = PitState.OutLap;
            else if (row.PittedOnLap >= 0) row.Pit = PitState.Pitted;
            else row.Pit = PitState.None;
        }

        /// <summary>
        /// Resolves the lap the LAST column is coloured against and marks each row
        /// against it. Normally our own last lap; sitting in the pits with none of our
        /// own, the field median stands in so the column still means something.
        /// </summary>
        private static void ApplyReferenceLap(TelemetrySnapshot snap, List<RelativeRow> rows)
        {
            float reference = snap.SelfLastLap;
            if (reference <= 0f)
            {
                var laps = new List<float>();
                foreach (var r in rows) if (r.LastLap > 0f) laps.Add(r.LastLap);
                if (laps.Count > 0)
                {
                    laps.Sort();
                    reference = laps[laps.Count / 2];
                }
            }

            snap.ReferenceLap = reference;

            foreach (var r in rows)
            {
                r.ReferenceLap = reference;
                if (r.LastLap > 0f && reference > 0f && !r.IsSelf)
                {
                    r.LastLapVsSelf = r.LastLap - reference;
                    r.HasLapCompare = true;
                }
            }
        }

        /// <summary>Trims the ordered field to the rows around our own car.</summary>
        private List<RelativeRow> WindowAroundSelf(List<RelativeRow> rows)
        {
            int selfPos = rows.FindIndex(delegate(RelativeRow r) { return r.IsSelf; });
            if (selfPos < 0) return rows;

            int first = Math.Max(0, selfPos - RowsEachSide);
            int last = Math.Min(rows.Count - 1, selfPos + RowsEachSide);

            var windowed = new List<RelativeRow>(last - first + 1);
            for (int i = first; i <= last; i++) windowed.Add(rows[i]);
            return windowed;
        }

        /// <summary>
        /// Fills in each car's predicted iRating change, as if the session ended with the
        /// field in its current order. Runs outside a race too, where the question is
        /// still reasonable even though the rating only moves on a race result. Track
        /// position means nothing in practice, cars joining at different times on
        /// unrelated laps, so the field is ranked on best lap there instead. It needs the
        /// whole field, so it runs before the list is windowed around the player.
        /// </summary>
        private void PredictIRating(List<RelativeRow> rows)
        {
            bool isRace = _sessionType.IndexOf("Race", StringComparison.OrdinalIgnoreCase) >= 0;

            // A car needs a rating to be scored at all, so rookies and AI are excluded.
            // Having no lap yet is different: early in practice most of the field has no
            // time, yourself included, so they are kept and ranked last - where a session
            // ending now would leave them.
            var rated = new List<RelativeRow>();
            foreach (var r in rows)
            {
                if (r.IRating <= 0) continue;
                if (isRace && r.Position <= 0) continue;
                rated.Add(r);
            }

            if (rated.Count < 2) return;

            // iRacing scores each class as its own race, so a multiclass field is
            // predicted one class at a time.
            var byClass = new Dictionary<int, List<RelativeRow>>();
            foreach (var r in rated)
            {
                List<RelativeRow> list;
                if (!byClass.TryGetValue(r.CarClassId, out list))
                    byClass[r.CarClassId] = list = new List<RelativeRow>();
                list.Add(r);
            }
            foreach (var cls in byClass.Values) PredictClass(cls, isRace);
        }

        /// <summary>Predicts one class, ranked within the rated subset so excluded cars leave no gap.</summary>
        private static void PredictClass(List<RelativeRow> rated, bool isRace)
        {
            if (rated.Count < 2) return;

            if (isRace)
            {
                rated.Sort(delegate(RelativeRow a, RelativeRow b) { return a.Position.CompareTo(b.Position); });
            }
            else
            {
                rated.Sort(delegate(RelativeRow a, RelativeRow b)
                {
                    bool la = a.BestLap > 0, lb = b.BestLap > 0;
                    if (la && lb) return a.BestLap.CompareTo(b.BestLap);
                    if (la) return -1;      // a has a time, b does not
                    if (lb) return 1;
                    return 0;               // neither has run: leave them level
                });
            }

            var entries = new List<IRatingEntry>(rated.Count);
            for (int i = 0; i < rated.Count; i++)
            {
                entries.Add(new IRatingEntry
                {
                    FinishRank = i + 1,
                    StartIRating = rated[i].IRating,
                    // Everyone on track counts as started; the non-starter branch is for
                    // registered-but-absent entries, invisible from here.
                    Started = true
                });
            }

            double[] changes = IRatingPredictor.Predict(entries);
            for (int i = 0; i < rated.Count && i < changes.Length; i++)
            {
                rated[i].IRatingChange = (float)changes[i];
                rated[i].HasIRatingChange = true;
                rated[i].IRatingFromRace = isRace;
            }
        }

        /// <summary>
        /// Fills in how many class positions each car has gained or lost since the start,
        /// from the parsed grid. Practice, qualifying, and a race before its grid is
        /// parsed all leave every row without a reading.
        /// </summary>
        private void ComputeRaceStory(List<RelativeRow> rows)
        {
            if (_startingClassPositions.Count == 0) return;

            foreach (var r in rows)
            {
                int startPos;
                if (!_startingClassPositions.TryGetValue(r.CarIdx, out startPos)) continue;
                if (startPos <= 0 || r.ClassPosition <= 0) continue;

                // Live order moves mid-lap; the scored figure only at the line.
                int live = _liveOrder.ClassPosition(r.CarIdx);
                int now = live > 0 ? live : r.ClassPosition;
                r.PositionsGained = startPos - now;
                r.HasPositionsGained = true;
            }
        }

        /// <summary>
        /// Fuel aboard against laps still to run. TO GO counts the lap in progress, so the
        /// part of it already driven is taken off.
        /// </summary>
        private void ReadFuel(Conditions c)
        {
            float fuel = _sdk.GetFloat("FuelLevel", 0, -1f);
            int lap = _sdk.GetInt("CarIdxLap", _playerCarIdx, -1);
            bool onPit = _sdk.GetBool("CarIdxOnPitRoad", _playerCarIdx);
            _fuel.Update(lap, fuel, onPit);
            c.OnPitRoad = onPit;

            c.FuelLevel = fuel;
            c.BurnPerLap = _fuel.BurnPerLap;
            if (fuel < 0f || c.BurnPerLap <= 0f) return;

            c.FuelLaps = fuel / c.BurnPerLap;
            if (!c.IsRace || c.LapsRemaining < 0) return;

            float pct = _sdk.GetFloat("CarIdxLapDistPct", _playerCarIdx, 0f);
            double needed = Math.Max(0.0, c.LapsRemaining - Math.Max(0f, pct));
            c.FuelShort = c.FuelLaps < needed;
            c.FuelMarginLaps = c.FuelLaps - needed;
            c.FuelSavePerLap = FuelTracker.SaveToReach(fuel, c.BurnPerLap, needed);
        }

        /// <summary>Our incident count, with the part since our last pit exit.</summary>
        private void ReadIncidents(Conditions c)
        {
            if (!_sdk.HasVar("PlayerCarMyIncidentCount")) return;
            int count = _sdk.GetInt("PlayerCarMyIncidentCount", 0, 0);
            bool onPit = _sdk.GetBool("CarIdxOnPitRoad", _playerCarIdx);
            if (_selfWasOnPitRoad && !onPit) _incidentsAtStop = count;
            _selfWasOnPitRoad = onPit;

            c.Incidents = count;
            c.IncidentLimit = _incidentLimit;
            c.IncidentsSinceStop = _incidentsAtStop >= 0 ? Math.Max(0, count - _incidentsAtStop) : -1;
        }

        private Conditions ReadConditions()
        {
            var c = new Conditions();
            c.Valid = true;
            c.AirTemp = _sdk.GetFloat("AirTemp", 0, 0f);
            // TrackTempCrew is what the crew reports, matching the in-game readout.
            c.TrackTemp = _sdk.HasVar("TrackTempCrew")
                ? _sdk.GetFloat("TrackTempCrew", 0, 0f)
                : _sdk.GetFloat("TrackTemp", 0, 0f);
            c.Humidity = _sdk.GetFloat("RelativeHumidity", 0, 0f);
            c.WindSpeedMs = _sdk.GetFloat("WindVel", 0, 0f);
            c.WindDir = _sdk.GetFloat("WindDir", 0, 0f);
            c.CarYawNorth = _sdk.GetFloat("YawNorth", 0, 0f);
            c.TrackWetness = _sdk.GetInt("TrackWetness", 0, 0);
            c.Skies = _sdk.GetInt("Skies", 0, -1);
            c.Precipitation = _sdk.GetFloat("Precipitation", 0, 0f);
            c.Speed = _sdk.GetFloat("Speed", 0, 0f);
            // irsdk_caution | irsdk_cautionWaving.
            c.Caution = (_sdk.GetInt("SessionFlags", 0, 0) & (0x4000 | 0x8000)) != 0;
            // DisplayUnits: 0 = imperial, 1 = metric.
            c.Metric = _sdk.GetInt("DisplayUnits", 0, 1) != 0;

            // Race distance needs the field for a pace estimate, so Build fills it in
            // once the rows have been read. Outside a session that never happens, which
            // is correct: there is no race to count down.
            ReadGrip(c);
            return c;
        }

        /// <summary>
        /// Scores the conditions just read. Everything it needs is already on the
        /// Conditions object, so this adds no SDK reads of its own.
        /// </summary>
        private void ReadGrip(Conditions c)
        {
            c.GripPercent = GripModel.Evaluate(
                c.TrackTemp, c.AirTemp, c.Humidity,
                c.WindSpeedMs, c.WindRelativeToCar,
                c.TrackWetness, c.Precipitation);

            // Before the sim reports a session the weather block reads all zeroes, which
            // would score as a freezing track rather than as no data.
            c.HasGrip = c.TrackWetness > 0 || c.TrackTemp > 0f;
        }

        /// <summary>
        /// Fills in how much grip is left in our own tyres. Unlike the grip coefficient,
        /// which describes the track everyone is sharing, this is about one car - ours -
        /// so it needs the player's row and the class of car being driven.
        /// </summary>
        private void ReadTyreLife(Conditions c, List<RelativeRow> rows)
        {
            c.TyreLifePercent = 100.0;
            c.HasTyreLife = false;
            if (rows == null) return;

            RelativeRow self = null;
            foreach (var r in rows) if (r.IsSelf) { self = r; break; }
            if (self == null) return;

            string className = "";
            DriverEntry drv;
            if (_drivers.TryGetValue(_playerCarIdx, out drv)) className = drv.CarClassShortName;

            double life = TyreModel.Evaluate(self.TyreAgeForLife, className, TyreLifeScale);

            // A negative reading means the age of the set is genuinely unknown, which the
            // bar shows as a dash rather than inventing a number for.
            if (life < 0) return;

            c.TyreLifePercent = life;
            c.HasTyreLife = true;
        }

        /// <summary>
        /// Laps left to run. A lap-limited race reports a real count; a timed race gives
        /// only a clock, so the remaining time is divided by our lap pace.
        /// </summary>
        private void ReadRaceDistance(Conditions c, List<RelativeRow> rows)
        {
            c.IsRace = _sessionType.IndexOf("Race", StringComparison.OrdinalIgnoreCase) >= 0;
            c.LapsRemaining = -1;
            c.LapsAreEstimated = false;
            if (!c.IsRace) return;

            const int Unlimited = 32767;

            int lapsRemain = _sdk.GetInt("SessionLapsRemainEx", 0, Unlimited);
            if (lapsRemain >= 0 && lapsRemain < Unlimited)
            {
                c.LapsRemaining = lapsRemain;
                return;
            }

            // Timed race: estimate from the clock and the field's pace.
            double timeRemain = _sdk.GetDouble("SessionTimeRemain", 0, -1.0);

            // No pace yet means no honest estimate, and LapsRemaining returns -1 rather
            // than guessing. Guessing is what made a four-hour Nordschleife race read
            // 122 laps: a default lap time divided into a long race is a number with no
            // relationship to the track. "-" is correct until the field has run a lap.
            int laps = RaceDistance.LapsRemaining(timeRemain, RaceDistance.Pace(rows));
            if (laps < 0) return;

            c.LapsRemaining = laps;
            c.LapsAreEstimated = true;
        }


        /// <summary>
        /// The sim's estimated lap for a car's class, which CarIdxEstTime is measured
        /// against. Falls back to our own lap times, then 90s, when the YAML has none.
        /// </summary>
        private float ClassLapTime(int carIdx)
        {
            DriverEntry drv;
            if (_drivers.TryGetValue(carIdx, out drv) && drv.CarClassEstLapTime > 0f)
                return drv.CarClassEstLapTime;
            return EstimateLapTime();
        }

        /// <summary>
        /// Rough lap length for unwrapping deltas across the start line, in seconds.
        ///
        /// Only ever added to or subtracted from a delta to bring a car the far side of
        /// the line into our frame, so an approximate figure is fine and the 90s fallback
        /// is harmless - a wrong constant shifts one delta, and only until a real lap
        /// time arrives. Do NOT use it to count laps: dividing a race duration by a
        /// guessed lap time produces a confident number that is simply wrong. RacePace
        /// exists for that, and returns -1 rather than guessing.
        /// </summary>
        private float EstimateLapTime()
        {
            float best = _sdk.GetFloat("LapBestLapTime", 0, -1f);
            if (best > 0f) return best;
            float last = _sdk.GetFloat("LapLastLapTime", 0, -1f);
            if (last > 0f) return last;
            return 90f;
        }

        public void Dispose() { Stop(); _sdk.Dispose(); }
    }
}
