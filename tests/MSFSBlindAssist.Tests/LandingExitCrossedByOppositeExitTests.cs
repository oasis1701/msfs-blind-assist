// LEMG runway 31, taxiway E5, 2026-12-28: E4, the opposite direction's rapid exit, crosses E5 38 m from the
// centreline and clears the corridor in one leg running back towards the threshold. The corridor walk took it, so E5
// vacated with a 130 degree turn back onto E4 (EXG-3).

using MSFSBlindAssist.Database.Models;
using MSFSBlindAssist.Navigation;

namespace MSFSBlindAssist.Tests;

public class LandingExitCrossedByOppositeExitTests
{
    private const double M = 1.0 / 111132.0;   // equator fixture: metres to degrees

    private static Runway Runway09() => new()
    {
        StartLat = 0, StartLon = 0, Heading = 90, Length = 3200 / 0.3048, Width = 148, ThresholdOffset = 0,
    };

    // x along the landing direction, y to the RIGHT (south).
    private static TaxiPath P(double x1, double y1, double x2, double y2, string name) => new()
    {
        StartLat = -y1 * M, StartLon = x1 * M, EndLat = -y2 * M, EndLon = x2 * M, Name = name, Type = "T", Width = 75,
    };

    // E5 leaves right at about 20 degrees and carries on forward; "crossing" meets it 30 m out.
    private static TaxiGraph Graph(double crossingEndX) => TaxiGraph.Build(new List<TaxiPath>
    {
        P(1880, 0, 1935, 20, "E5"), P(1935, 20, 1960, 30, "E5"), P(1960, 30, 1975, 34, "E5"),
        P(1975, 34, 1987, 37, "E5"), P(1987, 37, 2014, 55, "E5"), P(2014, 55, 2061, 90, "E5"),
        P(1960, 30, crossingEndX, 42, "E4"),
    }, new List<ParkingSpot>(), new List<StartPosition>());

    private static (double x, double y) Apron(TaxiGraph g)
    {
        var e = Assert.Single(g.GetLandingExits(Runway09()), x => x.TaxiwayName == "E5");
        var n = g.Nodes[e.ApronNodeId];
        return (n.Longitude / M, -n.Latitude / M);
    }

    [Fact]
    public void The_exit_vacates_along_itself_not_back_along_the_taxiway_crossing_it()
    {
        var (x, y) = Apron(Graph(1945));
        Assert.True(x > 2000, $"E5 must vacate forward along E5, was {x:F0} m along, {y:F0} m right");
    }

    [Fact]
    public void A_crossing_taxiway_that_carries_on_forward_keeps_the_old_answer()
    {
        var (x, y) = Apron(Graph(1990));
        Assert.Equal((1990, 42), (Math.Round(x), Math.Round(y)));
    }

    [Fact]
    public void Without_the_rule_the_fixture_reproduces_the_fault()
    {
        TaxiGraph.LegacyCrossedExitForHarness = true;
        try { Assert.Equal(1945, Math.Round(Apron(Graph(1945)).x)); }
        finally { TaxiGraph.LegacyCrossedExitForHarness = false; }
    }
}
