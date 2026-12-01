using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using RelativePlus.Configuration;
using RelativePlus.Screen;
using RelativePlus.Telemetry;
using RelativePlus.Ui;
using RelativePlus.Ui.Events;
using RelativePlus.Ui.Layout;
using RelativePlus.Ui.Rendering;
using Frame = RelativePlus.Screen.Frame;
using Path = System.Windows.Shapes.Path;

namespace RelativePlus.Preview
{
    /// <summary>
    /// Finds the Relative box in each reference screenshot with the real aligner, then draws
    /// RelativePlus's layer over it with the real RowPainter, LayoutCalculator, TitleBar and EventStrip.
    /// Usage: Preview.exe [repoRoot]; writes into notes\preview.
    /// </summary>
    internal static class PreviewMain
    {
        // A click inside the rows of each screenshot, read off the image by eye.
        private static readonly Dictionary<string, System.Drawing.Point> Seeds = new Dictionary<string, System.Drawing.Point>
        {
            { "cockpit_ontrack_relative", new System.Drawing.Point(645, 975) },
            { "cockpit_pitlane_relative", new System.Drawing.Point(645, 990) },
            { "replay_relative", new System.Drawing.Point(450, 960) },
            { "cockpit_pitlane_laptime_overlap", new System.Drawing.Point(529, 958) },
            // Tight crop of a clean box (no overlay), for passes without the game running.
            { "relative_clean_cockpit", new System.Drawing.Point(300, 160) },
        };

        [STAThread]
        private static int Main(string[] args)
        {
            new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            string root = args.Length > 0 ? args[0] : FindRoot();
            string outDir = System.IO.Path.Combine(root, "notes", "preview");
            Directory.CreateDirectory(outDir);

            var cfg = new OverlayConfig(System.IO.Path.Combine(root, "bin", "RelativePlus.cfg"));
            cfg.Load();
            ReportFont();

            foreach (var kv in Seeds)
            {
                string png = System.IO.Path.Combine(root, "reference_screenshots", kv.Key + ".png");
                if (!File.Exists(png)) { Console.WriteLine(kv.Key + ": missing, skipped"); continue; }
                try { RenderShot(cfg, png, kv.Key, kv.Value, outDir); }
                catch (Exception e) { Console.WriteLine(kv.Key + ": FAILED " + e); }
            }

            RenderWindStrip(cfg, System.IO.Path.Combine(outDir, "wind_headings.png"));
            return 0;
        }

        private static string FindRoot()
        {
            var d = new DirectoryInfo(Environment.CurrentDirectory);
            while (d != null && !File.Exists(System.IO.Path.Combine(d.FullName, "RelativePlus.csproj"))) d = d.Parent;
            return d != null ? d.FullName : Environment.CurrentDirectory;
        }

        /// <summary>Prints which face UiFont actually resolves to, so a silent Segoe fallback shows up.</summary>
        private static void ReportFont()
        {
            foreach (var w in new[] { FontWeights.Normal, FontWeights.SemiBold, FontWeights.Bold })
            {
                GlyphTypeface g;
                var tf = new Typeface(UiFont.Family, FontStyles.Normal, w, FontStretches.Normal);
                string name = tf.TryGetGlyphTypeface(out g) ? string.Join("/", g.FamilyNames.Values) + " (" + g.FontUri + ")" : "NOT RESOLVED";
                Console.WriteLine("font " + w + ": " + name);
            }
        }

        private static Conditions SampleConditions(double windRelDeg)
        {
            return new Conditions
            {
                Valid = true, TrackTemp = 34.5f, AirTemp = 22.1f, Humidity = 0.55f,
                WindSpeedMs = 12f / 3.6f, CarYawNorth = 0f, WindDir = (float)(windRelDeg * Math.PI / 180.0),
                TrackWetness = 3, Skies = 2, Precipitation = 0f,
                IsRace = true, LapsRemaining = 12, LapsAreEstimated = false,
                GripPercent = 78, HasGrip = true, TyreLifePercent = 64, HasTyreLife = true,
            };
        }

        /// <summary>A strip frame with one card of each tier and a tray, for the preview.</summary>
        private static StripFrame SampleStrip()
        {
            var f = new StripFrame { Visible = true };
            f.Cards.Add(new EventCard { Tier = Tier.Critical, Glyph = Glyph.Fuel, Label = "SAVE", Value = "0.25", Unit = "L/lap", Instance = 1 });
            f.Cards.Add(new EventCard { Tier = Tier.Warning, Glyph = Glyph.Incident, Tone = Tone.Warn, Label = "INC", Value = "+1", Unit = "4x", Instance = 2 });
            f.Cards.Add(new EventCard { Tier = Tier.Info, Glyph = Glyph.Drop, Tone = Tone.Wet, Label = "RAIN", Value = "starting", Instance = 3 });
            f.Tray.Add(new TrayItem { Glyph = Glyph.Drop, Tone = Tone.Wet, Text = "Damp" });
            f.Tray.Add(new TrayItem { Glyph = Glyph.Thermo, Tone = Tone.Hot, Text = "Hot" });
            return f;
        }

