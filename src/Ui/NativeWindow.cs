using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace RelativePlus.Ui
{
    /// <summary>
    /// The window-style interop both overlay windows need. The overlay and the edit-mode
    /// hint both sit over the running sim and want the same treatment: out of the taskbar
    /// and the Alt-Tab list, and, when locked, never taking the mouse or the focus.
    /// </summary>
    internal static class NativeWindow
    {
        private const int GwlExStyle = -20;
        private const int WsExTransparent = 0x00000020;
        private const int WsExToolWindow = 0x00000080;
        private const int WsExNoActivate = 0x08000000;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        /// <summary>
        /// Marks the window as a tool window and sets whether it is click-through and
        /// refuses activation. One call sets both, since the two go together. Locked, it
        /// must never take focus - stealing activation over a running sim drops inputs
        /// mid-corner. Editing, it has to be focusable, because the alignment keys are
        /// ordinary key events on the window. Does nothing before the window has a
        /// handle; callers apply it again once one exists.
        /// </summary>
        public static void SetClickThrough(Window window, bool clickThrough)
        {
            IntPtr handle = new WindowInteropHelper(window).Handle;
            if (handle == IntPtr.Zero) return;

            int style = GetWindowLong(handle, GwlExStyle) | WsExToolWindow;
            if (clickThrough) style |= WsExTransparent | WsExNoActivate;
            else style &= ~(WsExTransparent | WsExNoActivate);

            SetWindowLong(handle, GwlExStyle, style);
        }
    }
}
