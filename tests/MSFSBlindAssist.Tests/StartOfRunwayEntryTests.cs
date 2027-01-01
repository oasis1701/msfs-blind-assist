// The runway entries nearer the start than the usual full-length lineup point.
// CYVR 08R, 2026-12-25: cleared via L6, the start of the runway. The scenery calls that piece L and starts 08R
// 286 m further on, so full length went in at L4 and L6 could not be picked.

using MSFSBlindAssist.Database.Models;
using MSFSBlindAssist.Navigation;

namespace MSFSBlindAssist.Tests;

public class StartOfRunwayEntryTests
{
    private const double M = 1.0 / 111132.0;   // equator fixture: metres to degrees

    private static TaxiPath P(double x1, double y1, double x2, double y2, string name, params string[] online) => new()
    {
        StartLat = y1 * M, StartLon = x1 * M, EndLat = y2 * M, EndLon = x2 * M,
        Name = name, Type = "T", StartType = "N", EndType = "N", Width = 75.0, Aliases = online.ToList(),
    };

    // A runway east along y = 0 from x = 0 to 3800. L runs along y = 200, down to the runway at x = 80 (L6 online);
    // L4 joins at x = 320.
    private static TaxiGraph Graph(params string[] onlineAtTheEnd) => TaxiGraph.Build(new List<TaxiPath>
    {
        P(1200, 200, 320, 200, "L"), P(320, 200, 80, 200, "L"),
        P(80, 200, 80, 100, "L", onlineAtTheEnd), P(80, 100, 80, 0, "L", onlineAtTheEnd),
        P(320, 200, 320, 100, "L4"), P(320, 100, 320, 0, "L4"),
    }, new List<ParkingSpot>(), new List<StartPosition>());

    private static List<TaxiGraph.RunwayIntersection> Entries(TaxiGraph g, double lineupAlong)
        => g.GetEntriesBehindLineup(0, 0, 0, 3800 * M, 30, 0, lineupAlong * M);

    private static IReadOnlyList<RunwayEntryItem> List(TaxiGraph g, double lineupAlong)
        => RunwayEntryList.Build(Entries(g, lineupAlong), Array.Empty<(TaxiGraph.RunwayIntersection, string, bool)>(),
            0, 0, 0, 3800 * M, m => $"{Math.Round(m / 10) * 10:F0} metres");

    [Fact]
    public void The_start_of_the_runway_is_offered_by_its_online_name()
    {
        var entry = Assert.Single(Entries(Graph("L6"), 286));
        Assert.Equal(("L", "L6", true), (entry.TaxiwayName, entry.OnlineName, entry.BehindLineup));
        Assert.InRange(entry.AlongMetersFromThreshold, 75, 85);
        Assert.Equal(new[] { "Full length", "L6 (L in this scenery), 3720 metres remaining, start of runway" },
            List(Graph("L6"), 286).Select(i => i.Label));
    }

    [Fact]
    public void With_no_online_name_or_two_it_keeps_the_scenery_name()
    {
        Assert.Equal("L, 3720 metres remaining, start of runway", List(Graph(), 286)[1].Label);
        Assert.Equal("L, 3720 metres remaining, start of runway", List(Graph("L6", "L7"), 286)[1].Label);
    }

    [Theory]
    [InlineData(0)]      // lined up at the start of the pavement
    [InlineData(150)]    // the entry is the full-length entrance itself
    [InlineData(2500)]   // a corrupt start row past midfield
    public void Nothing_is_added_when_full_length_already_goes_in_there(double lineupAlong)
        => Assert.Empty(Entries(Graph("L6"), lineupAlong));

    [Fact]
    public void A_clearance_ending_at_the_start_entry_selects_it()
    {
        var list = List(Graph("L6"), 286);
        Assert.Equal(1, RunwayEntryList.IndexOfClearedStart(list, "L6"));
        Assert.Equal(-1, RunwayEntryList.IndexOfClearedStart(list, "L"));    // "via L" says nothing of its far end
        Assert.Equal(-1, RunwayEntryList.IndexOfClearedStart(list, "L4"));
        Assert.Equal(-1, RunwayEntryList.IndexOfClearedStart(list, null));
        Assert.Equal(1, RunwayEntryList.IndexOfClearedStart(List(Graph(), 286), "L"));   // the scenery's own name
    }
}
