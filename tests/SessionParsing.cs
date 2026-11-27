using System;
using System.Collections.Generic;
using RelativePlus.Telemetry;
using RelativePlus.Tests;

// Pins SessionInfoParser, which scans the session YAML by hand rather than through a
// parser. That is the right call for a large string read on a background thread, but it
// means the shape of the document is baked into index arithmetic, and a mis-scan shows up
// as wrong names against the wrong cars rather than as an error.
//
// The fixtures below are trimmed from real session YAML, keeping the indentation and key
// order exactly - those are what the scan actually depends on.
internal static class SessionParsingTests
{
    private const string Yaml =
        "---\n" +
        "WeekendInfo:\n" +
        " TrackName: spa\n" +
        " TrackLength: 7.00 km\n" +
        "DriverInfo:\n" +
        " DriverCarIdx: 2\n" +
        " DriverUserID: 12345\n" +
        " Drivers:\n" +
        " - CarIdx: 0\n" +
        "   UserName: Alice Ahead\n" +
        "   CarNumber: \"41\"\n" +
        "   CarID: 173\n" +
        "   CarClassID: 84\n" +
        "   IRating: 3200\n" +
        "   IsSpectator: 0\n" +
        "   CarIsPaceCar: 0\n" +
        " - CarIdx: 1\n" +
        "   UserName: Bob Behind\n" +
        "   CarNumber: \"7\"\n" +
        "   CarID: 55\n" +
        "   CarClassID: 84\n" +
        "   IRating: 1450\n" +
        "   IsSpectator: 0\n" +
        "   CarIsPaceCar: 0\n" +
        " - CarIdx: 2\n" +
        "   UserName: You Yourself\n" +
        "   CarNumber: \"99\"\n" +
        "   CarID: 111\n" +
        "   CarClassID: 84\n" +
        "   IRating: 2100\n" +
        "   IsSpectator: 0\n" +
        "   CarIsPaceCar: 0\n" +
        " - CarIdx: 3\n" +
        "   UserName: Pace Car\n" +
        "   CarNumber: \"0\"\n" +
        "   CarID: 0\n" +
        "   CarClassID: 11\n" +
        "   IRating: 0\n" +
        "   IsSpectator: 0\n" +
        "   CarIsPaceCar: 1\n" +
        " - CarIdx: 4\n" +
        "   UserName: Sam Spectator\n" +
        "   CarNumber: \"12\"\n" +
        "   CarID: 60\n" +
        "   CarClassID: 84\n" +
        "   IRating: 1800\n" +
        "   IsSpectator: 1\n" +
        "   CarIsPaceCar: 0\n" +
        "SessionInfo:\n" +
        " Sessions:\n" +
        " - SessionNum: 0\n" +
        "   SessionType: Practice\n" +
        "   SessionLaps: unlimited\n" +
        " - SessionNum: 1\n" +
        "   SessionType: Qualify\n" +
        "   SessionLaps: unlimited\n" +
        " - SessionNum: 2\n" +
        "   SessionType: Race\n" +
        "   SessionLaps: 40\n" +
        // QualifyResultsInfo.Results is 0-based in real sim YAML: ClassPosition 0 is pole.
        // The parser must add one, or the pole sitter is rejected as position 0.
        "QualifyResultsInfo:\n" +
        " Results:\n" +
        " - Position: 0\n" +
        "   ClassPosition: 0\n" +
        "   CarIdx: 1\n" +
        " - Position: 1\n" +
        "   ClassPosition: 1\n" +
        "   CarIdx: 2\n" +
        " - Position: 2\n" +
        "   ClassPosition: 2\n" +
        "   CarIdx: 0\n" +
        "CameraInfo:\n" +
        " Groups:\n";

    /// <summary>
    /// Grid position for a car, or -1 when absent. Indexing the dictionary directly
    /// throws on a miss, which aborts the whole run instead of failing one check.
    /// </summary>
    private static int Grid(Dictionary<int, int> grid, int carIdx)
    {
        int pos;
        return grid.TryGetValue(carIdx, out pos) ? pos : -1;
    }

    /// <summary>A driver record, or an empty one, so a miss fails rather than throws.</summary>
    private static DriverEntry Driver(Dictionary<int, DriverEntry> drivers, int carIdx)
    {
        DriverEntry d;
        return drivers.TryGetValue(carIdx, out d) ? d : new DriverEntry();
    }

    private static void Drivers()
    {
        Check.Section("driver records");

        int playerIdx;
        var drivers = SessionInfoParser.ParseDrivers(Yaml, out playerIdx);

        Check.Equal("player car index", playerIdx, 2);
        Check.Equal("every driver parsed", drivers.Count, 5);

        Check.Equal("name", Driver(drivers, 0).UserName, "Alice Ahead");
        Check.Equal("car number keeps its quotes stripped", Driver(drivers, 0).CarNumber, "41");
        Check.Equal("car id", Driver(drivers, 0).CarId, 173);
        Check.Equal("class id", Driver(drivers, 0).CarClassId, 84);
        Check.Equal("irating", Driver(drivers, 0).IRating, 3200);

        // A number with a leading zero is a string in the YAML for a reason - "07" is
        // not 7 - so it must not be parsed as an int and reprinted.
        Check.Equal("single-digit number", Driver(drivers, 1).CarNumber, "7");

        // These two flags decide whether a car is drawn at all.
        Check.Equal("pace car flagged", Driver(drivers, 3).IsPaceCar, true);
        Check.Equal("spectator flagged", Driver(drivers, 4).IsSpectator, true);
        Check.Equal("a real driver is neither", Driver(drivers, 0).IsPaceCar, false);
        Check.Equal("  nor a spectator", Driver(drivers, 0).IsSpectator, false);

        // The scan must stop at the end of DriverInfo. If it ran on into SessionInfo it
        // would find no more " - CarIdx:" records, but a mis-scoped record end would
        // pull fields across the boundary.
        Check.Equal("last driver is unpolluted", Driver(drivers, 4).UserName, "Sam Spectator");
    }

