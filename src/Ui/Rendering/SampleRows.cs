using System.Collections.Generic;
using RelativePlus.Telemetry;

namespace RelativePlus.Ui.Rendering
{
    /// <summary>
    /// Representative rows used only to align the overlay in edit mode.
    /// </summary>
    internal static class SampleRows
    {
        public static List<RelativeRow> Build()
        {
            return new List<RelativeRow>
            {
                // Stage 4: old stop - time cleared, age keeps counting up.
                new RelativeRow { CarIdx = -1, UserName = "Sam Hale", CarId = 55, Pit = PitState.Pitted, PittedOnLap = 14,
                    TyreAge = 12, PitTime = 27.4, LastLap = 91.51f,
                    LastLapVsSelf = 0.61f, HasLapCompare = true,
                    IRating = 2410, IRatingChange = 18f, HasIRatingChange = true,
                    IRatingFromRace = true,
                    PositionsGained = 3, HasPositionsGained = true },
                // Stage 3: a few laps on - age plus the frozen time.
                new RelativeRow { CarIdx = -2, UserName = "Kit Moran", CarId = 174, IsSelf = true,
                    Pit = PitState.Pitted, PittedOnLap = 12, TyreAge = 2, PitTime = 24.9,
                    LastLap = 90.90f,
                    IRating = 1315, IRatingChange = -7f, HasIRatingChange = true,
                    IRatingFromRace = true,
                    PositionsGained = -1, HasPositionsGained = true },
                // Stage 2: out lap - green OUT with the frozen time.
                new RelativeRow { CarIdx = -3, UserName = "Joe Marsh", CarId = 93, Pit = PitState.OutLap,
                    PittedOnLap = 19, TyreAge = 0, PitTime = 31.2, LastLap = 90.02f,
                    LastLapVsSelf = -0.88f, HasLapCompare = true,
                    IRating = 3379, IRatingChange = 5f, HasIRatingChange = true,
                    IRatingFromRace = true,
                    PositionsGained = 1, HasPositionsGained = true },
                // Never pitted. Unchanged position, which is the blue dash; a faster class, so the blue bar too.
                new RelativeRow { CarIdx = -4, UserName = "Ned Fairley", CarId = 111, Pit = PitState.None,
                    FasterClassBehind = true,
                    LastLap = 92.34f, LastLapVsSelf = 1.44f, HasLapCompare = true,
                    IRating = 1770, IRatingChange = 0f, HasIRatingChange = true,
                    IRatingFromRace = true,
                    PositionsGained = 0, HasPositionsGained = true },
                // Stage 1: in the box, clock running. Widest text - two digits, which is
                // what the column has to be sized for.
                new RelativeRow { CarIdx = -5, UserName = "Rowan Pettigrew", CarId = 146, Pit = PitState.InPits,
                    PittedOnLap = 20, TyreAge = 0, PitTime = 12.6, PitTimeRunning = true,
                    LastLap = 91.02f, LastLapVsSelf = 0.12f, HasLapCompare = true,
                    IRating = 1053, IRatingChange = -124f, HasIRatingChange = true,
                    IRatingFromRace = true,
                    PositionsGained = -12, HasPositionsGained = true },
                // Boundary: exactly 5 laps old, time still visible.
                new RelativeRow { CarIdx = -6, UserName = "Dale Ashcroft", CarId = 216, Pit = PitState.Pitted,
                    PittedOnLap = 9, TyreAge = 5, PitTime = 26.1, LastLap = 90.55f,
                    LastLapVsSelf = -0.35f, HasLapCompare = true,
                    IRating = 1642, IRatingChange = 37f, HasIRatingChange = true,
                    PositionsGained = 5, HasPositionsGained = true },
                new RelativeRow { CarIdx = -7, UserName = "Ava Lindqvist", Pit = PitState.Pitted,
                    PittedOnLap = 8, TyreAge = 6, PitTime = 22.8, LastLap = 91.20f,
                    LastLapVsSelf = 0.30f, HasLapCompare = true },
            };
        }
    }
}