        private static TextBlock MakeText(double size, FontWeight weight)
        {
            return new TextBlock { FontFamily = UiFont.Family, FontSize = size, FontWeight = weight, TextAlignment = TextAlignment.Center };
        }

        // Mirrors OverlayWindow.PlaceText / PlaceIcon.
        private static void PlaceText(TextBlock tb, double x, double centreY, double width)
        {
            tb.Width = width;
            Canvas.SetLeft(tb, x);
            Canvas.SetTop(tb, centreY - tb.FontSize * 0.72);
        }

        private static void PlaceIcon(Image img, double x, double centreY, double width, double rowPitch)
        {
            double size = Math.Max(1, Math.Min(width, rowPitch * 0.80));
            img.Width = size; img.Height = size;
            Canvas.SetLeft(img, x + (width - size) / 2.0);
            Canvas.SetTop(img, centreY - size / 2.0);
        }

        // Mirrors OverlayWindow.PlaceBar.
        private static void PlaceBar(Rectangle bar, double centreY, double rowPitch)
        {
            double h = Math.Max(4, rowPitch * 0.70);
            bar.Width = 3;
            bar.Height = h;
            Canvas.SetLeft(bar, 2);
            Canvas.SetTop(bar, centreY - h / 2.0);
        }

        /// <summary>Flags a faster-class bar that leaves the box or overlaps the row's drawn text or icon.</summary>
        private static void CheckFaster(RowVisual rv, string who, double w, List<string> clipped)
        {
            if (rv.Faster.Visibility != Visibility.Visible) return;
            double l = Canvas.GetLeft(rv.Faster), r = l + rv.Faster.Width;
            Console.WriteLine("  faster bar row '{0}': x {1:0.0}-{2:0.0}", who, l, r);
            if (l < 0 || r > w) clipped.Add(string.Format("row '{0}' faster bar {1:0.0}-{2:0.0} outside box 0-{3:0}", who, l, r, w));
            if (rv.CarIcon.Visibility == Visibility.Visible)
            {
                double il = Canvas.GetLeft(rv.CarIcon);
                if (r > il) clipped.Add(string.Format("row '{0}' faster bar ends {1:0.0} past icon left {2:0.0}", who, r, il));
            }
            foreach (var tb in new[] { rv.Pit, rv.Last, rv.Extra, rv.Shared })
            {
                if (tb.Visibility != Visibility.Visible || string.IsNullOrEmpty(tb.Text)) continue;
                tb.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                double tw = Math.Min(tb.DesiredSize.Width, tb.Width);
                double tl = Canvas.GetLeft(tb) + (tb.Width - tw) / 2.0, tr = tl + tw;
                if (r > tl && l < tr)
                    clipped.Add(string.Format("row '{0}' faster bar {1:0.0}-{2:0.0} overlaps text '{3}' {4:0.0}-{5:0.0}", who, l, r, tb.Text, tl, tr));
            }
        }

