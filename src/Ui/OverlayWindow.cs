using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using RelativePlus.Configuration;
using RelativePlus.Screen;
using RelativePlus.Telemetry;
using RelativePlus.Ui.Layout;
using RelativePlus.Ui.Rendering;

namespace RelativePlus.Ui
{
    internal sealed class OverlayWindow : Window
    {
        private readonly OverlayConfig _cfg;
        private readonly TelemetryService _telemetry;

        /// <summary>Decides the text and colour of each column in a driver row.</summary>
        private readonly RowPainter _rowPainter;

        private readonly Canvas _canvas = new Canvas();
        private readonly Border _editFrame = new Border();

        /// <summary>
        /// Marks a debug draw. Deliberately not the edit frame's amber: debug mode shows
        /// sample rows when there is no live data, and an unmarked overlay of invented
        /// names over the track would be taken for real telemetry.
        /// </summary>
        private readonly Border _debugFrame = new Border();
        private readonly Border _stripFrame = new Border();
        private readonly Border _backing = new Border();
        private readonly HintWindow _hint = new HintWindow();
        private readonly List<RowVisual> _rowVisuals = new List<RowVisual>();
        private readonly List<Line> _guides = new List<Line>();
        private readonly List<Thumb> _grips = new List<Thumb>();
        private readonly List<ColumnHandle> _columnHandles = new List<ColumnHandle>();

        private TextBlock _pitHeader;
        private TextBlock _clockHeader;
        private TextBlock _lastHeader;
        private readonly TitleBar _titleBar = new TitleBar();
        private readonly EventStrip _strip = new EventStrip();
        private readonly Events.StripEvents _events = new Events.StripEvents();

        /// <summary>
        /// Extra window height while the pit rejoin panel shows. The window grows down by one
        /// strip height for it, so it never covers the box footer, and shrinks back after.
        /// </summary>
        private double _pitExtra;

        /// <summary>
        /// Where every element sits, from the config and the current box size.
        /// RowPitch is re-measured off the screen while running, so this is held
        /// and updated rather than recalculated on every use.
        /// </summary>
        private OverlayMetrics _metrics;

        /// <summary>
        /// Bounds the row clip uses, fixed in window space and never derived from the
        /// anchor. This is the only thing stopping a scrolled row from printing a lap
        /// time up in the title bar or down in the footer. Each edge falls back to a
        /// minimum inset when its configured fraction is too small to be a real bar;
        /// at 0 the band would span the window and reject nothing.
        /// </summary>
        private double RowBandTop
        {
            get { return Math.Max(_metrics.BandTop, BoxHeight * MinTitleFrac); }
        }

        private double RowBandBottom
        {
            get
            {
                double bottom = _metrics.BandBottom > _metrics.BandTop ? _metrics.BandBottom : BoxHeight;
                return Math.Min(bottom, BoxHeight * (1.0 - MinFooterFrac));
            }
        }

        /// <summary>
        /// Smallest share of the box the title and footer bars are assumed to take.
        /// Every black box has both, so a configured 0 means unset, not absent.
        /// </summary>
        private const double MinTitleFrac = 0.10;
        private const double MinFooterFrac = 0.07;


        /// <summary>
        /// Starts locked once the overlay has been placed, and in edit mode before that.
        /// A yellow frame over an already-aligned box is a step to dismiss every launch;
        /// coming up invisible with nothing aligned looks like a failed start.
        /// </summary>
        private bool _editMode;

        /// <summary>Raised with the new state whenever edit mode is applied, so other windows can follow it.</summary>
        public static event Action<bool> EditModeChanged;
        public static bool EditModeActive { get; private set; }

        /// <summary>
        /// Draw regardless of what detection can see. A diagnostic: when the columns are
        /// not appearing, this separates "the overlay is broken" from "the box was not
        /// recognised", which otherwise look identical because both draw nothing.
        /// Deliberately not persisted - it is for answering a question, not a way to run.
        /// </summary>
        private bool _debugMode;
        private TelemetrySnapshot _latest;

        // Edit-mode parameter selection, rebuilt whenever the layout mode changes.
        private List<EditParameter> _params;
        private bool _paramsDerived;
        private int _paramIndex;

        // Last alignment, kept so its measured channels can guide the columns being
        // placed by hand.
        private AlignmentResult _lastAlign;
        private bool _aligning;
        private string _snapMessage = "";
        private DateTime _snapMessageUntil;

        private TrayIcon _tray;

        /// <summary>Last status pushed to the tray, so it is only touched on change.</summary>
        private string _trayState = "";

        private BoxWatcher _watcher;
        private volatile bool _readingQueued;
        private volatile bool _snapQueued;

        /// <summary>When a title check last landed; a stale one hides the overlay rather than leaving it up.</summary>
        private DateTime _lastTitleCheck = DateTime.MinValue;

        /// <summary>True while the overlay is drawing over the box (or editing/debugging), for the pit map to follow.</summary>
        public static volatile bool RelativeDrawn;

        /// <summary>Where the highlight actually is, or null when it is off screen.</summary>
        private double? _selfRowScreenY;

        /// <summary>Latest grab of the sim's name column just left of LAST; null until the first.</summary>
        private RelativePlus.Screen.Frame _nameStrip;
        private readonly Dictionary<int, SolidColorBrush> _backingBrushes = new Dictionary<int, SolidColorBrush>();

        /// <summary>Name-strip answers per row position, kept until the next strip (2 Hz) instead of re-sorting pixels every frame.</summary>
        private readonly Dictionary<(double, double), int> _collisions = new Dictionary<(double, double), int>();
        private RelativePlus.Screen.Frame _collisionStrip;

        /// <summary>The Relative title captured at alignment; null draws regardless.</summary>
        private TitleTemplate _title;

        // Not shown until the first title check lands, so Relative content never draws
        // over whichever box happens to be open at startup.
        private bool _relativeOpen;
        private int _titleMisses;

        // Searching the desktop for a box that moved. Retries back off while it stays
        // lost, e.g. with another black box open, so the search stays rare.
        private bool _relocating;
        private DateTime _nextRelocate;
        private double _relocateDelay = RelocateMinDelay;
        private const double RelocateMinDelay = 1.0, RelocateMaxDelay = 4.0;

        // Searches left before giving up until the next trigger (box lost, view or display
        // change), so a closed box never costs a desktop grab every few seconds.
        private int _relocateBudget;
        private bool _relocateNow;
        private const int RelocateTries = 3;

        // Once those tries run out, a slow background look continues, so a Relative box
        // opened later (after a view change while another box was up) is still found.
        private DateTime _nextLostScan;
        private int _lostScans;

        // Alignment per HUD layout (driving, garage, replay), so switching view snaps
        // straight to where the box was last seen there.
        private readonly Dictionary<int, AlignmentResult> _byContext = new Dictionary<int, AlignmentResult>();
        private int _hudContext = -1;

