using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using Forms = System.Windows.Forms;
using Wpf = System.Windows.Controls;

namespace RelativePlus.Ui
{
    /// <summary>
    /// Notification-area icon, so a click-through overlay with nothing on screen is still
    /// visibly running. Locked, the window takes no mouse and draws nothing unless the
    /// Relative box is open, leaving no way to tell "waiting" from "not running", or to
    /// close it without the keyboard. The tray entry answers both.
    /// </summary>
    internal sealed class TrayIcon : IDisposable
    {
        private readonly Forms.NotifyIcon _icon;
        private readonly Wpf.ContextMenu _menu;
        private readonly Wpf.MenuItem _status;
        private readonly Wpf.MenuItem _edit;
        private readonly Wpf.MenuItem _snap;
        private readonly Wpf.MenuItem _debug;

        /// <summary>Raised when the user picks the edit item, which toggles.</summary>
        public event Action EditRequested;

        /// <summary>Raised when the user picks Align to box.</summary>
        public event Action SnapRequested;

        /// <summary>Raised when the user picks Debug draw, which toggles.</summary>
        public event Action DebugRequested;

        /// <summary>Raised when the user picks Exit.</summary>
        public event Action ExitRequested;

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        public TrayIcon()
        {
            _icon = new Forms.NotifyIcon
            {
                Icon = Load(),
                Text = "RelativePlus",
                Visible = true
            };

            // A WPF menu rather than the WinForms one, so it is set in Allo like the rest of the app.
            _menu = new Wpf.ContextMenu { Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint };
            UiFont.Apply(_menu);
            _menu.FontSize = 13;

            _status = new Wpf.MenuItem { Header = "Starting...", IsEnabled = false };
            _menu.Items.Add(_status);
            _menu.Items.Add(new Wpf.Separator());

            _edit = new Wpf.MenuItem { Header = "Edit alignment" };
            _edit.Click += delegate { var h = EditRequested; if (h != null) h(); };
            _menu.Items.Add(_edit);

            // One click on the box; enters edit mode first if needed.
            _snap = new Wpf.MenuItem { Header = "Align to box" };
            _snap.Click += delegate { var h = SnapRequested; if (h != null) h(); };
            _menu.Items.Add(_snap);

            // A diagnostic rather than a setup step, for when the overlay draws nothing and the question is why.
            _menu.Items.Add(new Wpf.Separator());

            _debug = new Wpf.MenuItem { Header = "Debug draw", IsCheckable = true };
            _debug.Click += delegate { var h = DebugRequested; if (h != null) h(); };
            _menu.Items.Add(_debug);

            _menu.Items.Add(new Wpf.Separator());

            var exit = new Wpf.MenuItem { Header = "Exit" };
            exit.Click += delegate { var h = ExitRequested; if (h != null) h(); };
            _menu.Items.Add(exit);

            // The menu's popup must own the foreground, or a click elsewhere never closes it.
            _menu.Opened += delegate
            {
                var src = System.Windows.PresentationSource.FromVisual(_menu) as HwndSource;
                if (src != null) SetForegroundWindow(src.Handle);
            };
            _icon.MouseUp += (s, e) => { if (e.Button == Forms.MouseButtons.Right) _menu.IsOpen = true; };

            // Double-click is the usual way into a tray app, and the quickest route to
            // the alignment frame - there is no hotkey for it.
            _icon.DoubleClick += delegate { var h = EditRequested; if (h != null) h(); };
        }

        /// <summary>
        /// Loads the shipped icon, falling back to the one embedded in the exe so a
        /// missing asset never stops the overlay running.
        /// </summary>
        private static Icon Load()
        {
            try
            {
                string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
                                           "RelativePlus.ico");
                if (File.Exists(path)) return new Icon(path);
            }
            catch (Exception) { }

            try
            {
                // The exe itself: in a single-file build the assembly has no path of its own.
                return Icon.ExtractAssociatedIcon(Environment.ProcessPath);
            }
            catch (Exception) { return SystemIcons.Application; }
        }

        /// <summary>
        /// Updates the hover text and menu header. The tooltip is what someone reads when
        /// the overlay is drawing nothing and they want to know why.
        /// </summary>
        public void SetStatus(bool editMode, bool boxVisible, bool connected, bool debugMode)
        {
            string state;
            if (editMode) state = "Edit mode - aligning";
            else if (debugMode) state = "Debug draw - ignoring detection";
            else if (!connected) state = "Waiting for iRacing";
            else if (!boxVisible) state = "Relative box not open";
            else state = "Active";

            // Only on change: this runs every tick and a new header value would re-layout the menu.
            if (!state.Equals(_status.Header)) _status.Header = state;

            // Kept in step with the real state, so the tick still reads correctly if the mode changes elsewhere.
            if (_debug.IsChecked != debugMode) _debug.IsChecked = debugMode;

            // The menu item is the way in and the way out, since the keys only work while
            // the overlay holds focus and Esc is easy to miss.
            string edit = editMode ? "Finish aligning" : "Edit alignment";
            if (!edit.Equals(_edit.Header)) _edit.Header = edit;

            // NotifyIcon.Text is capped at 63 characters by the shell.
            string tip = "RelativePlus - " + state;
            if (tip.Length > 63) tip = tip.Substring(0, 63);
            if (_icon.Text != tip) _icon.Text = tip;
        }

        public void Dispose()
        {
            _menu.IsOpen = false;
            _icon.Visible = false;
            _icon.Dispose();
        }
    }
}