    private static void SessionTypes()
    {
        Check.Section("session types");

        Check.Equal("practice", SessionInfoParser.SessionType(Yaml, 0), "Practice");
        Check.Equal("qualify", SessionInfoParser.SessionType(Yaml, 1), "Qualify");
        Check.Equal("race", SessionInfoParser.SessionType(Yaml, 2), "Race");

        // A session number that is not there must not return a neighbour's type - that
        // would put the overlay in race mode during practice.
        Check.Equal("unknown session", SessionInfoParser.SessionType(Yaml, 9), "");
    }

    private static void StartingGrid()
    {
        Check.Section("starting grid");

        var grid = SessionInfoParser.StartingClassPositions(Yaml, 2);

        Check.Equal("every result read", grid.Count, 3);

        // Converted from 0-based. Getting the base wrong shifts the whole race-story
        // column by a place, in a way that still looks plausible on screen.
        Check.Equal("pole sitter is P1", Grid(grid, 1), 1);
        Check.Equal("second on the grid is P2", Grid(grid, 2), 2);
        Check.Equal("third on the grid is P3", Grid(grid, 0), 3);
    }

    private static void MalformedInput()
    {
        Check.Section("malformed and missing input");

        int playerIdx;

        // The YAML is read off shared memory and can be caught mid-write.
        var empty = SessionInfoParser.ParseDrivers("", out playerIdx);
        Check.Equal("empty yaml gives no drivers", empty.Count, 0);
        Check.Equal("  and no player", playerIdx, -1);

        var nul = SessionInfoParser.ParseDrivers(null, out playerIdx);
        Check.Equal("null yaml gives no drivers", nul.Count, 0);

        var junk = SessionInfoParser.ParseDrivers("not yaml at all\njust text\n", out playerIdx);
        Check.Equal("junk gives no drivers", junk.Count, 0);

        // Truncated mid-record: the fields that arrived should still read, and the rest
        // default rather than throwing. The leading "---" matters - the scan looks for
        // "\nDriverInfo:", so a document starting at that key has no newline before it.
        // Real session YAML always opens with the document marker.
        string cut =
            "---\n" +
            "DriverInfo:\n" +
            " DriverCarIdx: 0\n" +
            " Drivers:\n" +
            " - CarIdx: 0\n" +
            "   UserName: Half Record\n" +
            "   CarNumber: \"5\"\n";
        var truncated = SessionInfoParser.ParseDrivers(cut, out playerIdx);
        Check.Equal("truncated record still parses", truncated.Count, 1);
        Check.Equal("  with the fields it had", Driver(truncated, 0).UserName, "Half Record");
        Check.Equal("  and defaults for the rest", Driver(truncated, 0).IRating, 0);

        Check.Equal("no session block", SessionInfoParser.SessionType("", 0), "");
        Check.Equal("no grid block",
                    SessionInfoParser.StartingClassPositions("", 0).Count, 0);
        Check.Equal("null grid input",
                    SessionInfoParser.StartingClassPositions(null, 0).Count, 0);
    }

    private static void CrlfIsHandled()
    {
        Check.Section("carriage returns");

        // The YAML has arrived with CRLF line endings. A stray \r on the end of a value
        // would show as a box glyph in the name column.
        string crlf = Yaml.Replace("\n", "\r\n");

        int playerIdx;
        var drivers = SessionInfoParser.ParseDrivers(crlf, out playerIdx);

        Check.Equal("drivers still parse", drivers.Count, 5);
        Check.Equal("player still found", playerIdx, 2);
        Check.Equal("name has no trailing return", Driver(drivers, 0).UserName, "Alice Ahead");
        Check.Equal("number has no trailing return", Driver(drivers, 0).CarNumber, "41");
        Check.Equal("irating still reads", Driver(drivers, 0).IRating, 3200);
        Check.Equal("session type has no trailing return",
                    SessionInfoParser.SessionType(crlf, 2), "Race");
    }

    private static void GridFromQualifyPositions()
    {
        Check.Section("grid from the race session (heat-race shape)");

        // Some formats leave QualifyResultsInfo.Results empty and put the grid on the
        // race session as QualifyPositions, 0-based, at a deeper indent.
        string heat =
            "---\n" +
            "SessionInfo:\n" +
            " Sessions:\n" +
            " - SessionNum: 0\n" +
            "   SessionType: Race\n" +
            "   QualifyPositions:\n" +
            "   - Position: 0\n" +
            "     ClassPosition: 0\n" +
            "     CarIdx: 5\n" +
            "   - Position: 1\n" +
            "     ClassPosition: 1\n" +
            "     CarIdx: 3\n" +
            "CameraInfo:\n";

        var grid = SessionInfoParser.StartingClassPositions(heat, 0);
        Check.Equal("both records read", grid.Count, 2);
        Check.Equal("pole sitter is P1", Grid(grid, 5), 1);
        Check.Equal("second is P2", Grid(grid, 3), 2);
    }

    private static int Main()
    {
        Console.WriteLine("SessionInfoParser");

        Drivers();
        SessionTypes();
        StartingGrid();
        MalformedInput();
        CrlfIsHandled();
        GridFromQualifyPositions();

        return Check.Report("SessionParsing");
    }
}
