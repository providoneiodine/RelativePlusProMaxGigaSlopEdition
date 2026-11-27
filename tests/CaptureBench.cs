using System;
using System.Diagnostics;
using RelativePlus.Screen;

/// <summary>
/// Manual check on a real desktop: DXGI and GDI grabs of the same rectangles must agree,
/// and the timings show what each path costs. Not part of run.ps1, since it needs a screen.
/// </summary>
internal static class CaptureBench
{
    private static int Main()
    {
        var dxgi = DxgiCapture.Create();
        Console.WriteLine(dxgi == null ? "DXGI unavailable, GDI only: " + DxgiCapture.LastError : "DXGI ready");
        var vs = System.Windows.Forms.SystemInformation.VirtualScreen;
        Console.WriteLine("virtual screen {0},{1} {2}x{3}", vs.X, vs.Y, vs.Width, vs.Height);

        int fails = 0;
        foreach (var r in new[] { new[] { vs.X + 100, vs.Y + 100, 108, 297 }, new[] { vs.X, vs.Y, vs.Width, vs.Height } })
        {
            int n = r[2] * r[3];
            var a = new int[n]; var b = new int[n];
            ScreenCapture.Fast = null;
            double gdi = Time(() => ScreenCapture.GrabInto(r[0], r[1], r[2], r[3], a));
            ScreenCapture.Fast = dxgi;
            double fast = Time(() => ScreenCapture.GrabInto(r[0], r[1], r[2], r[3], b));
            if (dxgi != null && DxgiCapture.LastError.Length > 0) Console.WriteLine("  DXGI note: " + DxgiCapture.LastError);
            int diff = 0;
            for (int i = 0; i < n; i++) if (a[i] != b[i]) diff++;
            Console.WriteLine("{0}x{1}: GDI {2:0.00} ms, DXGI {3:0.00} ms, differing pixels {4:0.00}%",
                              r[2], r[3], gdi, fast, 100.0 * diff / n);
            // A moving desktop changes a few pixels between the two grabs; more means a bug.
            if (dxgi != null && diff > n / 20) fails++;
        }
        if (dxgi != null) dxgi.Dispose();
        Console.WriteLine(fails == 0 ? "CaptureBench: OK" : "CaptureBench: MISMATCH");
        return fails;
    }

    /// <summary>Median of 15 runs after 3 warm-ups, in milliseconds.</summary>
    private static double Time(Func<bool> f)
    {
        for (int i = 0; i < 3; i++) f();
        var t = new double[15];
        for (int i = 0; i < t.Length; i++)
        {
            var sw = Stopwatch.StartNew();
            if (!f()) return double.NaN;
            t[i] = sw.Elapsed.TotalMilliseconds;
        }
        Array.Sort(t);
        return t[t.Length / 2];
    }
}
