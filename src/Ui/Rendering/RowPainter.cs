using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using RelativePlus.Configuration;
using RelativePlus.Sprites;
using RelativePlus.Telemetry;

namespace RelativePlus.Ui.Rendering
{
    /// <summary>
    /// Decides what each column of a driver row says and what colour it is.
    /// Positioning is the caller's job, so this needs no window or layout state.
    /// </summary>
    internal sealed class RowPainter
    {
        /// <summary>
        /// Laps after a stop that the stop time stays on screen. Beyond this the time
        /// is stale and only tyre age still matters, so it is dropped.
        /// </summary>
        private const int PitTimeVisibleLaps = 5;

        /// <summary>
        /// Solid triangle characters
        /// </summary>
        private const string UpArrow = "\u25B2";
        private const string DownArrow = "\u25BC";

        private readonly OverlayConfig _cfg;

        /// <summary>How long the race story column lights up after a place changes hands.</summary>
        private const int FlashMs = 700;

        private sealed class StoryFlash { public int Value; public long Until; public bool Gain; }

        /// <summary>Last race story figure per car, so a change flashes once and only once.</summary>
        private readonly Dictionary<int, StoryFlash> _story = new Dictionary<int, StoryFlash>();

        /// <summary>
        /// Manufacturer icon sprite sheet, loaded once. Null when the file is missing
        /// </summary>
        private readonly BitmapImage _sheet;

        public RowPainter(OverlayConfig cfg)
        {
            _cfg = cfg;
            _sheet = LoadSheet();
        }

        /// <summary>
        /// Loads the manufacturer sprite sheet from beside the exe
        /// </summary>
        private static BitmapImage LoadSheet()
        {
            try
            {
                string path = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
                                                      "car_manufacturer.png");
                if (!System.IO.File.Exists(path)) return null;

                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.UriSource = new Uri(path, UriKind.Absolute);
                bmp.EndInit();
                bmp.Freeze();
                return bmp;
            }
            catch (Exception) { return null; }
        }

        /// <summary>
        /// Manufacturer icons cropped out of the sheet, keyed by car id
        /// </summary>
        private readonly Dictionary<int, CroppedBitmap> _carIcons =
            new Dictionary<int, CroppedBitmap>();

        /// <summary>
        /// The manufacturer icon for a car, or null when it has none
        /// </summary>
        private CroppedBitmap CarIcon(int carId)
        {
            CroppedBitmap cached;
            if (_carIcons.TryGetValue(carId, out cached)) return cached;

            CroppedBitmap icon = null;
            int col, row;
            if (_sheet != null &&
                ManufacturerSprites.TryGetSpritePosition(carId, out col, out row))
            {
                // Cropped to the logo bounds rather than the full cell
                var crop = ManufacturerSprites.GetTightRect(col, row);
                icon = new CroppedBitmap(_sheet,
                    new Int32Rect(crop.X, crop.Y, crop.Width, crop.Height));
                icon.Freeze();
            }

            _carIcons[carId] = icon;
            return icon;
        }

