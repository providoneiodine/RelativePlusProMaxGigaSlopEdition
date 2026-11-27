using System;
using System.Drawing;
using System.Drawing.Imaging;

namespace RelativePlus.Screen
{
    /// <summary>
    /// One captured image as plain arrays, so the measuring code never touches GDI and
    /// can be tested on rendered bitmaps. Origin is where the capture sat on screen.
    /// </summary>
    internal sealed class Frame
    {
        public readonly int Width, Height;
        public readonly int OriginX, OriginY;

        /// <summary>Packed 0x00RRGGBB per pixel, row-major.</summary>
        public readonly int[] Rgb;

        private float[] _lum;
        private bool _lumStale = true;

        public Frame(int w, int h, int originX, int originY)
        {
            Width = w; Height = h; OriginX = originX; OriginY = originY;
            Rgb = new int[w * h];
        }

        /// <summary>Luminance per pixel, 0-255, worked out on first use after each capture.</summary>
        public float[] Lum
        {
            get
            {
                if (_lum == null) _lum = new float[Rgb.Length];
                if (_lumStale)
                {
                    for (int i = 0; i < Rgb.Length; i++)
                    {
                        int c = Rgb[i];
                        _lum[i] = 0.2126f * ((c >> 16) & 255) + 0.7152f * ((c >> 8) & 255) + 0.0722f * (c & 255);
                    }
                    _lumStale = false;
                }
                return _lum;
            }
        }

        public float L(int x, int y) { return Lum[y * Width + x]; }

        /// <summary>Captures the screen again into the same buffers; false when the grab fails.</summary>
        public bool Recapture()
        {
            _lumStale = true;
            return ScreenCapture.GrabInto(OriginX, OriginY, Width, Height, Rgb);
        }

        /// <summary>Grabs a screen rectangle, or null when the capture fails.</summary>
        public static Frame Grab(int x, int y, int w, int h)
        {
            if (w <= 0 || h <= 0) return null;
            var f = new Frame(w, h, x, y);
            return f.Recapture() ? f : null;
        }

        /// <summary>Copies a rectangle in frame pixels, clipped to the frame.</summary>
        public Frame Sub(int x, int y, int w, int h)
        {
            int x0 = Math.Max(0, x), y0 = Math.Max(0, y);
            int x1 = Math.Min(Width, x + w), y1 = Math.Min(Height, y + h);
            var f = new Frame(Math.Max(0, x1 - x0), Math.Max(0, y1 - y0), OriginX + x0, OriginY + y0);
            for (int yy = 0; yy < f.Height; yy++)
                Array.Copy(Rgb, (y0 + yy) * Width + x0, f.Rgb, yy * f.Width, f.Width);
            return f;
        }

        public static Frame FromBitmap(Bitmap img, int originX, int originY)
        {
            int w = img.Width, h = img.Height;
            var f = new Frame(w, h, originX, originY);
            var data = img.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
            try
            {
                unsafe
                {
                    byte* basePtr = (byte*)data.Scan0;
                    for (int y = 0; y < h; y++)
                    {
                        int* row = (int*)(basePtr + y * data.Stride);
                        int o = y * w;
                        for (int x = 0; x < w; x++) f.Rgb[o + x] = row[x] & 0xFFFFFF;
                    }
                }
            }
            finally { img.UnlockBits(data); }
            return f;
        }

        /// <summary>The sim's amber chrome: title text, footer and the self-row badge.</summary>
        public static bool IsAmber(int rgb)
        {
            return IsAmber((rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255);
        }

        public static bool IsAmber(int r, int g, int b)
        {
            return r > 150 && g > 100 && b < 120 && r - b > 70 && r >= g;
        }
    }
}
