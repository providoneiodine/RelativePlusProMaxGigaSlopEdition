using System;
using System.Drawing;
using System.Threading;

namespace RelativePlus.Screen
{
    /// <summary>What one look at the box found.</summary>
    internal struct BoxReading
    {
        /// <summary>False on ticks where the title was not scored.</summary>
        public bool TitleChecked;
        public double TitleScore;
        public bool BadgeFound;

        /// <summary>Centre of the self-row badge, in pixels from the top of the box.</summary>
        public double BadgeCentreY;

        /// <summary>Fresh grab of the name strip left of the LAST cell, box-top aligned; null on other ticks.</summary>
        public Frame NameStrip;
    }

    /// <summary>
    /// Watches the box off the UI thread: one small grab per tick covers both the title and
    /// the badge strip, into a buffer reused while the box stays put. The badge is read
    /// every tick (10 Hz) and the title every other tick.
    /// </summary>
    internal sealed class BoxWatcher : IDisposable
    {
        private const int TickMs = 100;

        /// <summary>Raised on the watcher thread after each look.</summary>
        public event Action<BoxReading> Reading;

        private readonly object _lock = new object();
        private readonly AutoResetEvent _wake = new AutoResetEvent(false);
        private readonly Thread _thread;
        private volatile bool _stop;

        private Rectangle _box;
        private TitleTemplate _title;
        private bool _paused = true;
        private Frame _frame, _titleFrame;
        private int _tick;

        /// <summary>Name strip, box-relative; width 0 turns the probe off.</summary>
        private int _probeX, _probeW;

        /// <summary>Names only change when the order does, so twice a second is plenty.</summary>
        private const int ProbeEveryTicks = 5;

        public BoxWatcher()
        {
            _thread = new Thread(Run) { IsBackground = true, Name = "BoxWatcher", Priority = ThreadPriority.BelowNormal };
            _thread.Start();
        }

        /// <summary>Box in screen pixels, its title, and whether to pause (aligning, editing).</summary>
        public void Set(Rectangle box, TitleTemplate title, bool paused)
        {
            lock (_lock) { _box = box; _title = title; _paused = paused; }
        }

        /// <summary>Where the name strip sits, in pixels from the box's left edge; w 0 stops it.</summary>
        public void SetNameProbe(int x, int w)
        {
            lock (_lock) { _probeX = x; _probeW = w; }
        }

        private void Run()
        {
            while (!_stop)
            {
                try { Look(); } catch (Exception) { }
                _wake.WaitOne(TickMs);
            }
        }

        private void Look()
        {
            Rectangle box; TitleTemplate title; bool paused; int probeX, probeW;
            lock (_lock) { box = _box; title = _title; paused = _paused; probeX = _probeX; probeW = _probeW; }
            if (paused || box.Width <= 0 || box.Height <= 0) return;

            int span = Math.Max(20, box.Width / 6);
            var strip = new Rectangle(box.X, box.Y, span, box.Height);
            Rectangle area = strip;
            Rectangle titleRect = title == null ? Rectangle.Empty : new Rectangle(title.X - 1, title.Y - 1, title.W + 2, title.H + 2);
            // The title normally sits inside the box's top-left, so one grab covers both.
            bool together = title != null && Rectangle.Inflate(box, 50, 50).Contains(titleRect);
            if (together) area = Rectangle.Union(strip, titleRect);

            _frame = Reuse(_frame, area);
            var h0 = Reading;
            // A failed grab counts as a miss, so the overlay hides instead of sticking on screen.
            if (!_frame.Recapture()) { if (h0 != null) h0(new BoxReading { TitleChecked = title != null }); return; }

            var r = new BoxReading();
            double centre; int height;
            if (RowGrid.LocateBadge(_frame, box.X - area.X, box.Y - area.Y, span, box.Height, out centre, out height))
            {
                r.BadgeFound = true;
                r.BadgeCentreY = centre;
            }

            // A new frame each time, since the UI thread keeps it until the next one.
            int tick = _tick++;
            if (probeW > 0 && tick % ProbeEveryTicks == 0)
                r.NameStrip = Frame.Grab(box.X + probeX, box.Y, probeW, box.Height);

            if (title != null && (tick & 1) == 0)
            {
                Frame tf = _frame;
                if (!together)
                {
                    _titleFrame = Reuse(_titleFrame, titleRect);
                    tf = _titleFrame.Recapture() ? _titleFrame : null;
                }
                r.TitleChecked = true;
                r.TitleScore = title.Match(tf);
            }

            var h = Reading;
            if (h != null) h(r);
        }

        private static Frame Reuse(Frame f, Rectangle r)
        {
            return f != null && f.OriginX == r.X && f.OriginY == r.Y && f.Width == r.Width && f.Height == r.Height
                ? f : new Frame(r.Width, r.Height, r.X, r.Y);
        }

        public void Dispose()
        {
            _stop = true;
            _wake.Set();
            _thread.Join(500);
        }
    }
}