        /// <summary>
        /// Fills in one row's columns from its data
        /// </summary>
        public void Paint(RowVisual rv, RelativeRow r)
        {
            rv.Pit.Visibility = Visibility.Visible;
            rv.Last.Visibility = Visibility.Visible;

            rv.Pit.FontSize = Math.Max(8, _cfg.FontSize - 2);
            rv.Last.FontSize = Math.Max(8, _cfg.FontSize);

            // Manufacturer icon, cropped from the shared sprite sheet.
            var icon = _cfg.ShowCarIcon ? CarIcon(r.CarId) : null;
            if (icon != null)
            {
                rv.CarIcon.Visibility = Visibility.Visible;
                rv.CarIcon.Source = icon;
            }
            else
            {
                rv.CarIcon.Visibility = Visibility.Collapsed;
            }

            rv.Faster.Visibility = r.FasterClassBehind ? Visibility.Visible : Visibility.Collapsed;

            rv.Extra.Visibility = Visibility.Visible;
            rv.Extra.FontSize = Math.Max(8, _cfg.FontSize - 2);

            bool showTime = r.PitTime >= 0 &&
                            (r.PitTimeRunning || r.TyreAge < 0 || r.TyreAge <= PitTimeVisibleLaps);

            if (showTime)
            {
                rv.Extra.Text = LapFormat.PitTime(r);
                if (r.PitTimeRunning)
                {
                    // Still in the box: live and urgent.
                    rv.Extra.Foreground = RowPalette.Amber;
                    rv.Extra.FontWeight = FontWeights.Bold;
                }
                else if (r.Pit == PitState.OutLap)
                {
                    // Out lap: the stop is done and the time is final.
                    rv.Extra.Foreground = RowPalette.Green;
                    rv.Extra.FontWeight = FontWeights.Bold;
                }
                else
                {
                    rv.Extra.Foreground = RowPalette.Stale;
                    rv.Extra.FontWeight = FontWeights.Normal;
                }
            }
            else
            {
                rv.Extra.Text = "";
            }

            // PIT column
            switch (r.Pit)
            {
                case PitState.InPits:
                    rv.Pit.Text = "PIT";
                    rv.Pit.Foreground = RowPalette.Amber;
                    rv.Pit.FontWeight = FontWeights.Bold;
                    break;
                case PitState.OutLap:
                    rv.Pit.Text = "OUT";
                    rv.Pit.Foreground = RowPalette.Green;
                    rv.Pit.FontWeight = FontWeights.Bold;
                    break;
                case PitState.Pitted:
                    // Laps since the stop, counting up until they pit again. The lap they
                    // stopped on says the same thing, so only one earns the space.
                    rv.Pit.Text = LapFormat.Tyres(r);
                    rv.Pit.Foreground = r.TyreAge >= 0 && r.TyreAge <= 2
                        ? RowPalette.Green            // fresh rubber
                        : RowPalette.Worn;
                    rv.Pit.FontWeight = FontWeights.Normal;
                    break;
                default:
                    rv.Pit.Text = "";
                    break;
            }

            // LAST column: sub-minute only, red faster than us (a threat), green slower.
            if (r.LastLap > 0f)
            {
                if (_cfg.ShowMinutes)
                {
                    // A full time is unambiguous, so no delta fallback.
                    rv.Last.Text = LapFormat.Full(r.LastLap);
                    rv.Last.FontStyle = FontStyles.Normal;
                }
                else
                {
                    bool isDelta;
                    rv.Last.Text = LapFormat.Compare(r.LastLap, r.ReferenceLap, out isDelta);
                    // Italic, so a delta is not mistaken for a laptime.
                    rv.Last.FontStyle = isDelta ? FontStyles.Italic : FontStyles.Normal;
                }
                if (r.IsSelf) rv.Last.Foreground = RowPalette.Amber;
                else if (r.HasLapCompare)
                    rv.Last.Foreground = r.LastLapVsSelf < 0 ? RowPalette.Red : RowPalette.FastGreen;
                else rv.Last.Foreground = RowPalette.Plain;
            }
            else
            {
                rv.Last.Text = "";
            }

            if (r.OnPitRoad && !r.IsSelf)
            {
                rv.Pit.Opacity = 0.75;
                rv.Last.Opacity = 0.75;
            }
            else
            {
                rv.Pit.Opacity = 1.0;
                rv.Last.Opacity = 1.0;
            }

            // Race story and the predicted iRating change share this column
            if (_cfg.ShowRaceStory && r.HasPositionsGained)
            {
                SetDelta(rv.Shared, r.PositionsGained, 1.0);
                rv.Shared.Background = StoryFlashBrush(r);
            }
            else if (!_cfg.ShowRaceStory && _cfg.ShowIRating && r.HasIRatingChange)
            {
                // Outside a race the order is best-lap rather than a running order, so
                // this is a much softer estimate. Dimmed rather than dropped: still
                // useful, visibly not a race prediction.
                SetDelta(rv.Shared, (int)Math.Round(r.IRatingChange),
                         r.IRatingFromRace ? 1.0 : 0.55);
            }
            else
            {
                rv.Shared.Visibility = Visibility.Collapsed;
            }
            if (!(_cfg.ShowRaceStory && r.HasPositionsGained)) rv.Shared.Background = null;
        }

        /// <summary>
        /// Green or red behind the race story for a moment after it changes. The first
        /// reading for a car never flashes, so joining a session mid-race stays quiet.
        /// </summary>
        private Brush StoryFlashBrush(RelativeRow r)
        {
            if (r.CarIdx < 0) return null;   // sample rows
            long now = Environment.TickCount64;
            StoryFlash f;
            if (!_story.TryGetValue(r.CarIdx, out f))
            {
                _story[r.CarIdx] = new StoryFlash { Value = r.PositionsGained };
                return null;
            }
            if (f.Value != r.PositionsGained)
            {
                f.Gain = r.PositionsGained > f.Value;
                f.Value = r.PositionsGained;
                f.Until = now + FlashMs;
            }
            if (now >= f.Until) return null;
            return f.Gain ? RowPalette.FlashGain : RowPalette.FlashLoss;
        }

        /// <summary>
        /// Draws a signed figure as an arrow plus its magnitude, the form both the race
        /// story and the iRating prediction use. Zero gets a dash in its own colour,
        /// since neither green nor red would be honest. The iRating figure arrives
        /// rounded, so a change under half a point reads as level too - far below what
        /// an estimate of a hidden formula can resolve anyway.
        /// </summary>
        private void SetDelta(TextBlock tb, int value, double opacity)
        {
            tb.Visibility = Visibility.Visible;
            tb.FontSize = Math.Max(8, _cfg.FontSize - 2);
            tb.Opacity = opacity;

            if (value == 0)
            {
                tb.Text = "\u2013";
                tb.Foreground = RowPalette.Level;
                return;
            }

            bool up = value > 0;
            tb.Text = (up ? UpArrow : DownArrow) + " " +
                      Math.Abs(value).ToString(CultureInfo.InvariantCulture);
            tb.Foreground = up ? RowPalette.FastGreen : RowPalette.Red;
        }
    }
}