        /// <summary>The overlay as OverlayWindow lays it out in edit/sample-rows mode, sized to the found box.</summary>
        private static Canvas BuildLayer(OverlayConfig cfg, double w, double boxH, double selfRowY, List<string> clipped, Frame nameStrip, RowGridResult grid)
        {
            var canvas = new Canvas { Width = w, Height = boxH + (cfg.ShowInfoBar ? cfg.InfoBarHeight : 0) };
            UiFont.UseTabularFigures(canvas);
            OverlayMetrics m = LayoutCalculator.Compute(cfg, w, boxH);
            double bandTop = Math.Max(m.BandTop, boxH * 0.10);
            double bandBottom = Math.Min(m.BandBottom > m.BandTop ? m.BandBottom : boxH, boxH * 0.93);

            var painter = new RowPainter(cfg);
            var rows = SampleRows.Build();
            int selfIndex = rows.FindIndex(r => r.IsSelf);
            double anchor = double.IsNaN(selfRowY) ? m.SelfRowY : selfRowY;

            for (int i = 0; i < rows.Count; i++)
            {
                double y = anchor + (i - selfIndex) * m.RowPitch;
                double half = m.RowPitch / 2.0;
                if (y - half < bandTop - 1.5 || y + half > bandBottom + 1.5) continue;

                var rv = new RowVisual
                {
                    Pit = MakeText(cfg.FontSize - 2, FontWeights.Bold),
                    Last = MakeText(cfg.FontSize, FontWeights.SemiBold),
                    Extra = MakeText(cfg.FontSize - 2, FontWeights.Normal),
                    Shared = MakeText(cfg.FontSize - 2, FontWeights.SemiBold),
                    CarIcon = new Image { Stretch = Stretch.Uniform, IsHitTestVisible = false },
                    Faster = new Rectangle
                    {
                        Fill = RowPalette.FasterClass, RadiusX = 1, RadiusY = 1,
                        IsHitTestVisible = false, Visibility = Visibility.Collapsed
                    }
                };
                RenderOptions.SetBitmapScalingMode(rv.CarIcon, BitmapScalingMode.HighQuality);
                painter.Paint(rv, rows[i]);
                // Mirrors OverlayWindow.PlaceLastBacking, reading the real names in the screenshot.
                int bg = 0;
                if (!string.IsNullOrEmpty(rv.Last.Text) && NameCollision.Check(nameStrip, y, m.RowPitch, out bg))
                {
                    double bh = Math.Max(4, m.RowPitch * 0.84);
                    var backing = new Rectangle
                    {
                        Width = m.LastW, Height = bh,
                        Fill = new SolidColorBrush(Color.FromRgb((byte)(bg >> 16), (byte)(bg >> 8), (byte)bg))
                    };
                    Canvas.SetLeft(backing, m.LastX);
                    Canvas.SetTop(backing, y - bh / 2.0);
                    canvas.Children.Add(backing);
                    Console.WriteLine(string.Format("  LAST backing on screen row {0} (y {1:0.0}), bg #{2:X6}", i - selfIndex, y, bg));
                }
                PlaceText(rv.Pit, m.PitX, y, m.PitW);
                PlaceText(rv.Extra, m.ExtraX, y, m.ExtraW);
                PlaceText(rv.Last, m.LastX, y, m.LastW);
                PlaceText(rv.Shared, m.IrX, y, m.IrW);
                if (rv.CarIcon.Visibility == Visibility.Visible) PlaceIcon(rv.CarIcon, m.CarIconX, y, m.CarIconW, m.RowPitch);
                if (rv.Faster.Visibility == Visibility.Visible) PlaceBar(rv.Faster, y, m.RowPitch);
                foreach (var tb in new[] { rv.Pit, rv.Last, rv.Extra, rv.Shared })
                {
                    canvas.Children.Add(tb);
                    CheckFit(tb, rows[i].UserName, clipped);
                }
                canvas.Children.Add(rv.CarIcon);
                canvas.Children.Add(rv.Faster);
                CheckFaster(rv, rows[i].UserName, w, clipped);
            }

            // Screen rows the sample list does not reach still have real names, so a stand-in
            // lap time shows the backing against them too.
            for (int k = -m.RowsEachSide - 4; k <= m.RowsEachSide + 4; k++)
            {
                int i = selfIndex + k;
                if (i >= 0 && i < rows.Count) continue;
                double y = anchor + k * m.RowPitch;
                if (y - m.RowPitch / 2.0 < bandTop - 1.5 || y + m.RowPitch / 2.0 > bandBottom + 1.5) continue;
                int bg = 0;
                if (!NameCollision.Check(nameStrip, y, m.RowPitch, out bg)) continue;
                double bh = Math.Max(4, m.RowPitch * 0.84);
                var backing = new Rectangle
                {
                    Width = m.LastW, Height = bh,
                    Fill = new SolidColorBrush(Color.FromRgb((byte)(bg >> 16), (byte)(bg >> 8), (byte)bg))
                };
                Canvas.SetLeft(backing, m.LastX);
                Canvas.SetTop(backing, y - bh / 2.0);
                canvas.Children.Add(backing);
                var stand = MakeText(cfg.FontSize, FontWeights.SemiBold);
                stand.Text = "2:27.71";
                stand.Foreground = RowPalette.FastGreen;
                PlaceText(stand, m.LastX, y, m.LastW);
                canvas.Children.Add(stand);
                Console.WriteLine(string.Format("  LAST backing on screen row {0} (y {1:0.0}, stand-in time), bg #{2:X6}", k, y, bg));
            }

            Conditions sample = SampleConditions(45);
            sample.FuelShort = true; sample.FuelLaps = 10.6; sample.FuelMarginLaps = -1.4; sample.BurnPerLap = 2.4f; sample.TrackTemp = 35;
            TitleBar title = null;
            if (cfg.ShowInfoBar)
            {
                // Same geometry as OverlayWindow.Relayout, from the detected title text.
                double cy = grid.HaveTitle ? grid.TitleY + grid.TitleH / 2.0 : boxH * 0.055;
                double tr = grid.HaveTitle ? grid.TitleX + grid.TitleW : w * 0.17;
                title = new TitleBar();
                title.Layout(tr + 14, w - (w * 0.065 + 8), cy, cfg.FontSize);
                title.SetVisible(cfg.ShowFuel, cfg.ShowGrip, cfg.ShowTyreLife);
                title.Update(sample);
                canvas.Children.Add(title.Root);

                var strip = new EventStrip();
                double sf = Math.Max(9, cfg.FontSize - 1);
                strip.Layout(w, boxH, cfg.InfoBarHeight, boxH, EventStrip.PitHeightFor(cfg.InfoBarHeight, sf), sf);
                strip.Update(SampleStrip());
                canvas.Children.Add(strip.Root);
            }

            canvas.Opacity = cfg.Opacity;
            canvas.Measure(new Size(canvas.Width, canvas.Height));
            canvas.Arrange(new Rect(0, 0, canvas.Width, canvas.Height));
            canvas.UpdateLayout();
            if (title != null) { title.Update(sample); canvas.UpdateLayout(); }
            return canvas;
        }

