using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

namespace RelativePlus.Sprites
{
    /// <summary>
    /// Maps a car's SDK CarID to a manufacturer icon, and the manufacturer to its tile
    /// in the shared sprite sheet.
    ///
    /// Ported from irdashies (github.com/tariknz/irdashies, MIT)
    /// </summary>
    internal static class ManufacturerSprites
    {
        public const int SpriteSize = 64;
        public const int SpritesPerRow = 7;
        public const int SpritesPerColumn = 6;

        private static readonly Dictionary<int, string> CarIdToManufacturer = new Dictionary<int, string>
        {
            { 1, "skipbarber" }, { 2, "unknown" }, { 3, "pontiac" }, { 4, "mazda" }, { 5, "ford" },
            { 10, "pontiac" }, { 11, "ford" }, { 12, "chevrolet" }, { 13, "radical" }, { 18, "unknown" },
            { 20, "chevrolet" }, { 21, "riley" }, { 22, "chevrolet" }, { 23, "scca" }, { 24, "chevrolet" },
            { 25, "lotus" }, { 26, "chevrolet" }, { 27, "vw" }, { 28, "ford" }, { 29, "dallara" },
            { 30, "ford" }, { 31, "unknown" }, { 33, "williams" }, { 34, "mazda" }, { 35, "mazda" },
            { 36, "iracing" }, { 37, "unknown" }, { 38, "chevrolet" }, { 39, "hpd" }, { 40, "ford" },
            { 41, "cadillac" }, { 42, "lotus" }, { 43, "mclaren" }, { 44, "kia" }, { 45, "chevrolet" },
            { 46, "ford" }, { 48, "ruf" }, { 49, "ruf" }, { 50, "ruf" }, { 51, "ford" },
            { 52, "ruf" }, { 54, "unknown" }, { 55, "bmw" }, { 56, "toyota" }, { 57, "dallara" },
            { 58, "chevrolet" }, { 59, "ford" }, { 60, "holden" }, { 61, "ford" }, { 62, "toyota" },
            { 63, "chevrolet" }, { 64, "astonmartin" }, { 67, "mazda" }, { 69, "toyota" }, { 70, "chevrolet" },
            { 71, "mclaren" }, { 72, "mercedes" }, { 73, "audi" }, { 74, "renault" }, { 76, "audi" },
            { 77, "nissan" }, { 78, "unknown" }, { 79, "iracing" }, { 80, "unknown" }, { 81, "ford" },
            { 82, "ford" }, { 83, "unknown" }, { 84, "unknown" }, { 85, "unknown" }, { 86, "unknown" },
            { 87, "unknown" }, { 88, "porsche" }, { 89, "unknown" }, { 91, "vw" }, { 92, "ford" },
            { 93, "ferrari" }, { 94, "ferrari" }, { 95, "unknown" }, { 96, "unknown" }, { 98, "audi" },
            { 99, "dallara" }, { 100, "porsche" }, { 101, "subaru" }, { 102, "porsche" }, { 103, "chevrolet" },
            { 104, "unknown" }, { 105, "renault" }, { 106, "dallara" }, { 107, "unknown" }, { 109, "bmw" },
            { 110, "ford" }, { 111, "chevrolet" }, { 112, "audi" }, { 113, "unknown" }, { 114, "chevrolet" },
            { 115, "ford" }, { 116, "toyota" }, { 117, "holden" }, { 118, "ford" }, { 119, "porsche" },
            { 120, "unknown" }, { 121, "unknown" }, { 122, "bmw" }, { 123, "ford" }, { 124, "chevrolet" },
            { 125, "ford" }, { 127, "chevrolet" }, { 128, "dallara" }, { 129, "dallara" }, { 131, "unknown" },
            { 132, "bmw" }, { 133, "lamborghini" }, { 134, "unknown" }, { 135, "mclaren" }, { 137, "porsche" },
            { 138, "vw" }, { 139, "chevrolet" }, { 140, "ford" }, { 141, "toyota" }, { 142, "vw" },
            { 143, "porsche" }, { 144, "ferrari" }, { 145, "mercedes" }, { 146, "hyundai" }, { 147, "honda" },
            { 148, "fia" }, { 149, "radical" }, { 150, "astonmartin" }, { 151, "chevrolet" }, { 152, "toyota" },
            { 153, "hyundai" }, { 154, "buick" }, { 155, "toyota" }, { 156, "mercedes" }, { 157, "mercedes" },
            { 158, "porsche" }, { 159, "bmw" }, { 160, "toyota" }, { 161, "mercedes" }, { 162, "renault" },
            { 163, "ford" }, { 164, "unknown" }, { 165, "ligier" }, { 167, "chevrolet" }, { 168, "cadillac" },
            { 169, "porsche" }, { 170, "acura" }, { 171, "toyota" }, { 172, "honda" }, { 173, "ferrari" },
            { 174, "porsche" }, { 175, "pontiac" }, { 176, "audi" }, { 178, "dallara" }, { 179, "srx" },
            { 180, "unknown" }, { 181, "unknown" }, { 182, "unknown" }, { 183, "unknown" }, { 184, "chevrolet" },
            { 185, "ford" }, { 186, "iracing" }, { 187, "iracing" }, { 188, "mclaren" }, { 189, "bmw" },
            { 190, "ford" }, { 191, "iracing" }, { 192, "chevrolet" }, { 193, "iracing" }, { 194, "acura" },
            { 195, "bmw" }, { 196, "ferrari" }, { 198, "chevrolet" }, { 199, "ford" }, { 200, "toyota" },
            { 201, "chevrolet" }, { 202, "ford" }, { 203, "ferrari" }, { 204, "ford" }, { 205, "dallara" },
            { 206, "astonmartin" }, { 207, "fia" }, { 208, "porsche" }, { 210, "audi" }, { 211, "dodgeram" },
            { 213, "unknown" }, { 214, "vw" }, { 215, "vw" }, { 216, "bmw" },
        };