        /// <summary>
        /// Loads the manufacturer sprite sheet from beside the exe, same as the tray
        /// icon: swappable without a rebuild, and optional.
        /// </summary>
        public OverlayWindow(OverlayConfig cfg, TelemetryService telemetry)
        {
            _cfg = cfg;
            _telemetry = telemetry;
            _rowPainter = new RowPainter(cfg);

            _editMode = !_cfg.HasGeometry;

            Title = "RelativePlus";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;
            SnapsToDevicePixels = true;
            UseLayoutRounding = true;

            Left = _cfg.Left; Top = _cfg.Top;
            Width = _cfg.Width; Height = _cfg.Height;

            BuildVisualTree();
            Content = _canvas;
            UiFont.UseTabularFigures(this);

            _telemetry.SnapshotReady += OnSnapshot;
            Loaded += OnLoaded;
            Closed += OnClosed;
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
            SizeChanged += (s, e) => { Relayout(); Render(); UpdateHint(); UpdateWatcher(); };

            // DragMove() changes Left/Top without raising SizeChanged, so the hint
            // window needs this to follow a plain move, not just a resize.
            LocationChanged += (s, e) => { UpdateHint(); UpdateWatcher(); };

            // PreviewKeyDown, not KeyDown: WPF consumes Tab for focus navigation before
            // a normal handler sees it.
            PreviewKeyDown += OnEditKeyDown;

            // Which box is open, and where the player's row is, are only readable off the
            // screen. A background watcher grabs the title and badge strip together.
            _title = TitleTemplate.Load(TitleTemplate.DefaultPath());
            if (ScreenCapture.Fast == null) ScreenCapture.Fast = DxgiCapture.Create();
            _watcher = new BoxWatcher();
            _watcher.Reading += OnBoxReading;
            UpdateWatcher();
        }

        /// <summary>Tells the watcher where the box is now; called whenever that may change.</summary>
        private void UpdateWatcher()
        {
            if (_watcher == null) return;
            _watcher.Set(new System.Drawing.Rectangle((int)Left, (int)Top, (int)ActualWidth, (int)BoxHeight),
                         _title, _aligning);
            int probeX = (int)Math.Round(_metrics.LastX) - NameCollision.StripGap - NameCollision.StripWidth;
            _watcher.SetNameProbe(probeX, probeX >= 0 && _metrics.LastW > 0 ? NameCollision.StripWidth : 0);
        }

