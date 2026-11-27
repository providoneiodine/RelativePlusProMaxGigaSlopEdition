using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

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
        private readonly NotifyIcon _icon;
        private readonly ToolStripMenuItem _status;
        private readonly ToolStripMenuItem _edit;
        private readonly ToolStripMenuItem _snap;
        private readonly ToolStripMenuItem _debug;

        /// <summary>Raised when the user picks the edit item, which toggles.</summary>
        public event Action EditRequested;

        /// <summary>Raised when the user picks Align to box.</summary>
        public event Action SnapRequested;

        /// <summary>Raised when the user picks Debug draw, which toggles.</summary>
        public event Action DebugRequested;

        /// <summary>Raised when the user picks Exit.</summary>
        public event Action ExitRequested;

        public TrayIcon()
        {
            _icon = new NotifyIcon
            {
                Icon = Load(),
                Text = "RelativePlus",
                Visible = true
            };

            var menu = new ContextMenuStrip();

            _status = new ToolStripMenuItem("Starting...") { Enabled = false };
            menu.Items.Add(_status);
            menu.Items.Add(new ToolStripSeparator());

            _edit = new ToolStripMenuItem("Edit alignment");
            _edit.Click += delegate { var h = EditRequested; if (h != null) h(); };
            menu.Items.Add(_edit);

            // One click on the box; enters edit mode first if needed.
            _snap = new ToolStripMenuItem("Align to box");
            _snap.Click += delegate { var h = SnapRequested; if (h != null) h(); };
            menu.Items.Add(_snap);

            // Draws regardless of what detection can see. Separated from the alignment
            // items above because it is a diagnostic rather than a setup step: it is
            // reached when the overlay is drawing nothing and the question is why.
            menu.Items.Add(new ToolStripSeparator());

            _debug = new ToolStripMenuItem("Debug draw");
            _debug.CheckOnClick = true;
            _debug.Click += delegate { var h = DebugRequested; if (h != null) h(); };
            menu.Items.Add(_debug);

            menu.Items.Add(new ToolStripSeparator());

            var exit = new ToolStripMenuItem("Exit");
            exit.Click += delegate { var h = ExitRequested; if (h != null) h(); };
            menu.Items.Add(exit);

            _icon.ContextMenuStrip = menu;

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

            _status.Text = state;

            // Kept in step with the real state rather than left to CheckOnClick alone,
            // so the tick still reads correctly if the mode is ever changed elsewhere.
            _debug.Checked = debugMode;

            // The menu item is the way in and the way out, since the keys only work while
            // the overlay holds focus and Esc is easy to miss.
            _edit.Text = editMode ? "Finish aligning" : "Edit alignment";

            // NotifyIcon.Text is capped at 63 characters by the shell.
            string tip = "RelativePlus - " + state;
            if (tip.Length > 63) tip = tip.Substring(0, 63);
            _icon.Text = tip;
        }

        public void Dispose()
        {
            _icon.Visible = false;
            _icon.Dispose();
        }
    }
}
