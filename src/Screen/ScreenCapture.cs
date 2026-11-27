using System;
using System.Runtime.InteropServices;

namespace RelativePlus.Screen
{
    /// <summary>A capture path faster than GDI, such as DXGI desktop duplication.</summary>
    internal interface IFastCapture : IDisposable
    {
        /// <summary>Fills dst with 0x00RRGGBB pixels; false sends the caller to the GDI path.</summary>
        bool TryGrab(int x, int y, int w, int h, int[] dst);

        /// <summary>Drops cached outputs after a display change.</summary>
        void Reset();
    }

    /// <summary>
    /// Reads desktop pixels into a caller-owned buffer. The fast path is used when one is
    /// installed and falls back to BitBlt per call, so a lost duplication never blanks the
    /// overlay.
    /// </summary>
    internal static class ScreenCapture
    {
        /// <summary>Set once at startup; null keeps every grab on GDI (tests, old Windows).</summary>
        public static IFastCapture Fast;

        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr hdc);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleBitmap(IntPtr hdc, int w, int h);
        [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr hdc, IntPtr h);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr h);
        [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr dst, int dx, int dy, int w, int h,
                                                                   IntPtr src, int sx, int sy, int rop);
        [DllImport("gdi32.dll")] private static extern int GetDIBits(IntPtr hdc, IntPtr bmp, uint start, uint lines,
                                                                     int[] bits, ref BITMAPINFOHEADER bmi, uint usage);
        private const int SRCCOPY = 0x00CC0020;

        [StructLayout(LayoutKind.Sequential)]
        private struct BITMAPINFOHEADER
        {
            public int biSize, biWidth, biHeight;
            public short biPlanes, biBitCount;
            public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant;
        }

        /// <summary>Captures a screen rectangle into dst (w*h, row-major); false on failure.</summary>
        public static bool GrabInto(int x, int y, int w, int h, int[] dst)
        {
            if (w <= 0 || h <= 0 || dst == null || dst.Length < w * h) return false;
            var fast = Fast;
            if (fast != null)
            {
                try { if (fast.TryGrab(x, y, w, h, dst)) return true; }
                catch (Exception) { }
            }
            return GrabGdi(x, y, w, h, dst);
        }

        private static bool GrabGdi(int x, int y, int w, int h, int[] dst)
        {
            IntPtr srcDc = GetDC(IntPtr.Zero);
            IntPtr memDc = CreateCompatibleDC(srcDc);
            IntPtr bmp = CreateCompatibleBitmap(srcDc, w, h);
            IntPtr old = SelectObject(memDc, bmp);
            try
            {
                if (!BitBlt(memDc, 0, 0, w, h, srcDc, x, y, SRCCOPY)) return false;
                SelectObject(memDc, old);
                old = IntPtr.Zero;
                // Negative height asks for top-down rows, matching the buffer layout.
                var bi = new BITMAPINFOHEADER { biSize = 40, biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32 };
                if (GetDIBits(memDc, bmp, 0, (uint)h, dst, ref bi, 0) != h) return false;
                for (int i = 0; i < w * h; i++) dst[i] &= 0xFFFFFF;
                return true;
            }
            catch (Exception) { return false; }
            finally
            {
                if (old != IntPtr.Zero) SelectObject(memDc, old);
                DeleteObject(bmp);
                DeleteDC(memDc);
                ReleaseDC(IntPtr.Zero, srcDc);
            }
        }
    }
}