        /// <summary>Watcher thread: hands each reading to the UI, dropping it if the last is still queued.</summary>
        private void OnBoxReading(BoxReading r)
        {
            if (_readingQueued) return;
            _readingQueued = true;
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate
            {
                _readingQueued = false;
                if (_aligning) return;
                if (r.TitleChecked) { _lastTitleCheck = DateTime.UtcNow; PollActiveBox(r.TitleScore >= TitleTemplate.MatchThreshold); }
                PollSelfRow(r);
                if (r.NameStrip != null) { _nameStrip = r.NameStrip; Render(); }
                UpdateWatcher();
            }));
        }

        private void BuildVisualTree()
        {
            // Optional translucent backing, matching the black box body.
            _backing.Background = new SolidColorBrush(Color.FromArgb(190, 6, 6, 8));
            _backing.Visibility = Visibility.Collapsed;
            _canvas.Children.Add(_backing);

            // Column headers, styled like the stock box header text.
            _pitHeader = MakeText(10, FontWeights.SemiBold, TextAlignment.Center);
            _pitHeader.Text = "PIT";
            _pitHeader.Foreground = RowPalette.HeaderGrey;
            _canvas.Children.Add(_pitHeader);

            // The stop clock sits the far side of the badges, so it carries its own header
            // rather than sharing PIT's.
            _clockHeader = MakeText(10, FontWeights.SemiBold, TextAlignment.Center);
            _clockHeader.Text = "STOP";
            _clockHeader.Foreground = RowPalette.HeaderGrey;
            _canvas.Children.Add(_clockHeader);

            _lastHeader = MakeText(10, FontWeights.SemiBold, TextAlignment.Center);
            _lastHeader.Text = "LAST";
            _lastHeader.Foreground = RowPalette.HeaderGrey;
            _canvas.Children.Add(_lastHeader);

            _canvas.Children.Add(_titleBar.Root);
            _canvas.Children.Add(_strip.Root);

            // Outlines the title captured for recognising the box.
            _stripFrame.BorderThickness = new Thickness(1);
            _stripFrame.BorderBrush = new SolidColorBrush(Color.FromArgb(200, 90, 220, 235));
            _stripFrame.Background = new SolidColorBrush(Color.FromArgb(30, 90, 220, 235));
            _stripFrame.IsHitTestVisible = false;
            _canvas.Children.Add(_stripFrame);

            // Edit-mode frame sits above the content but never intercepts input.
            _editFrame.BorderThickness = new Thickness(2);
            _editFrame.BorderBrush = new SolidColorBrush(Color.FromRgb(250, 200, 60));
            _editFrame.IsHitTestVisible = false;
            _canvas.Children.Add(_editFrame);

            // Same rectangle as the edit frame, in a colour used nowhere else.
            _debugFrame.BorderThickness = new Thickness(2);
            _debugFrame.BorderBrush = new SolidColorBrush(Color.FromRgb(235, 80, 220));
            _debugFrame.IsHitTestVisible = false;
            _debugFrame.Visibility = Visibility.Collapsed;
            _canvas.Children.Add(_debugFrame);

            AddGrip(Cursors.SizeNWSE, -1, -1);
            AddGrip(Cursors.SizeNESW, 1, -1);
            AddGrip(Cursors.SizeNESW, -1, 1);
            AddGrip(Cursors.SizeNWSE, 1, 1);

            // Draggable bands over each column, an alternative to Tab-selecting one and
            // stepping with , / . - they only mean anything when the layout is in
            // fractions of the box, so they hide themselves in the absolute one.
            AddColumnHandle("ICON", Color.FromRgb(240, 150, 60),
                c => c.CarIconLeftFrac, (c, v) => c.CarIconLeftFrac = v,
                c => c.CarIconRightFrac, (c, v) => c.CarIconRightFrac = v);
            AddColumnHandle("LAST", Color.FromRgb(90, 220, 235),
                c => c.PitLeftFrac, (c, v) => c.PitLeftFrac = v,
                c => c.LastRightFrac, (c, v) => c.LastRightFrac = v);
            AddColumnHandle("PIT", Color.FromRgb(250, 200, 60),
                c => c.PitStateLeftFrac, (c, v) => c.PitStateLeftFrac = v,
                c => c.PitStateRightFrac, (c, v) => c.PitStateRightFrac = v);
            AddColumnHandle("STOP", Color.FromRgb(120, 230, 130),
                c => c.PitClockLeftFrac, (c, v) => c.PitClockLeftFrac = v,
                c => c.PitClockRightFrac, (c, v) => c.PitClockRightFrac = v);
            AddColumnHandle("STORY", Color.FromRgb(235, 130, 230),
                c => c.IRatingLeftFrac, (c, v) => c.IRatingLeftFrac = v,
                c => c.IRatingRightFrac, (c, v) => c.IRatingRightFrac = v);

            MouseLeftButtonDown += (s, e) =>
            {
                if (_editMode && e.ButtonState == MouseButtonState.Pressed)
                {
                    try { DragMove(); } catch (InvalidOperationException) { }
                }
            };
        }

        /// <summary>One draggable band over a column, plus the config accessors it drags.</summary>
        private sealed class ColumnHandle
        {
            public Thumb Thumb;
            public Func<OverlayConfig, double> GetLeft;
            public Action<OverlayConfig, double> SetLeft;
            public Func<OverlayConfig, double> GetRight;
            public Action<OverlayConfig, double> SetRight;
        }

        private void AddColumnHandle(string label, Color accent,
                                     Func<OverlayConfig, double> getLeft, Action<OverlayConfig, double> setLeft,
                                     Func<OverlayConfig, double> getRight, Action<OverlayConfig, double> setRight)
        {
            var t = new Thumb { Cursor = Cursors.SizeWE };

            var template = new ControlTemplate(typeof(Thumb));
            var border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.BackgroundProperty, new SolidColorBrush(Color.FromArgb(55, accent.R, accent.G, accent.B)));
            border.SetValue(Border.BorderBrushProperty, new SolidColorBrush(Color.FromArgb(200, accent.R, accent.G, accent.B)));
            border.SetValue(Border.BorderThicknessProperty, new Thickness(1));

            var text = new FrameworkElementFactory(typeof(TextBlock));
            text.SetValue(TextBlock.TextProperty, label);
            text.SetValue(TextBlock.ForegroundProperty, new SolidColorBrush(Color.FromRgb(240, 240, 245)));
            text.SetValue(TextBlock.FontFamilyProperty, UiFont.Family);
            text.SetValue(TextBlock.FontSizeProperty, 9.0);
            text.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
            text.SetValue(TextBlock.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            text.SetValue(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Top);
            text.SetValue(TextBlock.MarginProperty, new Thickness(0, 1, 0, 0));
            border.AppendChild(text);

            template.VisualTree = border;
            t.Template = template;

            var handle = new ColumnHandle
            {
                Thumb = t, GetLeft = getLeft, SetLeft = setLeft, GetRight = getRight, SetRight = setRight
            };

            t.DragDelta += (s, e) => DragColumn(handle, e.HorizontalChange);
            _canvas.Children.Add(t);
            _columnHandles.Add(handle);
        }

        /// <summary>
        /// Moves a column by a pixel delta, converted to a fraction of box width. Both
        /// edges move together so the width is preserved - the same two numbers the
        /// keyboard Slide parameter drives.
        /// </summary>
        private void DragColumn(ColumnHandle h, double pixelDelta)
        {
            if (ActualWidth <= 0) return;
            double delta = pixelDelta / ActualWidth;

            double left = Math.Max(0, Math.Min(1, h.GetLeft(_cfg) + delta));
            double appliedDelta = left - h.GetLeft(_cfg);
            h.SetLeft(_cfg, left);
            h.SetRight(_cfg, h.GetRight(_cfg) + appliedDelta);

            Relayout();
            Render();
            UpdateHint();
        }

        private static TextBlock MakeText(double size, FontWeight weight, TextAlignment align)
        {
            return new TextBlock
            {
                FontFamily = UiFont.Family,
                FontSize = size,
                FontWeight = weight,
                TextAlignment = align,
                IsHitTestVisible = false
            };
        }

        private void AddGrip(Cursor cursor, int dx, int dy)
        {
            const double size = 12;
            var t = new Thumb { Width = size, Height = size, Cursor = cursor };

            var template = new ControlTemplate(typeof(Thumb));
            var f = new FrameworkElementFactory(typeof(Border));
            f.SetValue(Border.BackgroundProperty, new SolidColorBrush(Color.FromRgb(250, 200, 60)));
            f.SetValue(Border.BorderBrushProperty, Brushes.Black);
            f.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            template.VisualTree = f;
            t.Template = template;

            t.DragDelta += (s, e) => ResizeBy(e.HorizontalChange, e.VerticalChange, dx, dy);
            t.Tag = new int[] { dx, dy };
            _canvas.Children.Add(t);
            _grips.Add(t);
        }

        private void ResizeBy(double hChange, double vChange, int dx, int dy)
        {
            // The frame spans the whole black box, so it needs room for one.
            double minW = 240;
            double minH = 120 + (_cfg.ShowInfoBar ? _cfg.InfoBarHeight : 0) + _pitExtra;

            if (dx < 0) { double w = Width - hChange; if (w >= minW) { Left += hChange; Width = w; } }
            else { Width = Math.Max(minW, Width + hChange); }

            if (dy < 0) { double h = Height - vChange; if (h >= minH) { Top += vChange; Height = h; } }
            else { Height = Math.Max(minH, Height + vChange); }
        }

        // ---- Layout ----

        /// <summary>
        /// Height of the black box itself. With the conditions bar shown the window is
        /// taller than the box, since WPF clips drawing to the window bounds.
        /// </summary>
        private double BoxHeight
        {
            get
            {
                double extra = (_cfg.ShowInfoBar ? _cfg.InfoBarHeight : 0) + _pitExtra;
                return Math.Max(1, ActualHeight - extra);
            }
        }

        /// <summary>
        /// Works out where every element goes. With DeriveLayout on the window rect is
        /// the whole black box: title and footer are carved off by proportion, the band
        /// between them divides into evenly pitched rows, and columns are placed by
        /// fraction of the width. Resizing the frame rescales the lot.
        /// </summary>
        /// <summary>
        /// Refreshes the metrics for the current window size, and asks telemetry for
        /// enough cars to fill the rows: scrolling moves the player off centre, so rows
        /// well above and below still need data.
        /// </summary>
        private void ComputeLayout()
        {
            _metrics = LayoutCalculator.Compute(_cfg, ActualWidth, BoxHeight);

            int wanted = _metrics.RowsEachSide * 2;
            if (_telemetry.RowsEachSide != wanted)
                _telemetry.RowsEachSide = wanted;
        }

        private void Relayout()
        {
            SyncGeometry();
            ComputeLayout();
            _backing.Width = Math.Max(0, ActualWidth);
            _backing.Height = Math.Max(0, ActualHeight);
            Canvas.SetLeft(_backing, 0);
            Canvas.SetTop(_backing, 0);

            // The frame outlines the black box only; that is the rectangle you match to
            // the game. The conditions bar hangs below it.
            _editFrame.Width = Math.Max(0, ActualWidth);
            _editFrame.Height = BoxHeight;
            Canvas.SetLeft(_editFrame, 0);
            Canvas.SetTop(_editFrame, 0);

            _debugFrame.Width = _editFrame.Width;
            _debugFrame.Height = _editFrame.Height;
            Canvas.SetLeft(_debugFrame, 0);
            Canvas.SetTop(_debugFrame, 0);

            if (_title != null)
            {
                _stripFrame.Width = _title.W;
                _stripFrame.Height = _title.H;
                Canvas.SetLeft(_stripFrame, _title.X - Left);
                Canvas.SetTop(_stripFrame, _title.Y - Top);
            }

            // Headers sit in the box title bar, above the topmost driver row.
            double headerY = _metrics.SelfRowY - (_metrics.RowsEachSide + 1) * _metrics.RowPitch;
            PlaceText(_lastHeader, _metrics.LastX, headerY, _metrics.LastW);
            PlaceText(_pitHeader, _metrics.PitX, headerY, _metrics.PitW);
            PlaceText(_clockHeader, _metrics.ExtraX, headerY, _metrics.ExtraW);

            // Headers track the row font, so a size change scales the whole panel.
            double headerSize = Math.Max(8, _cfg.FontSize - 3);
            _pitHeader.FontSize = headerSize;
            _clockHeader.FontSize = headerSize;
            _lastHeader.FontSize = headerSize;

            var headerVis = _cfg.ShowHeader ? Visibility.Visible : Visibility.Collapsed;
            _pitHeader.Visibility = headerVis;
            _clockHeader.Visibility = headerVis;
            _lastHeader.Visibility = headerVis;

            // Column drag handles, positioned to match the column each drags.
            // Added in this order in BuildVisualTree: ICON, LAST, PIT, STOP, STORY.
            bool showHandles = _editMode && _cfg.DeriveLayout;
            double[] handleX = { _metrics.CarIconX, _metrics.LastX, _metrics.PitX, _metrics.ExtraX, _metrics.IrX };
            double[] handleW = { _metrics.CarIconW, _metrics.LastW, _metrics.PitW, _metrics.ExtraW, _metrics.IrW };
            for (int i = 0; i < _columnHandles.Count; i++)
            {
                var t = _columnHandles[i].Thumb;
                t.Visibility = showHandles ? Visibility.Visible : Visibility.Collapsed;
                if (!showHandles) continue;

                t.Width = Math.Max(1, handleW[i]);
                t.Height = Math.Max(1, RowBandBottom - RowBandTop);
                Canvas.SetLeft(t, handleX[i]);
                Canvas.SetTop(t, RowBandTop);
            }

            // Title row and event strip. Size and position only: whether they draw at all
            // depends on the box being detected, which Render decides. Setting visibility
            // here too would flick them back on with every recomputed layout.
            if (_cfg.ShowInfoBar)
            {
                double titleCy, titleRight;
                // A title template that swallowed scenery (too tall or wide) would push the row out of view.
                if (_title != null && _title.H <= Math.Max(28, BoxHeight * 0.14) && _title.W <= ActualWidth * 0.5)
                {
                    titleCy = _title.Y - Top + _title.H / 2.0;
                    titleRight = _title.X - Left + _title.W;
                }
                else
                {
                    // Not aligned yet: the title sits in the top tenth, the word in the first sixth.
                    titleCy = BoxHeight * MinTitleFrac * 0.55;
                    titleRight = ActualWidth * 0.17;
                }
                // Clear of the collapse icon at the far right of the title row.
                double rightEdge = ActualWidth - (ActualWidth * 0.065 + 8);
                _titleBar.Layout(titleRight + 14, rightEdge, titleCy, _cfg.FontSize);
                _titleBar.SetVisible(_cfg.ShowFuel, _cfg.ShowGrip, _cfg.ShowTyreLife);

                // The pit panel takes the strip's slot plus the room the window grows for it.
                _strip.Layout(ActualWidth, BoxHeight, _cfg.InfoBarHeight,
                              BoxHeight, PitPanelHeight, StripFont);
            }
            else
            {
                _titleBar.Root.Visibility = Visibility.Collapsed;
                _strip.Hide();
            }

            // Corner grips
            for (int i = 0; i < _grips.Count; i++)
            {
                var t = _grips[i];
                var d = (int[])t.Tag;
                Canvas.SetLeft(t, d[0] < 0 ? 0 : ActualWidth - t.Width);
                Canvas.SetTop(t, d[1] < 0 ? 0 : ActualHeight - t.Height);
            }

            // Opacity is tunable in edit mode, but edit mode draws fully opaque so the
            // frame stays readable. It takes effect once locked.
            if (!_editMode) Opacity = _cfg.Opacity;

            RebuildGuides();
        }

        private static void PlaceText(TextBlock tb, double x, double centreY, double width)
        {
            tb.Width = width;
            Canvas.SetLeft(tb, x);
            // Approximate vertical centring on the row without a full measure pass.
            Canvas.SetTop(tb, centreY - tb.FontSize * 0.72);
        }

        /// <summary>
        /// Centres a square icon in a column, capped to the smaller of the column width
        /// and the row height so a wide column on a tight pitch never draws it taller
        /// than its row. A thin margin is left rather than filling edge to edge, so it
        /// reads as one row of icon instead of crowding the dividers.
        /// </summary>
        private static void PlaceIcon(Image img, double x, double centreY, double width, double rowPitch)
        {
            double size = Math.Max(1, Math.Min(width, rowPitch * 0.80));
            img.Width = size;
            img.Height = size;
            Canvas.SetLeft(img, x + (width - size) / 2.0);
            Canvas.SetTop(img, centreY - size / 2.0);
        }

        /// <summary>
        /// Backs the LAST cell in the row's own background colour, only where the sim's name
        /// runs on under it. The name then reads as clipped at the cell instead of tangled
        /// with the lap time, and short-name rows stay untouched.
        /// </summary>
        private void PlaceLastBacking(RowVisual rv, double y)
        {
            int bg = -1;
            if (!string.IsNullOrEmpty(rv.Last.Text))
            {
                if (_collisionStrip != _nameStrip) { _collisions.Clear(); _collisionStrip = _nameStrip; }
                var key = (Math.Round(y, 1), _metrics.RowPitch);
                if (!_collisions.TryGetValue(key, out bg))
                {
                    if (!NameCollision.Check(_nameStrip, y, _metrics.RowPitch, out bg)) bg = -1;
                    _collisions[key] = bg;
                }
            }
            if (bg < 0) { rv.LastBacking.Visibility = Visibility.Collapsed; return; }

            SolidColorBrush brush;
            if (!_backingBrushes.TryGetValue(bg, out brush))
            {
                if (_backingBrushes.Count > 256) _backingBrushes.Clear();
                brush = new SolidColorBrush(Color.FromRgb((byte)(bg >> 16), (byte)(bg >> 8), (byte)bg));
                brush.Freeze();
                _backingBrushes[bg] = brush;
            }
            double h = Math.Max(4, _metrics.RowPitch * 0.84);
            rv.LastBacking.Fill = brush;
            rv.LastBacking.Width = _metrics.LastW;
            rv.LastBacking.Height = h;
            Canvas.SetLeft(rv.LastBacking, _metrics.LastX);
            Canvas.SetTop(rv.LastBacking, y - h / 2.0);
            rv.LastBacking.Visibility = Visibility.Visible;
        }

        /// <summary>
        /// A thin bar at the box's left edge, centred on the row. That margin sits before
        /// the position badge, so it covers none of the sim's own text.
        /// </summary>
        private static void PlaceBar(System.Windows.Shapes.Rectangle bar, double centreY, double rowPitch)
        {
            double h = Math.Max(4, rowPitch * 0.70);
            bar.Width = 3;
            bar.Height = h;
            Canvas.SetLeft(bar, 1);
            Canvas.SetTop(bar, centreY - h / 2.0);
        }

        /// <summary>
        /// Horizontal guides on each row centre, for dialling the pitch in against the
        /// stock box during alignment.
        /// </summary>
        private void RebuildGuides()
        {
            foreach (var g in _guides) _canvas.Children.Remove(g);
            _guides.Clear();
            if (!_editMode) return;

            // Guides above and below the anchored self row, anchored on the measured
            // highlight when there is one so they show where rows will land rather than
            // where an assumed centre would put them.
            double pitch = Math.Max(1, _metrics.RowPitch);
            double selfY = _selfRowScreenY ?? _metrics.SelfRowY;
            for (int k = -_metrics.RowsEachSide; k <= _metrics.RowsEachSide; k++)
            {
                double y = selfY + k * pitch;
                if (y < 0 || y > BoxHeight) continue;
                var ln = new Line
                {
                    X1 = 0,
                    X2 = ActualWidth,
                    Y1 = y,
                    Y2 = y,
                    // The self row is the alignment reference, so make it stand out.
                    Stroke = new SolidColorBrush(k == 0
                        ? Color.FromArgb(220, 250, 200, 60)
                        : Color.FromArgb(70, 250, 200, 60)),
                    StrokeThickness = k == 0 ? 2 : 1,
                    IsHitTestVisible = false
                };
                _canvas.Children.Add(ln);
                _guides.Add(ln);
            }

            // Channels the snap found between the box's own content. Columns are placed
            // by hand, so show where there is room for them.
            if (_lastAlign == null || _lastAlign.Grid == null) return;
            foreach (var ch in _lastAlign.Grid.Channels)
            {
                double x0 = ch[0] * ActualWidth, x1 = ch[1] * ActualWidth;
                if (x1 - x0 < 2) continue;
                var band = new Line
                {
                    X1 = x0, X2 = x1,
                    Y1 = _metrics.BandTop + 3, Y2 = _metrics.BandTop + 3,
                    Stroke = new SolidColorBrush(Color.FromArgb(150, 90, 220, 235)),
                    StrokeThickness = 3,
                    IsHitTestVisible = false
                };
                _canvas.Children.Add(band);
                _guides.Add(band);
            }
        }

        // ---- Mode handling ----

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            _tray = new TrayIcon();
            _tray.EditRequested += delegate
            {
                // Menu clicks already arrive on the UI thread; the dispatcher hop keeps
                // this safe if that stops being true.
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    // Toggles. The tray is the only way in, so it has to be the way out
                    // for anyone who does not find Esc.
                    ToggleEditMode();
                }));
            };
            _tray.SnapRequested += delegate
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (!_editMode) ToggleEditMode();
                    RunAlign();
                }));
            };
            _tray.DebugRequested += delegate
            {
                Dispatcher.BeginInvoke(new Action(ToggleDebugMode));
            };
            _tray.ExitRequested += delegate
            {
                Dispatcher.BeginInvoke(new Action(Close));
            };

            ApplyMode();
            Relayout();
            UpdateHint();
            UpdateTray();

            // Catches a stale title check when nothing else triggers a draw, e.g. telemetry paused.
            var staleCheck = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(500) };
            staleCheck.Tick += delegate { if (RelativeDrawn && !_editMode && !_debugMode && _title != null) Render(); };
            staleCheck.Start();

            // First run: nothing is aligned yet, so go straight to the one click it needs.
            if (!_cfg.HasGeometry)
                Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(RunAlign));
        }

        /// <summary>
        /// Keeps the tray tooltip in step with what the overlay is doing - the only
        /// outward sign of it when nothing is drawn.
        /// </summary>
        private void UpdateTray()
        {
            if (_tray == null) return;

            bool connected = _latest != null && _latest.Connected;
            bool boxVisible = _selfRowScreenY.HasValue && (_title == null || _relativeOpen);

            string state = _editMode + "|" + boxVisible + "|" + connected + "|" + _debugMode;
            if (state == _trayState) return;
            _trayState = state;

            _tray.SetStatus(_editMode, boxVisible, connected, _debugMode);
        }

        /// <summary>
        /// Alignment keys, handled as ordinary key events on this window. They only
        /// reach us while the overlay holds focus, which it only does while editing,
        /// so nothing here can fire at you mid-race or in the sim chat box. WPF repeats
        /// a held key, so a nudge can be run up by holding rather than tapping.
        /// </summary>
        private void OnEditKeyDown(object sender, KeyEventArgs e)
        {
            if (!_editMode) return;

            bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
            double step = shift ? 5 : 1;
            bool changed = false;

            switch (e.Key)
            {
                case Key.Escape:
                    // The way out; F8 does not toggle.
                    ToggleEditMode();
                    e.Handled = true;
                    return;

                case Key.S:
                    RunAlign();
                    e.Handled = true;
                    return;

                case Key.Left: Left -= step; changed = true; break;
                case Key.Right: Left += step; changed = true; break;
                case Key.Up: Top -= step; changed = true; break;
                case Key.Down: Top += step; changed = true; break;

                // Tab would otherwise move focus rather than reach us.
                case Key.Tab:
                case Key.OemCloseBrackets:
                    SelectParameter(+1);
                    changed = true;
                    break;

                case Key.OemOpenBrackets:
                    SelectParameter(-1);
                    changed = true;
                    break;

                case Key.OemComma:
                case Key.OemPeriod:
                {
                    var param = SelectedParameter();
                    if (param != null)
                    {
                        int scale = shift ? 5 : 1;
                        param.Nudge(_cfg, e.Key == Key.OemComma ? -scale : +scale);
                        changed = true;
                    }
                    break;
                }
            }

            if (changed)
            {
                e.Handled = true;
                Relayout();
                Render();
                UpdateHint();
            }
        }

        /// <summary>
        /// One click on the box, then everything is measured: the rectangle from the
        /// panel border, rows from the text spacing, and the title for recognising the box
        /// later. The overlay hides while the screen is read so it never measures itself.
        /// </summary>
        private void RunAlign()
        {
            if (_aligning) return;
            var picker = new PointPicker();
            picker.ShowDialog();
            if (!picker.Result.HasValue) { ShowSnapMessage("Alignment cancelled."); return; }

            _aligning = true;
            UpdateWatcher();
            var pt = picker.Result.Value;
            var vs = PointPicker.VirtualScreen();
            Visibility = Visibility.Hidden;
            _hint.HideHint();

            // Let the picker and overlay leave the screen before it is captured.
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
            timer.Tick += delegate
            {
                timer.Stop();
                System.Threading.Tasks.Task.Factory.StartNew(() =>
                        BoxAligner.AlignAt((int)pt.X, (int)pt.Y, vs.X, vs.Y, vs.Width, vs.Height))
                    .ContinueWith(t =>
                    {
                        _aligning = false;
                        UpdateWatcher();
                        Visibility = Visibility.Visible;
                        var result = t.Exception == null ? t.Result
                                   : new AlignmentResult { Message = "Alignment failed: " + t.Exception.InnerException.Message };
                        if (result.Ok) ApplyAlignment(result);
                        ShowSnapMessage(result.Ok
                            ? string.Format("{0}  {1}x{2}  rows {3}  pitch {4:0.0}  confidence {5:0%}",
                                            result.Message, result.Width, result.Height,
                                            result.Grid.Rows, result.Grid.Pitch, result.Confidence)
                            : result.Message);
                        Activate();
                    }, System.Threading.Tasks.TaskScheduler.FromCurrentSynchronizationContext());
            };
            timer.Start();
        }

        /// <summary>
        /// Writes a measurement into the config. The layout works in fractions of the box,
        /// so the measured row band becomes the title and footer fractions.
        /// </summary>
        private void ApplyAlignment(AlignmentResult r)
        {
            Left = r.Left; Top = r.Top;
            Width = r.Width;
            Height = r.Height + (_cfg.ShowInfoBar ? _cfg.InfoBarHeight : 0) + _pitExtra;

            var g = r.Grid;
            _cfg.DeriveLayout = true;
            _cfg.VisibleRows = g.Rows;
            _cfg.TitleFrac = Math.Max(0, g.BandTop / r.Height);
            _cfg.FooterFrac = Math.Max(0, 1.0 - g.BandBottom / r.Height);
            _cfg.RowOffsetTrim = 0;

            _title = r.Title;
            if (_title != null) { try { _title.Save(TitleTemplate.DefaultPath()); } catch (Exception) { } }
            _relativeOpen = _title != null;
            _lastTitleCheck = DateTime.UtcNow;
            _titleMisses = 0;
            _relocateNow = false;
            _lastAlign = r;
            if (_hudContext >= 0) _byContext[_hudContext] = r;

            SyncGeometry();
            Relayout();
            Render();
            UpdateHint();
            UpdateWatcher();
        }

        private void ShowSnapMessage(string text)
        {
            _snapMessage = text;
            _snapMessageUntil = DateTime.UtcNow.AddSeconds(6);
            UpdateHint();
        }

        /// <summary>
        /// The parameter list for the active layout mode, rebuilt on a mode change so it
        /// never offers a value that mode ignores.
        /// </summary>
        private List<EditParameter> Parameters()
        {
            if (_params == null || _paramsDerived != _cfg.DeriveLayout)
            {
                _params = EditParameters.For(_cfg);
                _paramsDerived = _cfg.DeriveLayout;
                if (_paramIndex >= _params.Count) _paramIndex = 0;
            }
            return _params;
        }

        private EditParameter SelectedParameter()
        {
            var list = Parameters();
            if (list.Count == 0) return null;
            return list[Math.Max(0, Math.Min(list.Count - 1, _paramIndex))];
        }

        /// <summary>Moves the selection, wrapping at both ends.</summary>
        private void SelectParameter(int direction)
        {
            var list = Parameters();
            if (list.Count == 0) return;
            _paramIndex = ((_paramIndex + direction) % list.Count + list.Count) % list.Count;
        }

        /// <summary>
        /// Shows the live alignment numbers, for dialling them in by eye. Drawn in its
        /// own window above the box rather than on the overlay canvas, since the readout
        /// is about as wide as the box and would cover the rows it is meant to align.
        /// </summary>
        private void UpdateHint()
        {
            if (!_editMode) { _hint.HideHint(); return; }

            string text;

            // While fresh, a snap result outranks the usual readout: it is the one thing
            // needing a check before it is trusted.
            if (_snapMessage.Length > 0 && DateTime.UtcNow < _snapMessageUntil)
            {
                text = "ALIGN  " + _snapMessage + "   [S click the box again] [Esc done]";
            }
            else
            {
                var list = Parameters();
                var sel = SelectedParameter();
                string selText = sel == null
                    ? "no parameters"
                    : string.Format("{0} {1}  ({2}/{3})",
                                    sel.Name, sel.Display(_cfg), _paramIndex + 1, list.Count);

                // Row count is measured, so report it rather than offering it as a key.
                string measured = _cfg.DeriveLayout
                    ? string.Format("  rows {0} (auto)  pitch {1:0.0}", _cfg.VisibleRows, _metrics.RowPitch)
                    : "";

                text = string.Format(
                    "{0}x{1}{2}   ◀ {3} ▶   " +
                    "[S click the box to align] [arrows move] [Tab / [ ] select] [ , . adjust] [Esc done]",
                    (int)Width, (int)BoxHeight, measured, selText);
            }

            _hint.ShowAbove(text, Left, Top, Width);
        }

        /// <summary>
        /// Re-reads the title captured at alignment. Two misses in a row hide the overlay,
        /// so one frame of a flickering title never blinks it off.
        /// </summary>
        private void PollActiveBox(bool match)
        {
            if (_title == null || _aligning) return;
            _titleMisses = match ? 0 : _titleMisses + 1;
            if (match) { _relocateDelay = RelocateMinDelay; _relocateNow = false; }
            else
            {
                // Lost for a second: allow a few searches, then wait for a trigger.
                if (_titleMisses == 4) _relocateBudget = RelocateTries;
                if (_titleMisses >= 4 || _relocateNow) TryRelocate();
            }
            bool open = match || (_relativeOpen && _titleMisses < 2);
            if (open == _relativeOpen) return;
            _relativeOpen = open;
            Render();
        }

        /// <summary>
        /// The sim switched HUD layout, so the box has probably moved. Jump to where it was
        /// last seen in this layout, or search at once rather than waiting for misses.
        /// </summary>
        private void CheckHudContext(TelemetrySnapshot snap)
        {
            if (!snap.Connected || snap.HudContext == _hudContext) return;
            bool first = _hudContext < 0;
            _hudContext = snap.HudContext;
            if (first) { if (_lastAlign != null) _byContext[_hudContext] = _lastAlign; return; }
            if (_editMode || _aligning) return;

            AlignmentResult known;
            if (_byContext.TryGetValue(_hudContext, out known)) ApplyAlignment(known);
            RelocateSoon();
        }

        /// <summary>Searches shortly, once the sim has redrawn its HUD for the new view.</summary>
        private void RelocateSoon()
        {
            _nextRelocate = DateTime.UtcNow.AddMilliseconds(300);
            _relocateDelay = RelocateMinDelay;
            _relocateBudget = RelocateTries;
            _relocateNow = true;
        }

        /// <summary>
        /// The title has been gone a second: look for the box elsewhere on the desktop, in
        /// the background, and realign onto it if found. Only while the sim is running and
        /// not while editing, where the frame itself would be in the capture.
        /// </summary>
        private void TryRelocate()
        {
            if (_relocating || _editMode || _latest == null || !_latest.Connected) return;
            bool titleOnly = false, lost = false;
            if (_relocateBudget > 0)
            {
                if (DateTime.UtcNow < _nextRelocate) return;
                _relocateBudget--;
            }
            else
            {
                // Lost watch: same-size title look every 2 s, the costly any-size search every
                // 15th time (~30 s). Without DXGI each desktop grab costs ~40 ms, so it slows to 10 s.
                if (DateTime.UtcNow < _nextLostScan) return;
                _nextLostScan = DateTime.UtcNow.AddSeconds(ScreenCapture.Fast != null ? 2 : 10);
                titleOnly = _lostScans++ % 15 != 0;
                lost = true;
            }

            _relocating = true;
            var tpl = _title;
            var vs = PointPicker.VirtualScreen();
            var near = new System.Drawing.Rectangle((int)Left, (int)Top, (int)ActualWidth, (int)BoxHeight);
            // Lost-watch looks skip the near grab; the desktop search right after covers it anyway.
            var nearFirst = lost ? System.Drawing.Rectangle.Empty : near;
            System.Threading.Tasks.Task.Factory.StartNew(() => BoxRelocator.FindOnScreen(tpl, nearFirst, vs.X, vs.Y, vs.Width, vs.Height, titleOnly))
                .ContinueWith(t =>
                {
                    _relocating = false;
                    var r = t.Exception == null ? t.Result : null;
                    // Relocation follows a moved box, never a resized one: iRacing's collapsed box has the
                    // same title, and latching onto it lost the full box. A real resize needs a fresh alignment.
                    if (r != null && (r.Grid == null || r.Grid.Rows < 3 ||
                                      Math.Abs(r.Width - near.Width) > near.Width * 0.12 ||
                                      Math.Abs(r.Height - near.Height) > near.Height * 0.15)) r = null;
                    if (r != null && !_editMode && !_aligning && _title == tpl)
                    {
                        ApplyAlignment(r);
                        SaveGeometry();
                        _relocateDelay = RelocateMinDelay;
                        _relocateBudget = 0;
                        _lostScans = 0;
                        return;
                    }
                    _nextRelocate = DateTime.UtcNow.AddSeconds(_relocateDelay);
                    _relocateDelay = Math.Min(RelocateMaxDelay, _relocateDelay * 2);
                }, System.Threading.Tasks.TaskScheduler.FromCurrentSynchronizationContext());
        }

        /// <summary>
        /// Follows the player's highlighted row, so the columns track a scrolled box. Pitch
        /// and row count come from alignment and are not re-guessed here.
        /// </summary>
        private void PollSelfRow(BoxReading r)
        {
            double? found = r.BadgeFound ? (double?)(r.BadgeCentreY + _cfg.RowOffsetTrim) : null;
            bool changed = found.HasValue != _selfRowScreenY.HasValue ||
                           (found.HasValue && Math.Abs(found.Value - _selfRowScreenY.Value) > 0.5);
            _selfRowScreenY = found;
            if (!changed) return;
            if (_editMode) Relayout();
            Render();
        }

        private void ToggleEditMode()
        {
            _editMode = !_editMode;
            if (!_editMode) SaveGeometry();
            ApplyMode();
            Relayout();
            UpdateTray();
        }

        /// <summary>
        /// Turns the detection bypass on or off. The gate in Render reads the flag
        /// directly; this goes through ApplyMode because debug also forces full opacity.
        /// </summary>
        private void ToggleDebugMode()
        {
            _debugMode = !_debugMode;

            // ApplyMode owns opacity, which debug forces to full, and ends in a Render.
            ApplyMode();
            UpdateTray();
        }

        private void ApplyMode()
        {
            var vis = _editMode ? Visibility.Visible : Visibility.Collapsed;
            _editFrame.Visibility = vis;
            _stripFrame.Visibility = vis;
            foreach (var g in _grips) g.Visibility = vis;
            if (!_editMode) _hint.HideHint();

            // Paint a backing only when asked. Tinting the area darkens the game's own
            // black box and breaks the illusion that the extra columns belong to it.
            _backing.Visibility = _cfg.ShowBacking ? Visibility.Visible : Visibility.Collapsed;
            _backing.Background = new SolidColorBrush(Color.FromArgb(190, 6, 6, 8));

            // Debug draw goes fully opaque too. A diagnostic behind a low locked-mode
            // opacity is exactly as hard to read as the problem it was turned on to
            // investigate. Click-through still follows edit mode alone: debug is a
            // read-only view and must never start taking mouse input meant for the sim.
            Opacity = (_editMode || _debugMode) ? 1.0 : _cfg.Opacity;
            NativeWindow.SetClickThrough(this, !_editMode);
            EditModeActive = _editMode;
            var editChanged = EditModeChanged;
            if (editChanged != null) editChanged(_editMode);

            // The alignment keys are events on this window, so editing only works once
            // it holds focus. Claim it here rather than relying on the click that opened
            // the mode - that one landed on the tray menu.
            if (_editMode)
            {
                Activate();
                Focus();
            }

            Render();
        }

        /// <summary>
        /// Copies the live window rect into the config without writing the file. Screen
        /// reads take their rectangles from there, so it has to keep up with a frame
        /// being moved, or the title sampler ends up pointing where the frame was.
        /// </summary>
        private void SyncGeometry()
        {
            _cfg.Left = Left; _cfg.Top = Top;
            _cfg.Width = Width; _cfg.Height = Height - _pitExtra;
        }

        private void SaveGeometry()
        {
            SyncGeometry();
            _cfg.SaveInBackground();
        }

        /// <summary>Monitor layout or resolution changed, so saved positions per view are stale.</summary>
        private void OnDisplayChanged(object sender, EventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (ScreenCapture.Fast != null) ScreenCapture.Fast.Reset();
                _byContext.Clear();
                if (!_editMode && !_aligning) RelocateSoon();
            }));
        }

        private void OnClosed(object sender, EventArgs e)
        {
            _telemetry.SnapshotReady -= OnSnapshot;
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
            if (_watcher != null) { _watcher.Dispose(); _watcher = null; }
            SyncGeometry();
            _cfg.Save();

            // The shell keeps a dead tray entry until something pokes it, so remove it
            // explicitly rather than leaving a ghost icon.
            if (_tray != null) { _tray.Dispose(); _tray = null; }

            _hint.Close();
        }

        // ---- Rendering ----

        private void OnSnapshot(TelemetrySnapshot snap)
        {
            _latest = snap;
            // One pending draw at most, below input: a backlog of 60 Hz draws starved the
            // tray menu, drags and the box watcher's readings.
            if (_snapQueued) return;
            _snapQueued = true;
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate
            {
                _snapQueued = false;
                var s = _latest;
                if (s != null) CheckHudContext(s);
                Render();
            }));
        }

        private RowVisual MakeRowVisual()
        {
            var rv = new RowVisual
            {
                Pit = MakeText(_cfg.FontSize - 2, FontWeights.Bold, TextAlignment.Center),
                Last = MakeText(_cfg.FontSize, FontWeights.SemiBold, TextAlignment.Center),
                Extra = MakeText(_cfg.FontSize - 2, FontWeights.Normal, TextAlignment.Center),
                Shared = MakeText(_cfg.FontSize - 2, FontWeights.SemiBold, TextAlignment.Center),
                CarIcon = new Image { Stretch = Stretch.Uniform, IsHitTestVisible = false },
                Faster = new System.Windows.Shapes.Rectangle
                {
                    Fill = RowPalette.FasterClass, RadiusX = 1, RadiusY = 1,
                    IsHitTestVisible = false, Visibility = Visibility.Collapsed
                }
            };

            // The default scaler leaves a 64px logo soft and slightly aliased at icon
            // size; high-quality downscaling keeps the mark readable in a row.
            RenderOptions.SetBitmapScalingMode(rv.CarIcon, BitmapScalingMode.HighQuality);

            // Added first so it sits under the lap time.
            rv.LastBacking = new System.Windows.Shapes.Rectangle { IsHitTestVisible = false, Visibility = Visibility.Collapsed };
            _canvas.Children.Add(rv.LastBacking);
            _canvas.Children.Add(rv.Pit);
            _canvas.Children.Add(rv.Last);
            _canvas.Children.Add(rv.Extra);
            _canvas.Children.Add(rv.Shared);
            _canvas.Children.Add(rv.CarIcon);
            _canvas.Children.Add(rv.Faster);
            return rv;
        }

        /// <summary>
        /// Shows or hides the title row figures and the event strip. Relayout owns their size
        /// and position; this gates only whether they draw, so the two never fight.
        /// </summary>
        private void ShowInfoBar(bool visible, TelemetrySnapshot snap)
        {
            bool on = visible && _cfg.ShowInfoBar;
            var want = on ? Visibility.Visible : Visibility.Collapsed;
            if (_titleBar.Root.Visibility != want) _titleBar.Root.Visibility = want;
            if (!on) { _strip.Hide(); SetPitExtra(false); return; }

            _titleBar.Update(snap.Conditions);
            var input = new Events.StripInputs
            {
                Conditions = snap.Conditions,
                PitShow = snap.PitMap != null && snap.PitMap.ShowPit,
                Prediction = snap.PitMap != null ? snap.PitMap.Prediction : null,
                PitGuess = snap.PitMap != null && !(snap.PitMap.LaneLearned && snap.PitMap.ServiceLearned),
                IncidentsEnabled = _cfg.ShowIncidents,
                PitHideDelaySec = _cfg.PitMapHideDelay
            };
            var frame = _events.Update(input, Environment.TickCount64);
            SetPitExtra(frame.Pit != null);
            _strip.Update(frame);
        }

        /// <summary>Grows the window down for the pit panel, or back; the box itself stays put.</summary>
        private void SetPitExtra(bool pit)
        {
            double want = pit && _cfg.ShowInfoBar ? Math.Max(0, PitPanelHeight - _cfg.InfoBarHeight) : 0;
            if (Math.Abs(want - _pitExtra) < 0.5) return;
            double delta = want - _pitExtra;
            _pitExtra = want;
            Height = Math.Max(1, Height + delta);
        }

        private double StripFont { get { return Math.Max(9, _cfg.FontSize - 1); } }
        private double PitPanelHeight { get { return EventStrip.PitHeightFor(_cfg.InfoBarHeight, StripFont); } }

        private void HideAllRows()
        {
            foreach (var rv in _rowVisuals) rv.Hide();
        }

        private void Render()
        {
            var snap = _latest ?? new TelemetrySnapshot { Connected = false };

            // Detection says which box is open, and only Relative has content, so
            // anything else hides rather than drawing over the wrong panel. The box
            // scrolls, so the player's row is wherever the amber highlight is; without
            // it, draw nothing rather than attach lap data to the wrong people.
            // Debug draw bypasses all of it, deliberately: it exists to be turned on
            // when nothing is appearing, so it cannot depend on the same checks that
            // are suppressing the draw.
            // No title check for a second means the watcher has stopped seeing the box, so stop drawing.
            bool fresh = _title == null || (DateTime.UtcNow - _lastTitleCheck).TotalSeconds < 1.0;
            bool haveBox = _editMode || _debugMode ||
                           (_selfRowScreenY.HasValue && (_title == null || (_relativeOpen && fresh)));
            RelativeDrawn = haveBox;

            // The conditions bar belongs to the same panel and comes and goes with it.
            // On its own it reads as a stray strip over the track, with nothing above to
            // say what it belongs to.
            ShowInfoBar(haveBox, snap);

            // Marked only when debug is doing something edit mode would not already be
            // doing, so the two frames never stack on the same rectangle.
            _debugFrame.Visibility = (_debugMode && !_editMode)
                ? Visibility.Visible
                : Visibility.Collapsed;

            UpdateTray();

            if (!haveBox)
            {
                HideAllRows();
                return;
            }

            // Edit mode always draws sample rows, live telemetry or not. Real rows are
            // often blank between sessions - no laps set, nobody pitted - which leaves
            // nothing to see the columns against.
            List<RelativeRow> rows;
            if (_editMode) rows = SampleRows.Build();
            else if (snap.Connected && snap.InSession) rows = snap.Rows;
            else if (_debugMode) rows = SampleRows.Build();
            else rows = new List<RelativeRow>();

            while (_rowVisuals.Count < rows.Count) _rowVisuals.Add(MakeRowVisual());

            // The box pins your car to the middle row, so anchor the grid on it.
            // (snap.Standings is built every tick but has no render path here; this
            // draws the Relative rows only.)
            int selfIndex = 0;
            for (int i = 0; i < rows.Count; i++) if (rows[i].IsSelf) { selfIndex = i; break; }

            for (int i = 0; i < _rowVisuals.Count; i++)
            {
                var rv = _rowVisuals[i];
                if (i >= rows.Count) { rv.Hide(); continue; }

                var r = rows[i];

                // The stock box pins your car to a fixed centre row and scrolls the
                // field around it. Anchoring on the self row keeps the columns locked to
                // the game's rows even with fewer cars above you than below - the start
                // of a session, or running at the back. Anchor on the highlight when it
                // is visible so the columns follow a scroll; fall back to the derived
                // centre in edit mode.
                double anchor = _selfRowScreenY ?? _metrics.SelfRowY;
                double y = anchor + (i - selfIndex) * _metrics.RowPitch;

                // Rows live strictly between the title bar and the footer; clipping
                // against the whole box would let a scrolled row sit in either. The
                // small tolerance absorbs sub-pixel rounding in the pitch.
                const double edgeTolerance = 1.5;
                double half = _metrics.RowPitch / 2.0;
                if (y - half < RowBandTop - edgeTolerance ||
                    y + half > RowBandBottom + edgeTolerance)
                {
                    rv.Hide();
                    continue;
                }

                _rowPainter.Paint(rv, r);

                PlaceText(rv.Pit, _metrics.PitX, y, _metrics.PitW);
                PlaceText(rv.Extra, _metrics.ExtraX, y, _metrics.ExtraW);
                PlaceText(rv.Last, _metrics.LastX, y, _metrics.LastW);
                PlaceText(rv.Shared, _metrics.IrX, y, _metrics.IrW);
                PlaceLastBacking(rv, y);
                if (rv.CarIcon.Visibility == Visibility.Visible)
                    PlaceIcon(rv.CarIcon, _metrics.CarIconX, y, _metrics.CarIconW, _metrics.RowPitch);
                if (rv.Faster.Visibility == Visibility.Visible)
                    PlaceBar(rv.Faster, y, _metrics.RowPitch);
            }
        }
    }
}