        private static void CheckFit(TextBlock tb, string who, List<string> clipped)
        {
            if (tb.Visibility != Visibility.Visible || string.IsNullOrEmpty(tb.Text)) return;
            tb.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            if (tb.DesiredSize.Width > tb.Width + 0.5)
                clipped.Add(string.Format("row '{0}' text '{1}' {2:0.0}px in {3:0.0}px", who, tb.Text, tb.DesiredSize.Width, tb.Width));
        }

        /// <summary>Flags bar cells that run past the bar or overlap the right-docked cells.</summary>
        private static BitmapSource Snapshot(Visual v, double w, double h, double scale)
        {
            var rtb = new RenderTargetBitmap((int)Math.Ceiling(w * scale), (int)Math.Ceiling(h * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            rtb.Render(v);
            rtb.Freeze();
            return rtb;
        }

        private static void Save(BitmapSource bmp, string path)
        {
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using (var fs = File.Create(path)) enc.Save(fs);
            Console.WriteLine("wrote " + path);
        }

        private static void RenderShot(OverlayConfig cfg, string png, string name, System.Drawing.Point seed, string outDir)
        {
            Frame f;
            using (var bmp = new System.Drawing.Bitmap(png)) f = Frame.FromBitmap(bmp, 0, 0);
            var res = BoxAligner.Align(new List<Frame> { f }, seed.X, seed.Y);
            if (!res.Ok) { Console.WriteLine(name + ": alignment failed - " + res.Message + ", skipped"); return; }
            Console.WriteLine(string.Format("{0}: box {1},{2} {3}x{4} rows {5} pitch {6:0.00} self {7:0.0} conf {8:0.00}",
                name, res.Left, res.Top, res.Width, res.Height, res.Grid.Rows, res.Grid.Pitch, res.Grid.SelfRowY, res.Confidence));

            var clipped = new List<string>();
            OverlayMetrics lm = LayoutCalculator.Compute(cfg, res.Width, res.Height);
            int sx = res.Left + (int)Math.Round(lm.LastX) - NameCollision.StripGap - NameCollision.StripWidth;
            Frame strip = f.Sub(sx, res.Top, NameCollision.StripWidth, res.Height);
            var layer = BuildLayer(cfg, res.Width, res.Height, res.Grid.SelfRowY, clipped, strip, res.Grid);
            foreach (var c in clipped) Console.WriteLine("  clipped: " + c);

            var shot = new BitmapImage();
            shot.BeginInit(); shot.CacheOption = BitmapCacheOption.OnLoad; shot.UriSource = new Uri(png); shot.EndInit();
            int sw = shot.PixelWidth, sh = shot.PixelHeight;
            var layerBmp = Snapshot(layer, layer.Width, layer.Height, 1);

            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                dc.DrawImage(shot, new Rect(0, 0, sw, sh));
                dc.DrawImage(layerBmp, new Rect(res.Left, res.Top, layerBmp.PixelWidth, layerBmp.PixelHeight));
            }
            Save(Snapshot(dv, sw, sh, 1), System.IO.Path.Combine(outDir, name + "_overlay.png"));

            // 2x crop: screenshot pixels upscaled, overlay re-rendered at 2x so text stays vector-sharp.
            const int pad = 8;
            double cw = layer.Width + pad * 2, ch = layer.Height + pad * 2;
            var layer2x = Snapshot(layer, layer.Width, layer.Height, 2);
            var crop = new DrawingVisual();
            using (var dc = crop.RenderOpen())
            {
                dc.PushTransform(new ScaleTransform(2, 2));
                dc.PushTransform(new TranslateTransform(-(res.Left - pad), -(res.Top - pad)));
                dc.DrawImage(shot, new Rect(0, 0, sw, sh));
                dc.DrawImage(layer2x, new Rect(res.Left, res.Top, layer.Width, layer.Height));
            }
            Save(Snapshot(crop, cw * 2, ch * 2, 1), System.IO.Path.Combine(outDir, name + "_crop.png"));
        }

        /// <summary>
        /// The wind cell at 0,45..315 degrees relative to the nose, 4x, with a crosshair on its
        /// 16px slot. Prints how far the rotated arrow's bounds sit from the slot centre.
        /// </summary>
        private static void RenderWindStrip(OverlayConfig cfg, string path)
        {
            const double scale = 4, cellW = 110, cellH = 34;
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(10, 10, 13)), null, new Rect(0, 0, 8 * cellW * scale, cellH * scale));
                for (int i = 0; i < 8; i++)
                {
                    int deg = i * 45;
                    var bar = new TitleBar();
                    var root = (Canvas)bar.Root;
                    root.Width = 900; root.Height = cfg.InfoBarHeight;
                    bar.Layout(8, 892, cfg.InfoBarHeight / 2.0, cfg.FontSize);
                    bar.Update(SampleConditions(deg));
                    root.Measure(new Size(900, cfg.InfoBarHeight));
                    root.Arrange(new Rect(0, 0, 900, cfg.InfoBarHeight));
                    root.UpdateLayout();

                    var arrow = (Path)typeof(TitleBar).GetField("_arrow", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(bar);
                    var host = (Grid)VisualTreeHelper.GetParent(arrow);
                    var cell = (StackPanel)VisualTreeHelper.GetParent(host);

                    double ox = i * cellW * scale;
                    var barBmp = Snapshot(root, 900, cfg.InfoBarHeight, scale);
                    Rect cr = cell.TransformToAncestor(root).TransformBounds(new Rect(cell.RenderSize));
                    Rect hr = host.TransformToAncestor(root).TransformBounds(new Rect(host.RenderSize));
                    var src = new CroppedBitmap(barBmp, new Int32Rect((int)(cr.X * scale), 0,
                        (int)Math.Min(barBmp.PixelWidth - cr.X * scale, cr.Width * scale + 8), barBmp.PixelHeight));
                    var at = new Point(ox + 8, 8);
                    dc.DrawImage(src, new Rect(at.X, at.Y, src.PixelWidth, src.PixelHeight));
                    // Crosshair on the arrow's 16px slot centre.
                    var guide = new Pen(new SolidColorBrush(Color.FromArgb(200, 90, 220, 235)), 1);
                    double cx = at.X + (hr.X - cr.X + hr.Width / 2) * scale, cy = at.Y + (hr.Y + hr.Height / 2) * scale;
                    dc.DrawRectangle(null, guide, new Rect(at.X + (hr.X - cr.X) * scale, at.Y + hr.Y * scale, hr.Width * scale, hr.Height * scale));
                    dc.DrawLine(guide, new Point(cx, cy - 10 * scale), new Point(cx, cy + 10 * scale));
                    dc.DrawLine(guide, new Point(cx - 10 * scale, cy), new Point(cx + 10 * scale, cy));

                    var label = new FormattedText(deg + "°", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                                                  new Typeface("Segoe UI"), 11 * scale / 2, Brushes.White, 1.0);
                    dc.DrawText(label, new Point(ox + 8, 8 + (cfg.InfoBarHeight + 3) * scale));

                    // Bounds of the rotated glyph within its slot, against the slot centre.
                    var g = arrow.Data.Clone();
                    var rot = (RotateTransform)arrow.RenderTransform;
                    g.Transform = new RotateTransform(rot.Angle, 8, 8);
                    var b = g.Bounds;
                    Console.WriteLine(string.Format("wind {0,3} deg: rotate {1,5:0} bounds centre ({2:0.00},{3:0.00}) vs slot (8,8); arrow offset in slot ({4:0.0},{5:0.0})",
                        deg, rot.Angle, b.X + b.Width / 2, b.Y + b.Height / 2,
                        VisualTreeHelper.GetOffset(arrow).X, VisualTreeHelper.GetOffset(arrow).Y));
                }
            }
            Save(Snapshot(dv, 8 * cellW * scale, cellH * scale, 1), path);
        }
    }
}