        private static readonly Dictionary<string, int[]> SpritePosition = new Dictionary<string, int[]>
        {
            { "acura", new[] { 1, 0 } }, { "astonmartin", new[] { 2, 0 } }, { "audi", new[] { 3, 0 } },
            { "bmw", new[] { 4, 0 } }, { "bmwm", new[] { 5, 0 } }, { "buick", new[] { 6, 0 } },
            { "cadillac", new[] { 0, 1 } }, { "chevrolet", new[] { 1, 1 } }, { "dallara", new[] { 2, 1 } },
            { "dodgeram", new[] { 3, 1 } }, { "ferrari", new[] { 4, 1 } }, { "fia", new[] { 5, 1 } },
            { "ford", new[] { 6, 1 } }, { "holden", new[] { 0, 2 } }, { "honda", new[] { 1, 2 } },
            { "hpd", new[] { 2, 2 } }, { "hyundai", new[] { 3, 2 } }, { "iracing", new[] { 4, 2 } },
            { "kia", new[] { 5, 2 } }, { "lamborghini", new[] { 6, 2 } }, { "ligier", new[] { 0, 3 } },
            { "lotus", new[] { 1, 3 } }, { "mazda", new[] { 2, 3 } }, { "mclaren", new[] { 3, 3 } },
            { "mercedes", new[] { 4, 3 } }, { "nissan", new[] { 5, 3 } }, { "pontiac", new[] { 6, 3 } },
            { "porsche", new[] { 0, 4 } }, { "radical", new[] { 1, 4 } }, { "renault", new[] { 2, 4 } },
            { "riley", new[] { 3, 4 } }, { "ruf", new[] { 4, 4 } }, { "scca", new[] { 5, 4 } },
            { "skipbarber", new[] { 6, 4 } }, { "srx", new[] { 0, 5 } }, { "subaru", new[] { 1, 5 } },
            { "toyota", new[] { 2, 5 } }, { "unknown", new[] { 0, 0 } }, { "vw", new[] { 3, 5 } },
            { "williams", new[] { 4, 5 } },
        };

        /// <summary>
        /// Sprite sheet column and row for a car's icon, or false when it has none.
        /// </summary>
        public static bool TryGetSpritePosition(int carId, out int col, out int row)
        {
            col = row = 0;
            string manufacturer;
            if (!CarIdToManufacturer.TryGetValue(carId, out manufacturer)) return false;

            int[] pos;
            if (!SpritePosition.TryGetValue(manufacturer, out pos)) return false;

            col = pos[0];
            row = pos[1];
            return true;
        }

        /// <summary>Padding kept around a logo.</summary>
        private const int TrimPadding = 2;

        private static Rectangle[] _tightRects;

        /// <summary>
        /// Builds a tight Rect around each manufacturer logo, so a wide mark like the
        /// Ford badge is not left with the slack its cell happens to carry.
        /// </summary>
        public static Rectangle GetTightRect(int col, int row)
        {
            var full = new Rectangle(col * SpriteSize, row * SpriteSize, SpriteSize, SpriteSize);

            if (_tightRects == null) _tightRects = ScanTightRects();
            int index = row * SpritesPerRow + col;
            if (index < 0 || index >= _tightRects.Length) return full;

            var tight = _tightRects[index];
            return tight.Width > 0 && tight.Height > 0 ? tight : full;
        }
        private static Rectangle[] ScanTightRects()
        {
            var rects = new Rectangle[SpritesPerRow * SpritesPerColumn];
            try
            {
                string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "car_manufacturer.png");
                if (!File.Exists(path)) return rects;

                using (var bmp = new Bitmap(path))
                {
                    int w = bmp.Width, h = bmp.Height;
                    var data = bmp.LockBits(new Rectangle(0, 0, w, h),
                                            ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                    try
                    {
                        unsafe
                        {
                            byte* basePtr = (byte*)data.Scan0;
                            for (int cellY = 0; cellY < SpritesPerColumn; cellY++)
                            {
                                for (int cellX = 0; cellX < SpritesPerRow; cellX++)
                                {
                                    int minX = SpriteSize, minY = SpriteSize, maxX = -1, maxY = -1;
                                    int baseX = cellX * SpriteSize, baseY = cellY * SpriteSize;

                                    for (int y = 0; y < SpriteSize && baseY + y < h; y++)
                                    {
                                        byte* row = basePtr + (baseY + y) * data.Stride;
                                        for (int x = 0; x < SpriteSize && baseX + x < w; x++)
                                        {
                                            byte a = row[(baseX + x) * 4 + 3];
                                            if (a <= 20) continue;
                                            if (x < minX) minX = x;
                                            if (y < minY) minY = y;
                                            if (x > maxX) maxX = x;
                                            if (y > maxY) maxY = y;
                                        }
                                    }

                                    if (maxX < 0) continue;

                                    int px = Math.Max(0, minX - TrimPadding);
                                    int py = Math.Max(0, minY - TrimPadding);
                                    int pMaxX = Math.Min(SpriteSize - 1, maxX + TrimPadding);
                                    int pMaxY = Math.Min(SpriteSize - 1, maxY + TrimPadding);

                                    rects[cellY * SpritesPerRow + cellX] = new Rectangle(
                                        baseX + px, baseY + py, pMaxX - px + 1, pMaxY - py + 1);
                                }
                            }
                        }
                    }
                    finally { bmp.UnlockBits(data); }
                }
            }
            catch (Exception) { /* fall back to full cells */ }
            return rects;
        }
    }
}
