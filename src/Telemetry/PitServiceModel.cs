using System;

namespace RelativePlus.Telemetry
{
    /// <summary>
    /// Estimates how long our own stop will take from the pit service settings, and learns
    /// the car's real fuel rate and tyre time from our stops. Fuel and tyres are treated as
    /// running at the same time, so the longer of the two sets the stop.
    /// </summary>
    internal sealed class PitServiceModel
    {
        // irsdk_PitSvFlags.
        public const int TyreLF = 0x01, TyreRF = 0x02, TyreLR = 0x04, TyreRR = 0x08;
        public const int FuelFill = 0x10, FastRepair = 0x40;

        /// <summary>Starting guesses until a stop of our own has been measured.</summary>
        public double DefaultFuelRate = 2.5;      // litres per second
        public double DefaultTyreTime = 18.0;     // all four, seconds

        /// <summary>When above zero, used instead of anything estimated.</summary>
        public double ManualServiceTime;

        private double _fuelRate = -1, _tyreTime = -1;

        // In-progress stop measurement.
        private bool _inStall;
        private double _stallStart, _fuelStart, _lastTime, _lastFuel, _fuelingTime;
        private int _flagsAtStop;

        public double FuelRate { get { return _fuelRate > 0 ? _fuelRate : DefaultFuelRate; } }
        public double TyreTime { get { return _tyreTime > 0 ? _tyreTime : DefaultTyreTime; } }
        public bool IsLearned { get { return _fuelRate > 0 || _tyreTime > 0; } }

        public void Forget() { _fuelRate = _tyreTime = -1; _inStall = false; }

        public static int TyreCount(int flags)
        {
            int n = 0;
            if ((flags & TyreLF) != 0) n++;
            if ((flags & TyreRF) != 0) n++;
            if ((flags & TyreLR) != 0) n++;
            if ((flags & TyreRR) != 0) n++;
            return n;
        }

        /// <summary>
        /// Seconds of service the current settings ask for. fuelToAdd is clamped to the
        /// room left in the tank when the capacity is known (above zero).
        /// </summary>
        public double Estimate(int flags, double fuelToAdd, double fuelLevel,
                               double tankCapacity, double repairLeft)
        {
            if (ManualServiceTime > 0) return ManualServiceTime;

            double fuel = 0;
            if ((flags & FuelFill) != 0 && fuelToAdd > 0)
            {
                double add = fuelToAdd;
                if (tankCapacity > 0) add = Math.Min(add, Math.Max(0, tankCapacity - fuelLevel));
                fuel = add / FuelRate;
            }

            double tyres = TyreTime * TyreCount(flags) / 4.0;

            // Fast repair skips the mandatory repair clock.
            double repair = (flags & FastRepair) != 0 ? 0 : Math.Max(0, repairLeft);
            return Math.Max(fuel, tyres) + repair;
        }

        /// <summary>Feeds our own car each tick, measuring fuel rate and tyre time while stopped.</summary>
        public void Update(bool inStall, double sessionTime, double fuelLevel, int flags)
        {
            if (inStall && !_inStall)
            {
                _inStall = true;
                _stallStart = _lastTime = sessionTime;
                _fuelStart = _lastFuel = fuelLevel;
                _fuelingTime = 0;
                _flagsAtStop = flags;   // the sim clears these as the work is done
                return;
            }

            if (inStall)
            {
                double dt = sessionTime - _lastTime;
                if (dt > 0 && dt < 1 && fuelLevel > _lastFuel + 1e-4) _fuelingTime += dt;
                _lastTime = sessionTime;
                _lastFuel = fuelLevel;
                return;
            }

            if (_inStall) Finish(sessionTime, fuelLevel);
            _inStall = false;
        }

        private void Finish(double sessionTime, double fuelLevel)
        {
            double stall = sessionTime - _stallStart;
            double added = fuelLevel - _fuelStart;

            // Rate only from a fill long enough to be more than tick noise.
            if (added > 1 && _fuelingTime > 2)
            {
                double rate = added / _fuelingTime;
                _fuelRate = _fuelRate > 0 ? 0.5 * (_fuelRate + rate) : rate;
            }

            // Tyres set the stop only when it ran clearly longer than the fuel did.
            int tyres = TyreCount(_flagsAtStop);
            if (tyres > 0 && stall > _fuelingTime + 2 && stall < 120)
            {
                double four = stall * 4.0 / tyres;
                _tyreTime = _tyreTime > 0 ? 0.5 * (_tyreTime + four) : four;
            }
        }
    }
}
