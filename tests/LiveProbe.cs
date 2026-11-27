using System;
using System.Linq;
using System.Threading;
using RelativePlus.Telemetry;

// Reads the live sim for a few seconds and prints what the telemetry backend derives.
internal static class LiveProbe
{
    private static int Main()
    {
        var sdk = new IrSdk();
        for (int i = 0; i < 50 && !sdk.WaitForData(200); i++) { }
        if (!sdk.IsConnected || string.IsNullOrEmpty(sdk.SessionInfoYaml)) { Console.WriteLine("NOT CONNECTED"); return 1; }

        string yaml = sdk.SessionInfoYaml;
        System.IO.File.WriteAllText("session.yaml", yaml, System.Text.Encoding.UTF8);
        int pIdx; var drivers = SessionInfoParser.ParseDrivers(yaml, out pIdx);
        int sessionNum = sdk.GetInt("SessionNum");
        Console.WriteLine("player={0} drivers={1} sessionNum={2} type={3}", pIdx, drivers.Count, sessionNum, SessionInfoParser.SessionType(yaml, sessionNum));
        Console.WriteLine("non-ascii names: " + string.Join(", ", drivers.Values.Where(d => d.UserName.Any(c => c > 127)).Select(d => d.UserName)));
        Console.WriteLine("replacement chars in yaml: " + yaml.Count(c => c == (char)0xFFFD));
        foreach (var g in drivers.Values.GroupBy(d => d.CarClassId))
            Console.WriteLine("class {0} {1}: estLap={2} cars={3}", g.Key, g.First().CarClassShortName, g.First().CarClassEstLapTime, g.Count());
        var grid = SessionInfoParser.StartingClassPositions(yaml, sessionNum);
        Console.WriteLine("grid entries={0} min={1} max={2}", grid.Count, grid.Count > 0 ? grid.Values.Min() : -1, grid.Count > 0 ? grid.Values.Max() : -1);
        sdk.Dispose();

        var svc = new TelemetryService { RowsEachSide = 4 };
        TelemetrySnapshot last = null; int n = 0;
        svc.SnapshotReady += s => { last = s; n++; };
        svc.Start(); Thread.Sleep(3000); svc.Stop();
        Console.WriteLine("snapshots in 3s={0}", n);
        if (last == null) return 1;
        var cond = last.Conditions;
        Console.WriteLine("conn={0} inSession={1} air={2:0.0} track={3:0.0} wet={4} grip={5} tyre={6} laps={7}", last.Connected, last.InSession, cond.AirTemp, cond.TrackTemp, cond.WetnessText, cond.GripText, cond.TyreLifeText, cond.LapsRemainingText);
        foreach (var r in last.Rows)
            Console.WriteLine("{0,-3} P{1,-2} C{2,-2} cls={3,-5} d={4,7:0.00} lap={5,2} pit={6,-7} last={7} irChg={8} gained={9} {10}",
                r.IsSelf ? ">>" : "", r.Position, r.ClassPosition, r.CarClassId, r.Delta, r.LapDelta, r.Pit, LapFormat.Full(r.LastLap),
                r.HasIRatingChange ? r.IRatingChange.ToString("0") : "-", r.HasPositionsGained ? r.PositionsGained.ToString() : "-", r.UserName);
        return 0;
    }
}
