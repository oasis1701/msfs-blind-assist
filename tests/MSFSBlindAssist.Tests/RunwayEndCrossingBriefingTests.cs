// The route briefing keeps the pavement-only reading of a runway passed round its END ([HLD-28]): its hold pass
// is run without end crossings, so neither the holds it briefs nor the exit it prefers change until the briefing
// has been measured with them counted. The live hold pass holds for the same taxiway ([HLD-27]).

using MSFSBlindAssist.Database.Models;
using MSFSBlindAssist.Navigation;
using MSFSBlindAssist.Navigation.Briefing;
using static MSFSBlindAssist.Tests.TaxiBriefingFixture;

namespace MSFSBlindAssist.Tests;

public class RunwayEndCrossingBriefingTests
{
    private static readonly AircraftProfile Md11F = AircraftSizeClass.Resolve("MD1F", "MD-11F", 0);
    private static readonly AircraftProfile B738 = AircraftSizeClass.Resolve("B738", "Boeing 737-800", 189);

    // TEST with runway 18/36 beginning 30 m NORTH of taxiway A, where TEST has it begin 10 m south of it: A now
    // passes the runway's south end on its extended centerline, between the two hold bars at 1150 E and 1250 E.
    private static GraphBundle AirportWhereARoundsTheEndOf36()
    {
        var runways = new List<Runway>
        {
            Runway("09", 0, 0, 3000, 0, 90), Runway("27", 3000, 0, 0, 0, 270),
            Runway("36", 1200, 130, 1200, 1000, 360), Runway("18", 1200, 1000, 1200, 130, 180),
        };
        var starts = new List<StartPosition>
        {
            Start("09", 10, 0, 90), Start("27", 2990, 0, 270), Start("36", 1200, 140, 360), Start("18", 1200, 990, 180),
        };
        var spots = Spots();
        var graph = TaxiGraph.Build(Paths(), spots, starts, runways);
        return new GraphBundle(graph, BriefingTier.Navdata, runways, starts, spots, null, AirportRef());
    }

    [Fact]
    public void The_live_hold_pass_holds_for_it_on_this_airport()
    {
        var graph = AirportWhereARoundsTheEndOf36().Graph;
        var route = new TaxiRouter(graph).FindShortestPath(
            graph.FindNearestNode(Lat(100), Lon(1500))!.NodeId, graph.FindNearestNode(Lat(100), Lon(1000))!.NodeId)!;

        var ev = Assert.Single(RouteRunwayCrossings.InsertRunwayHoldShorts(route, graph.RunwayCenterlines, ""));

        Assert.True(ev.RoundTheEnd);
        Assert.True(ev.Held);
        // …and asked as the briefing asks, the same pass finds nothing on that route.
        Assert.Empty(RouteRunwayCrossings.InsertRunwayHoldShorts(
            route, graph.RunwayCenterlines, "", aircraft: null, holdLineEndCrossings: false));
    }

    [Fact]
    public void The_taxi_out_briefing_does_not_count_it()
    {
        var leg = TaxiBriefingPlanner.PlanTaxiOut(Request(Md11F, airline: "UPS"), AirportWhereARoundsTheEndOf36());

        Assert.Equal(new[] { "A", "E1" }, leg.Taxiways);   // from C 1, west along A past the end of 36
        Assert.Equal(new[] { new HoldShortNote("09", "E1", BeforeEntering: true) }, leg.HoldShorts);
        Assert.Empty(leg.UnheldRunways);
    }

    [Fact]
    public void The_taxi_in_briefing_does_not_count_it()
    {
        var leg = TaxiBriefingPlanner.PlanTaxiIn(Request(B738, airline: "DAL"), AirportWhereARoundsTheEndOf36());

        Assert.Equal("C", leg.Exit!.Exit.TaxiwayName);     // to G 1, west along A past the end of 36
        Assert.Empty(leg.HoldShorts);
        Assert.Empty(leg.UnheldRunways);
    }
}
