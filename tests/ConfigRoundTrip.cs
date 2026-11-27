using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using RelativePlus.Configuration;

// Round-trips OverlayConfig through the declarative settings table: every public field
// must survive save -> load unchanged, and the shipped config must still parse to the
// values it is meant to.
internal static class ConfigRoundTrip
{
    static int fails;

    static void Check(bool ok, string what)
    {
        if (!ok) { fails++; Console.WriteLine("  FAIL: " + what); }
    }

    static Dictionary<string, string> Fields(OverlayConfig c)
    {
        var map = new Dictionary<string, string>();
        foreach (var f in typeof(OverlayConfig).GetFields(BindingFlags.Public | BindingFlags.Instance))
            map[f.Name] = Convert.ToString(f.GetValue(c), CultureInfo.InvariantCulture);
        return map;
    }

    static int Main()
    {
        string tmp = Path.Combine(Path.GetTempPath(), "rp_roundtrip.cfg");

        // 1. Defaults survive a save/load cycle untouched.
        var a = new OverlayConfig(tmp);
        var before = Fields(a);
        a.Save();

        var b = new OverlayConfig(tmp);
        b.Load();
        var after = Fields(b);

        foreach (var kv in before)
            Check(after[kv.Key] == kv.Value,
                  string.Format("{0}: {1} -> {2}", kv.Key, kv.Value, after[kv.Key]));

        Check(b.HasGeometry, "geometry round-tripped (all four keys present)");

        // 2. Non-default values survive too, so the table is not just writing defaults.
        var c = new OverlayConfig(tmp);
        c.Left = 17; c.Top = 23; c.Width = 640; c.Height = 480;
        c.FontSize = 19; c.RowsEachSide = 5; c.Opacity = 0.42;
        c.ShowHeader = true; c.ShowMinutes = false; c.DeriveLayout = false;
        c.VisibleRows = 15; c.TitleFrac = 0.137; c.FooterFrac = 0.091;
        c.ShowRaceStory = false; c.ShowIRating = true; c.ShowCarIcon = false;
        c.PitClockRightFrac = 0.913; c.InfoBarHeight = 41;
        var want = Fields(c);
        c.Save();

        var d = new OverlayConfig(tmp);
        d.Load();
        var got = Fields(d);
        foreach (var kv in want)
            Check(got[kv.Key] == kv.Value,
                  string.Format("custom {0}: {1} -> {2}", kv.Key, kv.Value, got[kv.Key]));

        // 3. Obsolete and legacy keys are still accepted.
        File.WriteAllText(tmp,
            "# comment\n\n" +
            "pit_block_left_frac=0.1\n" +
            "pit_block_right_frac=0.9\n" +
            "last_left_frac=0.44\n" +
            "title_strip_frac=0.114\n" +
            "highlight_pitch_ratio=1\n" +
            "first_row_offset=31\n" +
            "font_size=12\n" +
            "not_a_real_key=5\n");
        var e = new OverlayConfig(tmp);
        e.Load();
        Check(Math.Abs(e.FirstRowOffset - 31) < 0.001, "legacy first_row_offset accepted");
        Check(Math.Abs(e.FontSize - 12) < 0.001, "font_size read alongside obsolete keys");
        Check(!e.HasGeometry, "partial file reports no geometry");

        // 4. A file with only some of the rectangle is not a placement.
        File.WriteAllText(tmp, "left=10\ntop=10\nwidth=100\n");
        var f = new OverlayConfig(tmp);
        f.Load();
        Check(!f.HasGeometry, "three of four geometry keys is not a placement");

        File.Delete(tmp);

        Console.WriteLine(fails == 0
            ? "config round-trip OK (" + before.Count + " fields x 2 cases + legacy keys)"
            : fails + " FAILURE(S)");
        return fails == 0 ? 0 : 1;
    }
}
