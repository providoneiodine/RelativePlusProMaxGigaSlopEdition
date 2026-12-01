using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace RelativePlus.Telemetry
{
    /// <summary>What the pit map window draws, built once per tick on the telemetry thread.</summary>
    internal sealed class PitMapData
    {
        public List<MapCar> Cars = new List<MapCar>();
        public TrackShape Shape;              // null until a lap is recorded
        public bool RecordingShape;
        public float EntryPct = -1f, ExitPct = -1f;

        public bool PlayerOnPitRoad;
        public bool ShowPit;                 // on pit road and in the car, spawned into the box included
        public bool PlayerEnteredFromTrack;  // false for a garage spawn into the box
        public double SessionTime;

        public RejoinPrediction Prediction = new RejoinPrediction();
        public float TimeLost;               // seconds, what the ring is placed with
        public float ServiceTime;
        public bool LaneLearned;
        public bool ServiceLearned;
        public bool Caution;
        public bool IsRace;                  // position means nothing outside a race

        /// <summary>Rejoin points for whole steps of total pit-lane time (drive plus stop); value is the time label in seconds.</summary>
        public List<KeyValuePair<float, int>> Steps = new List<KeyValuePair<float, int>>();
        public float EstimatedPitTime;

        /// <summary>Time lost if we left the box this instant; NaN when it equals TimeLost (no stop left to skip).</summary>
        public float LeaveNowLost = float.NaN;
        public int LeaveNowPosition;
        public float LeaveNowPct;
    }

    /// <summary>
    /// Owns the pit-exit models and feeds them from the SDK each tick. Learned data lives
    /// beside the config: pitlane.dat for lanes, tracks\*.track for outlines.
    /// </summary>
    internal sealed class PitMapService
    {
        private const int MaxCars = 64;
        private const int SurfNotInWorld = -1, SurfOnTrack = 3;

        // irsdk_Flags caution bits.
        private const int FlagCaution = 0x4000, FlagCautionWaving = 0x8000;

        private readonly PitLossModel _lane;
        private readonly PitServiceModel _service = new PitServiceModel();
        private readonly TrackOutlineRecorder _outline;
        private readonly Dictionary<int, EstCurve> _curves = new Dictionary<int, EstCurve>();

        private bool _selfWasOnPit;
        private bool _selfEnteredFromTrack;
        private bool _selfStopped;
        private int _serviceCarId = -1;

        /// <summary>Lane loss used before any stop has been timed at this track.</summary>
        public float DefaultLaneLoss = 25f;

        /// <summary>Starting guesses until measured: exit loss past the line, and launch overhead from a standstill.</summary>
        public float DefaultExitLoss = 3.5f;
        public float DefaultLaunch = 1.5f;

        // Our last standstill in the box, where the drive to the exit line is timed from.
        private bool _hasStill;
        private double _stillTime;
        private float _stillPct;
        private float _trackMetres, _pitLimit;

        public PitServiceModel Service { get { return _service; } }

        public PitMapService(string dataDir)
        {
            _lane = new PitLossModel(Path.Combine(dataDir, "pitlane.dat"));
            _outline = new TrackOutlineRecorder(Path.Combine(dataDir, "tracks"));
        }

        /// <summary>Called on every session YAML reload.</summary>
        public void OnSessionInfo(string yaml)
        {
            string key = TrackKey(yaml);
            if (key != _lane.TrackKey) _curves.Clear();
            _lane.SetTrack(key);
            _outline.SetTrack(key);
            _tankCapacity = TankCapacity(yaml);
            _trackMetres = (float)ParseD(Field(yaml, "\n TrackLength:")) * 1000f;
            _pitLimit = (float)ParseD(Field(yaml, "\n TrackPitSpeedLimit:")) / 3.6f;
        }

        public void OnSessionChange()
        {
            _lane.ResetCars();
            _selfWasOnPit = _selfEnteredFromTrack = _selfStopped = _hasStill = false;
        }

        private double _tankCapacity;

        public PitMapData Build(IrSdk sdk, Dictionary<int, DriverEntry> drivers, int playerIdx,
                                double sessionTime)
        {
            var data = new PitMapData { SessionTime = sessionTime };
            DriverEntry selfDrv;
            if (playerIdx < 0 || !drivers.TryGetValue(playerIdx, out selfDrv)) return data;

            if (selfDrv.CarId != _serviceCarId)
            {
                _service.Forget();   // fuel rate and tyre time belong to one car
                _serviceCarId = selfDrv.CarId;
            }

            for (int i = 0; i < MaxCars; i++)
            {
                DriverEntry drv;
                if (!drivers.TryGetValue(i, out drv) || drv.IsSpectator || drv.IsPaceCar) continue;

                int lap = sdk.GetInt("CarIdxLap", i, -1);
                float pct = sdk.GetFloat("CarIdxLapDistPct", i, -1f);
                int surface = sdk.GetInt("CarIdxTrackSurface", i, SurfNotInWorld);
                bool onPit = sdk.GetBool("CarIdxOnPitRoad", i);
                float est = sdk.GetFloat("CarIdxEstTime", i, 0f);

                _lane.Update(i, i == playerIdx, onPit, surface, pct, est, drv.CarClassEstLapTime, sessionTime);
                if (lap < 0 || pct < 0f || surface == SurfNotInWorld) continue;

                // Only racing cars teach the curve; pit lane and off-track times are not race pace.
                if (!onPit && surface == SurfOnTrack) Curve(drv).Add(pct, est);

                data.Cars.Add(new MapCar
                {
                    CarIdx = i, ClassId = drv.CarClassId, CarNumber = drv.CarNumber,
                    Lap = lap, Pct = pct, Est = est, OnPitRoad = onPit,
                    IsSelf = i == playerIdx, ClassColor = drv.CarClassColor
                });
            }

            UpdateSelf(sdk, data, playerIdx, sessionTime);
            Predict(sdk, data, selfDrv, playerIdx, sessionTime);
            return data;
        }

        private void UpdateSelf(IrSdk sdk, PitMapData data, int playerIdx, double sessionTime)
        {
            bool onPit = sdk.GetBool("CarIdxOnPitRoad", playerIdx);
            int surface = sdk.GetInt("CarIdxTrackSurface", playerIdx, SurfNotInWorld);
            bool inStall = sdk.GetBool("PlayerCarInPitStall");

            // A spawn from the garage lands straight in the box, which is not entering pit road.
            if (onPit && !_selfWasOnPit)
            {
                _selfEnteredFromTrack = surface != PitLossModel.SurfInPitStall && surface != SurfNotInWorld;
                _selfStopped = false;
            }
            if (onPit && inStall) _selfStopped = true;

            float selfPct = sdk.GetFloat("CarIdxLapDistPct", playerIdx, -1f);
            if (onPit && inStall && sdk.GetFloat("Speed") < 0.5f && selfPct >= 0f)
            {
                _hasStill = true; _stillTime = sessionTime; _stillPct = selfPct;
            }
            if (!onPit && _selfWasOnPit && _hasStill && surface != SurfNotInWorld)
            {
                // Launch overhead is what the drive took beyond the distance at the limit.
                float d = DistanceToLine(_stillPct, selfPct);
                if (d >= 0f) _lane.AddLaunch((float)(sessionTime - _stillTime) - d / PitLimit);
            }
            if (!onPit) { _selfEnteredFromTrack = false; _hasStill = false; }
            _selfWasOnPit = onPit;

            data.PlayerOnPitRoad = onPit;
            data.ShowPit = onPit && surface != SurfNotInWorld;
            data.PlayerEnteredFromTrack = _selfEnteredFromTrack;

            _service.Update(inStall, sessionTime, sdk.GetFloat("FuelLevel"), sdk.GetInt("PitSvFlags"));

            float pct = sdk.GetFloat("CarIdxLapDistPct", playerIdx, -1f);
            bool replay = sdk.GetBool("IsReplayPlaying");
            // Approaching-pits (2) is still the racing line, and a brief off (0) only bends the trace a little.
            bool clean = !onPit && !replay && (surface == SurfOnTrack || surface == 2 || surface == 0);
            _outline.Update(pct, sessionTime, sdk.GetFloat("VelocityX"), sdk.GetFloat("VelocityY"),
                            sdk.GetFloat("Yaw"), clean);

            data.Shape = _outline.Shape;
            data.RecordingShape = _outline.IsRecording;
            data.EntryPct = _lane.EntryPct;
            data.ExitPct = _lane.ExitPct;

            int flags = sdk.GetInt("SessionFlags");
            data.Caution = (flags & (FlagCaution | FlagCautionWaving)) != 0;
        }

        private void Predict(IrSdk sdk, PitMapData data, DriverEntry selfDrv, int playerIdx,
                             double sessionTime)
        {
            EstCurve curve = Curve(selfDrv);

            data.ServiceTime = (float)_service.Estimate(
                sdk.GetInt("PitSvFlags"), sdk.GetFloat("PitSvFuel"), sdk.GetFloat("FuelLevel"),
                _tankCapacity, sdk.GetFloat("PitRepairLeft"));
            data.ServiceLearned = _service.IsLearned || _service.ManualServiceTime > 0;

            float laneLoss = _lane.LaneLoss(curve, DefaultLaneLoss);
            data.LaneLearned = _lane.IsLearned;

            // Without a learned lane, the transit is the loss plus the racing time it replaces.
            float transit = _lane.IsLearned ? _lane.LaneTransit : laneLoss;
            float selfPct = sdk.GetFloat("CarIdxLapDistPct", playerIdx, 0f);
            float exitLoss = ExitLoss;
            bool fromBox = data.PlayerOnPitRoad && (_selfStopped || !_selfEnteredFromTrack);

            if (fromBox)
            {
                // In the box or rolling out of it; a garage spawn has no stop to serve.
                float serviceLeft = 0f;
                if (_selfEnteredFromTrack && sdk.GetBool("PlayerCarInPitStall"))
                    serviceLeft = (float)Math.Max(0, data.ServiceTime - Math.Max(0, _lane.StallElapsed(playerIdx)));
                data.TimeLost = BoxLost(curve, selfPct, serviceLeft, sessionTime, exitLoss);
            }
            else
            {
                float toExit = _lane.IsLearned ? curve.Between(selfPct, _lane.ExitPct) : 0f;
                data.TimeLost = RejoinPredictor.TimeLost(
                    data.PlayerOnPitRoad, laneLoss, transit, data.ServiceTime,
                    _lane.LaneElapsed(playerIdx, sessionTime), _lane.StallElapsed(playerIdx),
                    toExit, exitLoss);
            }

            data.Prediction = RejoinPredictor.Predict(data.Cars, curve, data.TimeLost);
            LeaveNowAndRibbon(sdk, data, curve, selfPct, sessionTime, exitLoss);

            // Each step is placed by the same rule as the estimate, just with a different stop length.
            bool spawned = data.PlayerOnPitRoad && !_selfEnteredFromTrack;
            float estTotal = transit + (spawned ? 0f : data.ServiceTime);
            data.EstimatedPitTime = estTotal;
            if (data.Prediction.Valid)
            {
                MapCar self = data.Cars.Find(c => c.IsSelf);
                int first = Math.Max((int)Math.Ceiling(transit / 10f), (int)Math.Floor((estTotal - 20f) / 10f)) * 10;
                for (int k = 0; k < 6; k++)
                {
                    int total = first + 10 * k;
                    float lost = data.TimeLost + (total - estTotal);
                    data.Steps.Add(new KeyValuePair<float, int>(curve.PctAt(self.Est - lost), total));
                }
            }
        }

        /// <summary>The leave-now rejoin while service is still running, plus each car's ribbon gap and time to the exit.</summary>
        private void LeaveNowAndRibbon(IrSdk sdk, PitMapData data, EstCurve curve, float selfPct,
                                       double sessionTime, float exitLoss)
        {
            if (!data.Prediction.Valid) return;
            bool inStall = sdk.GetBool("PlayerCarInPitStall");
            if (data.PlayerOnPitRoad && _selfEnteredFromTrack && inStall)
            {
                float now = BoxLost(curve, selfPct, 0f, sessionTime, exitLoss);
                // Under half a second apart the two rings sit on top of each other, so only one is shown.
                if (data.TimeLost - now >= 0.5f)
                {
                    data.LeaveNowLost = now;
                    var alt = RejoinPredictor.Predict(data.Cars, curve, now);
                    data.LeaveNowPosition = alt.ClassPosition;
                    data.LeaveNowPct = alt.RingPct;
                }
            }

            MapCar self = data.Cars.Find(c => c.IsSelf);
            double selfT = curve.EstAt(self.Pct);
            foreach (var c in data.Cars)
            {
                if (c.IsSelf || c.OnPitRoad) continue;
                c.RejoinGap = (float)RejoinPredictor.RoadGap(curve, selfT, c.Pct, data.TimeLost);
                if (data.ExitPct >= 0f) c.ToExit = curve.Between(c.Pct, data.ExitPct);
            }
        }

        private float PitLimit { get { return _pitLimit > 1f ? _pitLimit : 60f / 3.6f; } }

        private float ExitLoss
        {
            get { float l = _lane.ExitLoss; return float.IsNaN(l) ? DefaultExitLoss : l; }
        }

        /// <summary>Metres from one lap fraction forward to the learned exit line, or -1 when either is unknown.</summary>
        private float DistanceToLine(float fromPct, float linePct)
        {
            if (_trackMetres <= 0f || fromPct < 0f || linePct < 0f) return -1f;
            return EstCurve.Wrap01(linePct - fromPct) * _trackMetres;
        }

        /// <summary>Time lost leaving from the box, or rolling out of it, with this much stop still to serve.</summary>
        private float BoxLost(EstCurve curve, float selfPct, float serviceLeft, double now, float exitLoss)
        {
            float line = _lane.ExitPct;
            float launch = _lane.Launch > 0f ? _lane.Launch : DefaultLaunch;
            float from = _hasStill ? _stillPct : selfPct;
            float d = DistanceToLine(from, line);
            if (d < 0f) return serviceLeft + launch + exitLoss;   // no exit line yet: launch plus exit loss
            float drive = RejoinPredictor.DriveTime(d, PitLimit, launch);
            double since = _hasStill ? now - _stillTime : 0;
            return RejoinPredictor.FromStall(serviceLeft, drive, since, curve.Between(selfPct, line), exitLoss);
        }

        private EstCurve Curve(DriverEntry drv)
        {
            EstCurve c;
            if (!_curves.TryGetValue(drv.CarClassId, out c))
            {
                c = new EstCurve(drv.CarClassEstLapTime);
                _curves[drv.CarClassId] = c;
            }
            return c;
        }

        // ---- Session YAML helpers ----

        /// <summary>TrackID plus config name: layouts of one circuit share a name but not a shape.</summary>
        public static string TrackKey(string yaml)
        {
            string id = Field(yaml, "\n TrackID:");
            if (id.Length == 0) return "";
            return id + "_" + Field(yaml, "\n TrackConfigName:");
        }

        private static double TankCapacity(string yaml)
        {
            double max = ParseD(Field(yaml, "\n DriverCarFuelMaxLtr:"));
            double pct = ParseD(Field(yaml, "\n DriverCarMaxFuelPct:"));
            if (max <= 0) return 0;
            return pct > 0 && pct <= 1 ? max * pct : max;
        }

        private static string Field(string yaml, string key)
        {
            if (string.IsNullOrEmpty(yaml)) return "";
            int k = yaml.IndexOf(key, StringComparison.Ordinal);
            if (k < 0) return "";
            int v = k + key.Length;
            int eol = yaml.IndexOf('\n', v);
            if (eol < 0) eol = yaml.Length;
            return yaml.Substring(v, eol - v).Trim().Trim('\r');
        }

        private static double ParseD(string s)
        {
            // Values carry units, e.g. "120.000 l".
            int sp = s.IndexOf(' ');
            if (sp > 0) s = s.Substring(0, sp);
            double d;
            return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? d : 0;
        }
    }
}
