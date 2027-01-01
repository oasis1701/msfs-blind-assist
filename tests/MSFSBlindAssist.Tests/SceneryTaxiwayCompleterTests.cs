// A made-up airport on the equator, in metres: taxiway A along y = 0, runway 09/27 along y = 600, taxiway K
// up to it in the west with a holding point, and taxiway B at x = 550, which the scenery and the online map
// have and navdata does not.
using System.Reflection;
using MSFSBlindAssist.Database;
using MSFSBlindAssist.Database.Models;
using MSFSBlindAssist.Navigation;
using MSFSBlindAssist.Services.SceneryIndex;
using MSFSBlindAssist.Services;
using MSFSBlindAssist.Services.TaxiAugment;

namespace MSFSBlindAssist.Tests;

public class SceneryTaxiwayCompleterTests
{
    private static readonly Guid Yellow = BglAirportPaintReaderTests.Yellow, Bar = BglAirportPaintReaderTests.Hold, Asphalt = BglAirportPaintReaderTests.Asphalt;
    private static (double Lat, double Lon) At(double x, double y) => (y / 110574.0, x / 111320.0);
    private static double X(double lon) => lon * 111320.0;
    private static double Y(double lat) => lat * 110574.0;

    private static TaxiPath Row(string name, double x1, double y1, double x2, double y2, string startType = "N", string endType = "N")
    {
        var (a, b) = (At(x1, y1), At(x2, y2));
        return new TaxiPath { Type = "T", Name = name, Width = 75, StartLat = a.Lat, StartLon = a.Lon, StartType = startType, EndLat = b.Lat, EndLon = b.Lon, EndType = endType };
    }

    private static List<TaxiPath> Navdata()
    {
        var rows = Enumerable.Range(-10, 20).Select(i => Row("A", i * 100, 0, i * 100 + 100, 0)).ToList();
        rows.AddRange(new[] { Row("K", -800, 0, -800, 250), Row("K", -800, 250, -800, 500, endType: "HS"), Row("K", -800, 500, -800, 600, startType: "HS") });
        return rows;
    }

    private static List<Runway> Runways()
    {
        // one row for each end, as the provider gives them
        var (a, b) = (At(-1200, 600), At(1200, 600));
        return new() { new Runway { RunwayID = "09", Heading = 90, StartLat = a.Lat, StartLon = a.Lon, EndLat = b.Lat, EndLon = b.Lon, Width = 148 },
            new Runway { RunwayID = "27", Heading = 270, StartLat = b.Lat, StartLon = b.Lon, EndLat = a.Lat, EndLon = a.Lon, Width = 148 } };
    }

    /// <summary>The point of the network AT a place, not the nearest one somewhere.</summary>
    private static int NodeAt(TaxiGraph graph, double x, double y)
    {
        double Off(TaxiNode n) => Math.Abs(X(n.Longitude) - x) + Math.Abs(Y(n.Latitude) - y);
        var node = graph.Nodes.Values.MinBy(Off)!;
        Assert.InRange(Off(node), 0, 2);
        return node.NodeId;
    }
    private static TaxiGraph GraphOf(List<TaxiPath> rows) => TaxiGraph.Build(rows, new List<ParkingSpot>(), new List<StartPosition>());

    private static (double X, double Y, double ToX, double ToY) Metres(TaxiPath r) => (X(r.StartLon), Y(r.StartLat), X(r.EndLon), Y(r.EndLat));
    private static double Off((double X, double Y) p, (double X, double Y, double ToX, double ToY) s)
    {
        double dx = s.ToX - s.X, dy = s.ToY - s.Y, t = Math.Clamp(((p.X - s.X) * dx + (p.Y - s.Y) * dy) / Math.Max(1e-9, dx * dx + dy * dy), 0, 1);
        return Math.Sqrt(Math.Pow(s.X + t * dx - p.X, 2) + Math.Pow(s.Y + t * dy - p.Y, 2));
    }
    /// <summary>A point every metre of a row.</summary>
    private static IEnumerable<(double X, double Y)> Along((double X, double Y, double ToX, double ToY) s)
    {
        double length = Math.Sqrt(Math.Pow(s.ToX - s.X, 2) + Math.Pow(s.ToY - s.Y, 2));
        for (double at = 0.5; at < length; at++) yield return (s.X + (s.ToX - s.X) * at / length, s.Y + (s.ToY - s.Y) * at / length);
    }

    private static OnlineTaxiway Online(string name, params (double X, double Y)[] points) => new(name, points.Select(p => At(p.X, p.Y)).ToList());
    private static List<OnlineTaxiway> OnlineMap(params OnlineTaxiway[] more)
        => new List<OnlineTaxiway> { Online("A", (-1000, 0), (550, 0), (1000, 0)), Online("K", (-800, 0), (-800, 600)) }.Concat(more).ToList();
    private static readonly OnlineTaxiway B = Online("B", (550, 0), (550, 600));

    private static PaintedLine Paint(Guid material, params (double X, double Y)[] points) => new(material, points.Select(p => At(p.X, p.Y)).ToList());
    private static readonly PaintedLine PaintOfB = Paint(Yellow, (552, 0), (552, 300), (552, 575));
    private static readonly PaintedLine BarOnB = Paint(Bar, (540, 505), (564, 505));
    private static double HoldY(TaxiCompletion found)
        => Assert.Single(found.Added.SelectMany(r => new[] { (r.StartType, r.StartLat), (r.EndType, r.EndLat) }).Where(e => e.Item1 == "HS").Select(e => Math.Round(Y(e.Item2), 1)).Distinct());

    private static GroundShape Rectangle(double x1, double y1, double x2, double y2)
        => new(Asphalt, new[] { At(x1, y1), At(x2, y1), At(x2, y2), At(x1, y2) }, new ushort[] { 0, 1, 2, 0, 2, 3 });
    private static GroundShape[] PavementOfNavdata => new[] { Rectangle(-1015, -15, 1015, 15), Rectangle(-815, 0, -785, 600), Rectangle(-1200, 577, 1200, 623) };

    private static AirportGround Ground(params PaintedLine[] lines) => new(lines.ToList(), new List<GroundShape>());
    private static readonly (double, double, string)[] NoHolds = Array.Empty<(double, double, string)>();

    private static TaxiCompletion? Complete(IReadOnlyList<OnlineTaxiway> online, AirportGround ground, IReadOnlyList<(double Lat, double Lon, string Kind)>? holds = null, List<TaxiPath>? nav = null)
        => SceneryTaxiwayCompleter.Complete(nav ?? Navdata(), Runways(), online, holds ?? NoHolds, ground);

    [Fact]
    public void A_painted_taxiway_navdata_leaves_out_is_added_on_the_paint_and_joined()
    {
        var nav = Navdata();
        var found = Complete(OnlineMap(B), Ground(PaintOfB), nav: nav)!;

        Assert.All(found.Added, r =>
        {
            Assert.Equal(("B", "T", true, 75.0), (r.Name, r.Type, r.NameFromOnlineSource, r.Width));
            Assert.True(r.TaxiPathId < 0);
            if (Y(r.StartLat) > 5 && Y(r.StartLat) < 570) Assert.Equal(552, X(r.StartLon), 0);      // on the paint, not on the online line at 550
        });
        Assert.InRange(found.AddedMetres, 590, 610);

        var all = found.ApplyTo(nav);
        var joined = all.Where(r => r.Name == "A" && (Near(r.StartLat, r.StartLon, 552, 0) || Near(r.EndLat, r.EndLon, 552, 0))).ToList();
        Assert.Equal(2, joined.Count);                                                                  // A's row 500-600 is now two that meet at B
        Assert.Contains(found.Added, r => Near(r.StartLat, r.StartLon, 552, 0) || Near(r.EndLat, r.EndLon, 552, 0));
        Assert.Equal(nav.Count + 1 + found.Added.Count, all.Count);
        Assert.Equal(nav.Where(r => r.Name == "K").Select(r => (r.EndLat, r.EndType)), all.Where(r => r.Name == "K").Select(r => (r.EndLat, r.EndType)));

        static bool Near(double lat, double lon, double x, double y) => Math.Abs(X(lon) - x) < 1 && Math.Abs(Y(lat) - y) < 1;
    }

    [Fact]
    public void Without_paint_or_pavement_the_online_taxiway_stays_out()      // Singapore's MA: on the map, sand in the scenery
    {
        Assert.Null(Complete(OnlineMap(B), Ground(Paint(Yellow, (-1000, 0), (1000, 0)))));
        Assert.Null(Complete(OnlineMap(B), new AirportGround(new(), PavementOfNavdata.ToList())));
    }

    [Fact]
    public void Pavement_proves_a_taxiway_that_has_no_paint()
    {
        var ground = new AirportGround(new(), PavementOfNavdata.Append(Rectangle(535, 0, 565, 600)).ToList());
        Assert.InRange(Complete(OnlineMap(B), ground)!.AddedMetres, 590, 610);

        // 12 m of pavement does not carry the wheels
        ground = new AirportGround(new(), PavementOfNavdata.Append(Rectangle(544, 0, 556, 600)).ToList());
        Assert.Null(Complete(OnlineMap(B), ground));
    }

    [Fact]
    public void A_material_that_also_lies_on_the_grass_beside_the_runway_proves_nothing()
        => Assert.Null(Complete(OnlineMap(B), new AirportGround(new(), new() { Rectangle(-1500, -500, 1500, 1500) })));

    [Fact]
    public void Taxiways_navdata_has_are_left_alone()
        => Assert.Null(Complete(OnlineMap(), Ground(Paint(Yellow, (-1000, 0), (1000, 0)), Paint(Yellow, (-800, 0), (-800, 575)))));

    [Fact]
    public void A_taxiway_the_online_map_calls_closed_stays_out()
        => Assert.Null(Complete(OnlineMap(B with { Name = "B (CLOSED)" }), Ground(PaintOfB)));

    [Fact]
    public void A_painted_part_that_reaches_no_navdata_stays_out()
        => Assert.Null(Complete(OnlineMap(Online("Z", (200, -900), (900, -900))), Ground(Paint(Yellow, (200, -900), (900, -900)))));

    [Fact]
    public void A_holding_point_needs_a_painted_line_across_the_taxiway()
    {
        var hold = At(548, 500);
        var online = new[] { (hold.Lat, hold.Lon, "runway") };
        var with = Complete(OnlineMap(B), Ground(PaintOfB, BarOnB), online)!;
        Assert.Equal(1, with.AddedHolds);
        Assert.Equal(505, HoldY(with));                                                                 // where it is painted, not at 500
        Assert.Equal(0, Complete(OnlineMap(B), Ground(PaintOfB), online)!.AddedHolds);
        Assert.Equal(0, Complete(OnlineMap(B), Ground(PaintOfB, BarOnB))!.AddedHolds);
    }

    [Fact]
    public void Each_side_of_a_runway_and_each_entry_gets_its_own_holding_point()
    {
        (double, double, string)[] Holds(params (double X, double Y)[] at) => at.Select(p => At(p.X, p.Y)).Select(p => (p.Lat, p.Lon, "runway")).ToArray();
        PaintedLine Line(double x, double y) => Paint(Bar, (x - 12, y), (x + 12, y));

        // one taxiway across the runway: a line before it from either side, 100 m apart
        var across = Online("B", (550, 0), (550, 1000));
        Assert.Equal(2, Complete(OnlineMap(across), Ground(Paint(Yellow, (550, 0), (550, 1000)), Line(550, 550), Line(550, 650)), Holds((550, 550), (550, 650)))!.AddedHolds);

        // two entries without a name, 130 m apart
        var online = OnlineMap(Online("", (550, 0), (550, 600)), Online("", (420, 0), (420, 600)));
        var paint = new[] { Paint(Yellow, (550, 0), (550, 600)), Paint(Yellow, (420, 0), (420, 600)) };
        Assert.Equal(2, Complete(online, Ground(paint.Concat(new[] { Line(550, 505), Line(420, 505) }).ToArray()), Holds((550, 505), (420, 505)))!.AddedHolds);

        // two lines on the way to one entry: the one nearest the runway
        var one = Complete(OnlineMap(B), Ground(PaintOfB, BarOnB, Line(552, 450)), Holds((550, 505), (550, 450)))!;
        Assert.Equal(1, one.AddedHolds);
        Assert.Equal(505, HoldY(one));
    }

    [Fact]
    public void An_entry_that_curves_onto_the_runway_reaches_its_centreline()       // WSSS MY5: it stopped at the runway's edge, 27 m short
    {
        var curve = new (double, double)[] { (550, 0), (550, 400), (580, 500), (650, 560), (740, 588), (840, 599), (900, 600), (1000, 600) };
        var found = Complete(OnlineMap(Online("B", curve)), Ground(Paint(Yellow, curve)))!;
        var ends = found.Added.SelectMany(r => new[] { (X: X(r.StartLon), Y: Y(r.StartLat)), (X: X(r.EndLon), Y: Y(r.EndLat)) }).ToList();
        Assert.InRange(ends.Max(e => e.Y), 595, 601);
        Assert.InRange(ends.Max(e => e.X), 800, 900);                               // … and does not go on along it

        // The one opposite turns off the same way: across, not to the end of the curve and back.
        var beyond = new (double, double)[] { (560, 600), (660, 601), (760, 612), (850, 640), (920, 700), (950, 800), (950, 1000) };
        var nav = Navdata();
        var all = Complete(OnlineMap(Online("B", curve), Online("C", beyond)), Ground(Paint(Yellow, curve), Paint(Yellow, beyond)), nav: nav)!.ApplyTo(nav);
        var graph = GraphOf(all);
        var route = new TaxiRouter(graph).FindShortestPath(NodeAt(graph, 550, 0), NodeAt(graph, 950, 1000))!;
        for (int i = 1; i < route.Segments.Count; i++)
            Assert.InRange(Math.Abs(((route.Segments[i].BearingDegrees - route.Segments[i - 1].BearingDegrees) % 360 + 540) % 360 - 180), 0, 80);
    }

    [Fact]
    public void Two_painted_taxiways_meet_where_their_lines_do()                    // WSSS J12 at J11: a step to the side at the junction
    {
        var d = Online("D", (550, 300), (800, 300), (800, 0));
        var found = Complete(OnlineMap(Online("B", (550, 0), (550, 300), (550, 600)), d), Ground(PaintOfB, Paint(Yellow, (552, 304), (800, 304), (800, 0))))!;
        var onD = found.Added.Where(r => r.Name == "D").SelectMany(r => new[] { (X: X(r.StartLon), Y: Y(r.StartLat)), (X: X(r.EndLon), Y: Y(r.EndLat)) }).Where(p => p.X < 780).ToList();
        Assert.NotEmpty(onD);
        Assert.All(onD, p => Assert.InRange(p.Y, 303.4, 304.6));
        Assert.All(found.Added.Where(r => r.Name == "B"), r => { if (Y(r.StartLat) > 5) Assert.InRange(X(r.StartLon), 551.4, 552.6); });
    }

    [Fact]
    public void A_piece_two_taxiways_share_is_there_once_and_called_after_the_longer_one()    // WSSS: "via A, A10, A, A11"
    {
        // the bend C runs its last 40 m on B's own paint
        var c = Online("C", (700, 0), (700, 200), (600, 240), (560, 250), (551, 260), (550, 300));
        var b = Online("B", (550, 0), (550, 300), (550, 600));
        var ground = Ground(PaintOfB, Paint(Yellow, (700, 0), (700, 200), (600, 240), (560, 250), (552, 260)));
        foreach (var map in new[] { OnlineMap(c, b), OnlineMap(b, c) })
        {
            var found = Complete(map, ground)!;
            var rows = found.Added.Select(Metres).ToList();
            int twice = rows.Sum(r => Along(r).Count(p => rows.Any(other => other != r && Off(p, other) < 0.6)));
            Assert.InRange(twice, 0, 15);                  // only where the two come together
            Assert.Contains(found.Added, r => r.Name == "C");
            Assert.All(found.Added.Where(r => Math.Min(Y(r.StartLat), Y(r.EndLat)) > 268 && Math.Max(X(r.StartLon), X(r.EndLon)) < 553), r => Assert.Equal("B", r.Name));
        }
    }

    [Fact]
    public void A_taxiway_never_goes_a_few_metres_back_and_on_again()                // FAOR, WSSS: where the online map draws two bends as one line
    {
        for (int i = 0; i < 8; i++)
        {
            var line = new (double, double)[] { (550, 0), (550, 300 + i), (551, 298), (580, 270), (700, 240), (700, 0) };
            var found = Complete(OnlineMap(Online("D", line)), Ground(Paint(Yellow, line)))!;
            var ways = found.Added.SelectMany(r => new[] { (r.StartLat, r.StartLon, ToLat: r.EndLat, ToLon: r.EndLon), (StartLat: r.EndLat, StartLon: r.EndLon, ToLat: r.StartLat, ToLon: r.StartLon) }).ToList();
            foreach (var a in ways)
                foreach (var b in ways.Where(w => Math.Abs(X(w.StartLon) - X(a.ToLon)) + Math.Abs(Y(w.StartLat) - Y(a.ToLat)) < 0.1
                                                  && Math.Abs(X(w.ToLon) - X(a.StartLon)) + Math.Abs(Y(w.ToLat) - Y(a.StartLat)) > 0.1))
                {
                    double turn = Math.Abs(((Math.Atan2(Y(b.ToLat) - Y(b.StartLat), X(b.ToLon) - X(b.StartLon)) - Math.Atan2(Y(a.ToLat) - Y(a.StartLat), X(a.ToLon) - X(a.StartLon))) * 180 / Math.PI + 540) % 360 - 180);
                    Assert.True(turn < 140, $"{i}: turns {turn:F0} degrees at {X(a.ToLon):F1}, {Y(a.ToLat):F1}");
                }
        }
    }

    [Fact]
    public void Two_taxiways_leaving_one_navdata_point_close_together_both_stay_on_their_paint()     // SKBO, KMEM, VIDP: a chord 8 m off the paint
    {
        var one = new (double, double)[] { (200, 0), (212, 56), (260, 125), (262, 300), (600, 310) };
        var two = new (double, double)[] { (200, 0), (188, 56), (140, 125), (138, 300), (-200, 310) };
        var found = Complete(OnlineMap(Online("E", one), Online("F", two)), Ground(Paint(Yellow, one), Paint(Yellow, two)))!;
        var rows = found.Added.Select(Metres).ToList();
        foreach (var line in new[] { one, two })
            foreach (var p in line.Zip(line.Skip(1), (a, b) => Along((a.Item1, a.Item2, b.Item1, b.Item2))).SelectMany(p => p))
                Assert.InRange(rows.Min(r => Off(p, r)), 0, 1);
    }

    [Fact]
    public void Paint_of_another_line_beside_a_taxiway_does_not_make_it_step_aside()        // two square corners 6 m apart
    {
        var found = Complete(OnlineMap(B), Ground(Paint(Yellow, (552, 0), (552, 190)), Paint(Yellow, (546, 191), (546, 230)), Paint(Yellow, (552, 231), (552, 575))))!;
        var steepest = found.Added.Select(Metres).Where(r => Math.Max(r.Y, r.ToY) is > 100 and < 400).Max(r => Math.Atan2(Math.Abs(r.ToX - r.X), Math.Abs(r.ToY - r.Y)) * 180 / Math.PI);
        Assert.InRange(steepest, 1, 35);                    // 50 as painted
    }

    [Fact]
    public void Two_rapid_exits_lead_across_the_runway_only_for_a_part_that_hangs_on_nothing()      // WSSS A7: it became an exit to both sides
    {
        var near = new (double, double)[] { (0, 0), (100, 300), (650, 600) };
        var far = new (double, double)[] { (670, 600), (1220, 900), (1300, 1200) };
        var ground = Ground(Paint(Yellow, near), Paint(Yellow, far));
        var map = OnlineMap(Online("E", near), Online("F", far));

        var alone = Navdata();
        var graph = GraphOf(Complete(map, ground, nav: alone)!.ApplyTo(alone));
        Assert.NotNull(new TaxiRouter(graph).FindShortestPath(NodeAt(graph, 0, 0), NodeAt(graph, 1300, 1200)));

        var known = Navdata().Append(Row("T", 1200, 1200, 1600, 1200)).ToList();
        graph = GraphOf(Complete(map, ground, nav: known)!.ApplyTo(known));
        Assert.Null(new TaxiRouter(graph).FindShortestPath(NodeAt(graph, 0, 0), NodeAt(graph, 1300, 1200)));
    }

    [Fact]
    public void The_paint_at_navdatas_own_holding_points_tells_a_holding_point_without_the_online_map()
    {
        var nav = Navdata();
        var lines = new List<PaintedLine> { PaintOfB, BarOnB, Paint(Bar, (-812, 500), (-788, 500)), Paint(Yellow, (540, 540), (564, 540)) };
        foreach (double x in new[] { -600.0, -400, -200 })
        {
            nav.AddRange(new[] { Row("L", x, 0, x, 500, endType: "HS"), Row("L", x, 500, x, 600, startType: "HS") });
            lines.Add(Paint(Bar, (x - 12, 500), (x + 12, 500)));
        }
        var found = Complete(OnlineMap(B), Ground(lines.ToArray()), nav: nav)!;
        Assert.Equal(1, found.AddedHolds);
        Assert.Equal(505, HoldY(found));                    // not the yellow line at 540, which is nearer the runway
    }

    [Fact]      // ORBI, LIRA and OERS have not one holding point in navdata
    public void Navdatas_own_taxiway_gets_the_holding_point_it_lacks_where_paint_and_online_map_agree()
    {
        var nav = Navdata();
        nav.Add(Row("M", 700, 0, 700, 600));
        var ground = Ground(Paint(Bar, (688, 505), (712, 505)));
        (double, double, string)[] Online(string kind) { var h = At(702, 500); return new[] { (h.Lat, h.Lon, kind) }; }

        var found = Complete(OnlineMap(), ground, Online("runway"), nav)!;
        Assert.Empty(found.Added);
        Assert.Equal(1, found.AddedHolds);
        var all = found.ApplyTo(nav);
        Assert.Equal(nav.Count + 1, all.Count);
        Assert.Equal(new[] { ("N", 0.0, "HS", 505.0), ("HS", 505.0, "N", 600.0) },
            all.Where(r => r.Name == "M").Select(r => (r.StartType, Math.Round(Y(r.StartLat), 1), r.EndType, Math.Round(Y(r.EndLat), 1))));
        var node = Assert.Single(TaxiGraph.Build(all, new List<ParkingSpot>(), new List<StartPosition>()).Nodes.Values, n => Math.Abs(X(n.Longitude) - 700) < 1 && Math.Abs(Y(n.Latitude) - 505) < 1);
        Assert.Equal(TaxiNodeType.HoldShort, node.Type);

        // a second line across the next row, 11 m from the same online position, is not a second holding point
        var rows = Navdata();
        rows.AddRange(new[] { Row("M", 700, 0, 700, 500), Row("M", 700, 500, 700, 600) });
        Assert.Equal(1, Complete(OnlineMap(), Ground(Paint(Bar, (688, 505), (712, 505)), Paint(Bar, (688, 489), (712, 489))), Online("runway"), rows)!.AddedHolds);

        Assert.Equal("IHS", Complete(OnlineMap(), ground, Online("ILS"), nav)!.ApplyTo(nav).Last(r => r.Name == "M").StartType);
        Assert.Null(Complete(OnlineMap(), ground, Online("intermediate"), nav));
        Assert.Null(Complete(OnlineMap(), ground, nav: nav));                                                               // painted only
        Assert.Null(Complete(OnlineMap(), Ground(Paint(Yellow, (700, 0), (700, 575))), Online("runway"), nav));             // online only
        nav.AddRange(new[] { Row("N", 550, 0, 550, 505, endType: "HS"), Row("N", 550, 505, 550, 600, startType: "HS") });
        Assert.Null(Complete(OnlineMap(), ground, Online("runway"), nav));                                                  // navdata has one 150 m away
    }

    [Fact]
    public void Of_several_painted_lines_the_holding_point_is_the_one_farthest_from_the_runway()
    {
        var nav = Navdata();
        nav.Add(Row("M", 700, 0, 700, 600));
        TaxiCompletion? With(double onlineY, params double[] lines)
        {
            var h = At(702, onlineY);
            return Complete(OnlineMap(), Ground(lines.Select(y => Paint(Bar, (688, y), (712, y))).ToArray()), new[] { (h.Lat, h.Lon, "runway") }, nav);
        }
        double Hold(TaxiCompletion found) => Y(Assert.Single(found.ApplyTo(nav), r => r.Name == "M" && r.EndType == "HS").EndLat);

        Assert.Equal(505, Hold(With(512, 505, 515)!), 0);           // 515 is nearer the online position, and past the bar
        Assert.Equal(555, Hold(With(561, 555, 566)!), 0);
        Assert.Null(With(561, 566));                                // 34 m from the centreline of a runway 45 m wide: beside it, not before it

        // LIRA: a line of another paint 10 m before each bar and 8 m after it; at the third hold it is nearer the online position
        nav = Navdata();
        var (lines, holds) = (new List<PaintedLine>(), new List<(double, double, string)>());
        foreach (var (x, bar) in new[] { (300.0, 500.0), (500, 500), (700, 506) })
        {
            nav.Add(Row("M", x, 0, x, 600));
            foreach (double y in new[] { bar - 10, bar + 8 }) lines.Add(Paint(Yellow, (x - 12, y), (x + 12, y)));
            lines.Add(Paint(Bar, (x - 12, bar), (x + 12, bar)));
            var h = At(x, 501);
            holds.Add((h.Lat, h.Lon, "runway"));
        }
        Assert.Equal(new[] { 500.0, 500, 506 }, Complete(OnlineMap(), Ground(lines.ToArray()), holds, nav)!.ApplyTo(nav).Where(r => r.Name == "M" && r.EndType == "HS").Select(r => Math.Round(Y(r.EndLat))));
    }

    [Fact]
    public void A_taxiway_beyond_the_runway_hangs_on_the_one_opposite()
    {
        var beyond = Online("C", (560, 600), (560, 1000));
        var found = Complete(OnlineMap(B, beyond), Ground(PaintOfB, Paint(Yellow, (560, 625), (560, 1000))))!;
        Assert.Contains(found.Added, r => r.Name == "C");
        // alone it reaches nothing
        Assert.Null(Complete(OnlineMap(beyond), Ground(Paint(Yellow, (560, 625), (560, 1000)))));
    }

    [Fact]
    public void Entries_that_meet_in_one_point_on_the_runway_lead_on_to_the_one_opposite()    // WSSS A1 and A2 at MY1: a route to 20L went 13.6 km round
    {
        var one = new (double, double)[] { (550, 0), (550, 600) };
        var two = new (double, double)[] { (400, 0), (400, 480), (520, 590), (550, 600) };
        var opposite = new (double, double)[] { (597, 599), (586, 604), (577, 609), (564, 625), (557, 642), (555, 660), (555, 1000) };
        var nav = Navdata();
        var all = Complete(OnlineMap(Online("B", one), Online("C", two), Online("D", opposite)),
            Ground(Paint(Yellow, one), Paint(Yellow, two), Paint(Yellow, opposite)), nav: nav)!.ApplyTo(nav);
        var graph = GraphOf(all);
        foreach (var (x, y, metres) in new[] { (597.0, 599.0, 670.0), (555, 1000, 1030) })      // down the runway to the end of D, and across to its far end
        {
            var route = new TaxiRouter(graph).FindShortestPath(NodeAt(graph, 550, 0), NodeAt(graph, x, y))!;
            Assert.InRange(route.Segments.Sum(s => s.DistanceMeters), 0, metres);
            for (int i = 1; i < route.Segments.Count; i++)
                Assert.InRange(Math.Abs(((route.Segments[i].BearingDegrees - route.Segments[i - 1].BearingDegrees) % 360 + 540) % 360 - 180), 0, 100);
        }
    }

    [Fact]
    public void A_line_on_the_runway_between_two_known_exits_adds_nothing()      // MMMX B1 to B2: it moved an exit to the other side of the runway
    {
        var nav = Navdata();
        nav.AddRange(new[] { Row("M", 300, 0, 300, 585), Row("N", 340, 0, 340, 400), Row("N", 340, 400, 340, 800) });
        Assert.Null(Complete(OnlineMap(Online("M", (300, 0), (300, 585), (320, 600))), Ground(Paint(Yellow, (300, 0), (300, 585), (320, 600))), nav: nav));
    }

    [Fact]
    public void A_taxiway_navdata_has_12_metres_off_its_paint_is_not_added_again()        // VIDP K5: a second K5 beside the first, and a hook to reach it
    {
        var line = new (double, double)[] { (707, 0), (707, 600) };
        double From(string name) => Complete(OnlineMap(Online("M", line)), Ground(Paint(Yellow, (712, 0), (712, 585))), nav: Navdata().Append(Row(name, 700, 0, 700, 300)).ToList())!
            .Added.Min(r => Math.Min(Y(r.StartLat), Y(r.EndLat)));
        Assert.InRange(From("M"), 280, 320);                // only what navdata's M lacks, from its end on to the runway
        Assert.InRange(From("N"), -1, 1);                   // another taxiway beside it is one of its own
    }

    [Fact]
    public void A_taxiway_that_ends_at_one_navdata_has_12_metres_off_its_paint_still_joins_it()      // OMDW W20 at V
    {
        var v = new (double, double)[] { (300, 312), (550, 312), (800, 312) };
        var w = new (double, double)[] { (550, 0), (550, 312) };
        var found = Complete(OnlineMap(Online("V", v), Online("W20", w)), Ground(Paint(Yellow, v), Paint(Yellow, w)), nav: Navdata().Append(Row("V", 300, 325, 800, 325)).ToList())!;
        Assert.All(found.Added, r => Assert.Equal("W20", r.Name));
        Assert.Equal(325, found.Added.Max(r => Math.Max(Y(r.StartLat), Y(r.EndLat))), 0);
    }

    // ── Painted crosses ─────────────────────────────────────────────────────

    /// <summary>An X as sceneries draw it: arms of <paramref name="arm"/> metres, 12 corners, turned by any angle.</summary>
    private static GroundShape Cross(double x, double y, double arm = 5, double turn = 0.4)
    {
        const double half = 1.2;
        var corners = new List<(double Lat, double Lon)>();
        for (int k = 0; k < 4; k++)
            foreach (var (along, side) in new[] { (half, -half), (arm, -half), (arm, half) })
            {
                double a = turn + k * Math.PI / 2;
                corners.Add(At(x + along * Math.Cos(a) - side * Math.Sin(a), y + along * Math.Sin(a) + side * Math.Cos(a)));
            }
        return new GroundShape(new Guid("00000000-0000-0000-0000-0000000000cc"), corners, new ushort[] { 0, 1, 2 });
    }

    [Fact]
    public void A_cross_painted_on_an_added_taxiway_marks_that_stretch_closed()         // WSSS A2, before runway 20L
    {
        var ground = new AirportGround(new() { PaintOfB, BarOnB }, new() { Cross(553, 540), Cross(700, 300), Rectangle(548, 200, 556, 208) });
        var hold = At(548, 500);
        var found = Complete(OnlineMap(B), ground, new[] { (hold.Lat, hold.Lon, "runway") })!;

        var closed = Assert.Single(found.Added, r => r.MarkedClosed);                                       // only the piece it lies on, beyond the holding point
        Assert.InRange(540, Math.Min(Y(closed.StartLat), Y(closed.EndLat)), Math.Max(Y(closed.StartLat), Y(closed.EndLat)));
        Assert.True(Math.Min(Y(closed.StartLat), Y(closed.EndLat)) > 500);
        Assert.Contains(found.ApplyTo(Navdata()), r => r.MarkedClosed);
        Assert.DoesNotContain(Complete(OnlineMap(B), Ground(PaintOfB))!.Added, r => r.MarkedClosed);
    }

    [Fact]
    public void Only_the_outline_of_a_cross_is_a_cross()
    {
        Assert.NotNull(PaintedCross.CentreOf(Cross(0, 0)));
        Assert.NotNull(PaintedCross.CentreOf(Cross(0, 0, arm: 20, turn: 1.1)));                              // EGLL's are up to 38 m wide
        Assert.Null(PaintedCross.CentreOf(Rectangle(0, 0, 10, 10)));
        Assert.Null(PaintedCross.CentreOf(Cross(0, 0, arm: 60)));                                           // a crossing of two roads
        var ring = Enumerable.Range(0, 12).Select(i => At(5 * Math.Cos(i * Math.PI / 6), 5 * Math.Sin(i * Math.PI / 6))).ToList();
        Assert.Null(PaintedCross.CentreOf(new GroundShape(Asphalt, ring, new ushort[] { 0, 1, 2 })));
        Assert.NotNull(PaintedCross.CentreOf(Cross(0, 0) with { Corners = Cross(0, 0).Corners.Append(Cross(0, 0).Corners[0]).ToList() }));   // drawn closed
    }

    [Fact]
    public void A_route_goes_round_a_closed_taxiway_and_says_so_where_there_is_no_other_way()
    {
        // From (0, 0) to (300, 0): straight along X, closed in the middle, or 600 m round by Y.
        var rows = new List<TaxiPath> { Row("X", 0, 0, 100, 0), Row("X", 100, 0, 200, 0), Row("X", 200, 0, 300, 0) };
        rows[1].MarkedClosed = true;
        var round = new[] { Row("Y", 0, 0, 0, 150), Row("Y", 0, 150, 300, 150), Row("Y", 300, 150, 300, 0) };

        var with = Route(rows.Concat(round).ToList());
        Assert.All(with.Segments, s => Assert.Equal("Y", s.TaxiwayName));
        Assert.Equal("", RouteTaxiwaySequence.ClosedClause(with));

        var without = Route(rows);
        Assert.Equal(300, without.TotalDistanceMeters, 0);                                                // the distance spoken stays the real one
        Assert.Equal("Warning: taxiway X is marked closed by a painted cross.", RouteTaxiwaySequence.ClosedClause(without));
        without.ClosedBeyondHold = new() { "x", "B", "" };                                                 // the cross between the hold and the runway
        Assert.Equal("Warning: taxiways X, B are marked closed by painted crosses.", RouteTaxiwaySequence.ClosedClause(without));
        Assert.Equal("Warning: an unnamed taxiway is marked closed by a painted cross.",
            RouteTaxiwaySequence.ClosedClause(new TaxiRoute { ClosedBeyondHold = new() { "" } }));

        static TaxiRoute Route(List<TaxiPath> paths)
        {
            var graph = TaxiGraph.Build(paths, new List<ParkingSpot>(), new List<StartPosition>());
            int NodeAt(double x) => graph.Nodes.Values.OrderBy(n => Math.Abs(X(n.Longitude) - x) + Math.Abs(Y(n.Latitude))).First().NodeId;
            return new TaxiRouter(graph).FindShortestPath(NodeAt(0), NodeAt(300))!;
        }
    }

    [Fact]
    public void One_cross_marks_one_piece_however_many_touch_there()
    {
        var side = Online("", (550, 540), (900, 540), (900, 0));                                            // meets B 2 m from the cross
        var found = Complete(OnlineMap(Online("B", (550, 0), (550, 540), (550, 600)), side),
            new AirportGround(new() { PaintOfB, Paint(Yellow, (552, 540), (900, 540), (900, 0)) }, new() { Cross(553, 542) }))!;
        Assert.Equal("B", Assert.Single(found.Added, r => r.MarkedClosed).Name);
    }

    [Fact]
    public void A_cross_on_a_navdata_taxiway_marks_nothing_that_was_added_beside_it()
    {
        TaxiCompletion With(double x, double y) => Complete(OnlineMap(B), new AirportGround(new() { PaintOfB }, new() { Cross(x, y) }))!;
        Assert.DoesNotContain(With(557, 1).Added, r => r.MarkedClosed);                                     // on A, 5 m from where B begins
        Assert.Contains(With(552, 7).Added, r => r.MarkedClosed);
    }

    [Fact]
    public void A_closed_stretch_costs_the_same_with_one_cross_or_with_one_at_each_end()
    {
        // From (0, 0) to (400, 0): along X with a cross at either end, or 600 m farther by Y with one cross.
        var rows = new List<TaxiPath> { Row("X", 0, 0, 100, 0), Row("X", 100, 0, 200, 0), Row("X", 200, 0, 300, 0), Row("X", 300, 0, 400, 0),
            Row("Y", 0, 0, 0, 300), Row("Y", 0, 300, 400, 300), Row("Y", 400, 300, 400, 0) };
        foreach (int closed in new[] { 0, 3, 5 }) rows[closed].MarkedClosed = true;
        var graph = TaxiGraph.Build(rows, new List<ParkingSpot>(), new List<StartPosition>());
        int NodeAt(double x) => graph.Nodes.Values.OrderBy(n => Math.Abs(X(n.Longitude) - x) + Math.Abs(Y(n.Latitude))).First().NodeId;
        Assert.All(new TaxiRouter(graph).FindShortestPath(NodeAt(0), NodeAt(400))!.Segments, s => Assert.Equal("X", s.TaxiwayName));
    }

    [Fact]
    public void A_point_put_on_a_closed_piece_leaves_both_halves_closed()
    {
        var row = Row("X", 0, 0, 200, 0);
        row.MarkedClosed = true;
        var graph = TaxiGraph.Build(new List<TaxiPath> { row }, new List<ParkingSpot>(), new List<StartPosition>());
        var at = At(90, 1);
        Assert.NotNull(graph.InsertHoldingPointNodeOnEdge(at.Lat, at.Lon, 5));
        var edges = graph.Adjacency.Values.SelectMany(e => e).ToList();
        Assert.Equal(4, edges.Count);
        Assert.All(edges, e => Assert.True(e.MarkedClosed));
    }

    [Fact]
    public void An_exit_whose_taxiway_is_marked_closed_says_so_at_the_end()
    {
        var exit = new LandingExit { TaxiwayName = "A7", DistanceFromThresholdFeet = 5000, ExitType = "High-speed", ExitSide = "Right" };
        Assert.DoesNotContain("closed", exit.ToString());
        exit.MarkedClosed = true;
        Assert.EndsWith("(marked closed)", exit.ToString());
        exit.RequiresTurnBack = true;
        Assert.EndsWith("(sharp turn back) (marked closed)", exit.ToString());
    }

    [Fact]
    public void An_exit_is_marked_by_the_cross_on_its_own_taxiway_near_the_runway()
    {
        // Runway along y = 600; exits B at x = 550 and D at x = 0, the cross on B 60 m from the centreline.
        var rows = Navdata();
        rows.AddRange(new[] { Row("B", 500, 0, 550, 300), Row("B", 550, 300, 550, 540), Row("B", 550, 540, 550, 600), Row("D", 0, 0, 0, 600) });
        rows[^2].MarkedClosed = true;
        var graph = TaxiGraph.Build(rows, new List<ParkingSpot>(), new List<StartPosition>());
        int NodeAt(double x, double y) => graph.Nodes.Values.OrderBy(n => Math.Abs(X(n.Longitude) - x) + Math.Abs(Y(n.Latitude) - y)).First().NodeId;
        LandingExit Exit(string name, double x) => new() { TaxiwayName = name, NodeId = NodeAt(x, 600), ApronNodeId = NodeAt(x, 300) };

        Assert.True(LandingExitVacateScreen.IsMarkedClosed(graph, Exit("B", 550), Runways()[0], NodeAt(550, 300)));
        Assert.False(LandingExitVacateScreen.IsMarkedClosed(graph, Exit("D", 0), Runways()[0], NodeAt(0, 0)));
    }

    [Fact]
    public void An_added_exit_never_takes_the_place_of_navdatas_own_to_the_other_side()      // KMSY 11: G8 to the left at 2,514 m went to the one added on the right at 2,351 m
    {
        List<TaxiPath> With(bool fromScenery)
        {
            var rows = new List<TaxiPath> { Row("A", -1000, 0, 500, 0), Row("A", 500, 0, 1000, 0), Row("G", 500, 0, 500, 540), Row("G", 500, 540, 500, 600),
                Row("G", 400, 600, 400, 660), Row("G", 400, 660, 400, 900), Row("C", 400, 900, 900, 900) };
            rows[4].FromScenery = rows[5].FromScenery = fromScenery;
            return rows;
        }
        var runway = Runways()[0];
        runway.Length = 2400 / 0.3048;
        List<(double, string)> Exits(bool fromScenery) => TaxiGraph.Build(With(fromScenery), new List<ParkingSpot>(), new List<StartPosition>())
            .GetLandingExits(runway).Where(e => e.TaxiwayName == "G").Select(e => (Math.Round(X(e.Longitude)), e.ExitSide)).ToList();

        Assert.Equal(new[] { (400.0, "Left"), (500.0, "Right") }, Exits(fromScenery: true));
        Assert.Equal(new[] { (400.0, "Left") }, Exits(fromScenery: false));                                  // one exit per name, as it is for navdata's own
    }

    [Theory]
    [InlineData(490, 0, 0)]                // KMSY 29: G6 to the left at 1,394 m, the added one to the right at 1,392 m: within the 50 ft window
    [InlineData(400, 1, 0)]                // rapid exits, of which a name keeps one
    [InlineData(400, 0, 1)]                // the runway has holding points of its own, and only the added G has one
    public void Nor_in_any_other_pass_that_keeps_one_exit_of_a_name(double addedAt, int rapid, int hold)
    {
        double run = rapid * 140;
        var rows = new List<TaxiPath> { Row("A", -1000, 0, 500 + run, 0), Row("A", 500 + run, 0, 1000, 0), Row("G", 500 + run, 0, 500 + run, 540), Row("G", 500 + run, 540, 500, 600),
            Row("G", addedAt, 600, addedAt + run, 660 - 25 * hold), Row("G", addedAt + run, 660 - 25 * hold, addedAt + run, 900), Row("C", addedAt + run, 900, 1100, 900) };
        rows[4].FromScenery = rows[5].FromScenery = true;
        if (hold == 1) rows[5].StartType = "HSND";
        var runway = Runways()[0];
        runway.Length = 2400 / 0.3048;
        var exits = TaxiGraph.Build(rows, new List<ParkingSpot>(), new List<StartPosition>()).GetLandingExits(runway).Where(e => e.TaxiwayName == "G").ToList();
        if (rapid == 1) Assert.All(exits, e => Assert.Equal("High-speed", e.ExitType));

        Assert.Equal(new[] { "Left", "Right" }, exits.Select(e => e.ExitSide).OrderBy(s => s));
    }

    [Fact]
    public void An_exit_picked_on_the_newer_network_carries_the_marks_of_the_rollouts_own()
    {
        var rows = new List<TaxiPath> { Row("A", -1000, 0, 500, 0), Row("A", 500, 0, 1000, 0), Row("G", 500, 0, 500, 540), Row("G", 500, 540, 500, 600) };
        rows[2].MarkedClosed = true;
        var graph = TaxiGraph.Build(rows, new List<ParkingSpot>(), new List<StartPosition>());
        var runway = Runways()[0];
        runway.Length = 2400 / 0.3048;
        var atTouchdown = graph.GetLandingExits(runway);
        var pick = graph.GetLandingExits(runway).Single(e => e.TaxiwayName == "G");
        Assert.False(atTouchdown.Single(e => e.TaxiwayName == "G").MarkedClosed);

        var own = TaxiGuidanceManager.OwnRolloutExit(graph, atTouchdown, runway, pick);
        Assert.Contains(own, atTouchdown);
        Assert.True(own!.MarkedClosed);
        Assert.Null(TaxiGuidanceManager.OwnRolloutExit(graph, atTouchdown, runway, new() { TaxiwayName = "H", DistanceFromThresholdFeet = 100 }));
    }

    [Fact]
    public void A_rollout_knows_its_closed_exits_and_changes_nothing_else_about_them()
    {
        var rows = new List<TaxiPath> { Row("A", -1000, 0, 500, 0), Row("A", 500, 0, 1000, 0), Row("G", 500, 0, 500, 540), Row("G", 500, 540, 500, 600),
            Row("H", 900, 0, 900, 600) };
        rows[2].MarkedClosed = true;
        var graph = TaxiGraph.Build(rows, new List<ParkingSpot>(), new List<StartPosition>());
        var runway = Runways()[0];
        runway.Length = 2400 / 0.3048;
        var exits = graph.GetLandingExits(runway);
        foreach (var exit in exits) exit.RequiresTurnBack = true;

        LandingExitVacateScreen.MarkClosed(graph, exits, runway);
        Assert.Equal(new[] { "G" }, exits.Where(e => e.MarkedClosed).Select(e => e.TaxiwayName));
        Assert.All(exits, e => Assert.True(e.RequiresTurnBack && e.VacatesRunway));
    }

    [Fact]
    public void The_pilot_is_never_moved_from_an_open_exit_to_a_closed_one_while_another_fits()       // WSSS 02R: MY4 planned, "Taking earlier exit, taxiway A6"
    {
        LandingExit Exit(string name, double feet, bool closed = false)
            => new() { TaxiwayName = name, DistanceFromThresholdFeet = feet, ExitAngleDegrees = 22, MarkedClosed = closed };
        LandingExit my4 = Exit("MY4", 7000), a5 = Exit("A5", 8000, closed: true), my3 = Exit("MY3", 8500), a4 = Exit("A4", 9400, closed: true);
        string? Next(LandingExit from, params LandingExit[] exits)
            => LandingExitVacateScreen.OpenFirst(from, exits, e => RolloutExitGate.FirstSuitableDownfieldExit(e, from.DistanceFromThresholdFeet))?.TaxiwayName;

        Assert.Equal("MY3", Next(my4, my4, a5, my3, a4));
        Assert.Equal("A4", Next(my3, my4, a5, my3, a4));                                                    // nothing else is left
        Assert.Equal("MY3", Next(a5, my4, a5, my3, a4));
        Assert.Equal("A5", Next(Exit("A6", 6000, closed: true), a5, my3));                                  // the pilot's own had one: the nearest

        string? Replan(bool openFirst) => LandingExitReplan.ChooseInOrder(new[] { a5, my3 }, null, 7000, 0, 60, openFirst, () => null).Exit?.TaxiwayName;
        Assert.Equal("MY3", Replan(openFirst: true));
        Assert.Equal("A5", Replan(openFirst: false));
    }

    [Fact]
    public void A_closed_exit_within_easy_reach_does_not_beat_an_open_one_that_needs_firm_braking()
    {
        LandingExit Exit(string name, double feet, bool closed = false)
            => new() { TaxiwayName = name, DistanceFromThresholdFeet = feet, ExitAngleDegrees = 90, MarkedClosed = closed };
        const double here = 1000, knots = 120;
        double floor = here + RolloutExitGate.ExitLeadFeet(knots) + 100;
        LandingExit near = Exit("N", floor), far = Exit("F", 11000, closed: true), found = Exit("R", 10000);
        LandingExitReplanChoice Pick(LandingExitLeadTier tier, params LandingExit[] exits) => LandingExitReplan.ChooseExit(exits, null, 10500, here, knots, tier);
        Assert.Null(Pick(LandingExitLeadTier.Comfortable, near).Exit);                                      // the geometry: only F is comfortable
        Assert.Equal("N", Pick(LandingExitLeadTier.Floor, near).Exit?.TaxiwayName);
        Assert.Equal("F", Pick(LandingExitLeadTier.Comfortable, near, far).Exit?.TaxiwayName);

        int scans = 0;
        string? Order(LandingExit[] exits, LandingExit[]? merged, bool openFirst = true)
            => LandingExitReplan.ChooseInOrder(exits, null, 10500, here, knots, openFirst, () => { scans++; return merged; }).Exit?.TaxiwayName;
        Assert.Equal("N", Order(new[] { near, far }, null));
        Assert.Equal("R", Order(new[] { near, far }, new[] { near, found, far }));                          // the graph knows a comfortable open one
        Assert.Equal(2, scans);
        Assert.Equal("F", Order(new[] { far }, null));                                                      // nothing open at all, and asked once only
        Assert.Equal(3, scans);
        Assert.Equal("F", Order(new[] { near, far }, null, openFirst: false));
        Assert.Equal(3, scans);
    }

    [Fact]
    public void After_a_missed_or_too_fast_exit_the_graph_is_asked_also_when_only_closed_ones_are_left()
    {
        string source = File.ReadAllText(Path.Combine(ClaudeContextBudgetTests.RepoRoot(), "MSFSBlindAssist", "Services", "TaxiGuidanceManager.Rollout.cs"));
        Assert.Contains("=> next == null || (next.MarkedClosed && !_rolloutExit!.MarkedClosed);", source);
        Assert.Contains("if (NoOpenAnswer(nextExit) && _graph != null", source);
        Assert.Contains("if (NoOpenAnswer(next) && _graph != null", source);
    }

    [Fact]
    public void The_earlier_exit_scan_passes_over_a_closed_one()
    {
        string source = File.ReadAllText(Path.Combine(ClaudeContextBudgetTests.RepoRoot(), "MSFSBlindAssist", "Services", "TaxiGuidanceManager.Rollout.cs"));
        Assert.Contains("if (e.MarkedClosed && !_rolloutExit.MarkedClosed)", source);
        Assert.Equal(2, source.Split("LandingExitVacateScreen.MarkClosed(_graph, allExits, runway);").Length - 1);
    }

    [Fact]
    public void A_cross_beyond_the_runway_or_on_another_unnamed_taxiway_does_not_mark_an_exit()
    {
        // B crosses the runway at y = 600 and is closed on the far side; the unnamed exit at x = 0 meets a closed unnamed taxiway at y = 480.
        var rows = Navdata();
        rows.AddRange(new[] { Row("B", 550, 0, 550, 540), Row("B", 550, 540, 550, 600), Row("B", 550, 600, 550, 660),
            Row("", 0, 0, 0, 480), Row("", 0, 480, 0, 600), Row("", 0, 480, 100, 480), Row("", 200, 0, 200, 480), Row("", 200, 480, 200, 600) });
        rows[^6].MarkedClosed = rows[^3].MarkedClosed = rows[^2].MarkedClosed = true;
        var graph = TaxiGraph.Build(rows, new List<ParkingSpot>(), new List<StartPosition>());
        int NodeAt(double x, double y) => graph.Nodes.Values.OrderBy(n => Math.Abs(X(n.Longitude) - x) + Math.Abs(Y(n.Latitude) - y)).First().NodeId;
        bool Closed(string name, double x, double endY) => LandingExitVacateScreen.IsMarkedClosed(graph, new() { TaxiwayName = name, NodeId = NodeAt(x, 600) }, Runways()[0], NodeAt(x, endY));

        Assert.False(Closed("B", 550, 540));
        Assert.True(Closed("B", 550, 660));                                                                 // the same taxiway, left on the other side
        Assert.False(Closed("", 0, 480));
        Assert.True(Closed("", 200, 480));                                                            // its own way on, nothing else there
    }

    // ── The provider ────────────────────────────────────────────────────────

    public class NavdataProxy : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? method, object?[]? args) => method?.Name switch
        {
            nameof(IAirportDataProvider.GetAirport) => new Airport { ICAO = (string)args![0]!, Latitude = 0, Longitude = 0 },
            nameof(IAirportDataProvider.GetTaxiPaths) => Navdata(),
            nameof(IAirportDataProvider.GetRunways) => Runways(),
            _ => method?.ReturnType is { IsValueType: true } t && t != typeof(void) ? Activator.CreateInstance(t) : null,
        };
    }

    private sealed class Map : ITaxiDataSource
    {
        public string Id => "map";
        public bool HasWays = true;
        public Task<AirportTaxiData?> FetchAsync(string icao, double lat, double lon, CancellationToken ct)
        {
            var data = new AirportTaxiData { Source = "osm" };
            if (HasWays) data.Ways.AddRange(OnlineMap(B));
            return Task.FromResult<AirportTaxiData?>(data);
        }
    }

    private static AugmentingAirportDataProvider Provider(Map map, Func<string, double, double, AirportGround?>? ground, TaxiDataCache? cache = null, bool enabled = true)
        => new(DispatchProxy.Create<IAirportDataProvider, NavdataProxy>(), cache ?? new TaxiDataCache(ttlDays: 1), new ITaxiDataSource[] { map }, new MergeOptions())
        { SceneryGround = ground, Enabled = enabled };

    [Fact]
    public async Task The_provider_adds_them_once_the_online_map_is_in()
    {
        var map = new Map();
        var provider = Provider(map, (_, _, _) => Ground(PaintOfB));
        int updates = 0;
        provider.AirportDataUpdated += _ => updates++;
        await provider.PrefetchAsync("XXXX", force: true);
        Assert.Contains(provider.GetTaxiPaths("XXXX"), r => r.Name == "B");
        Assert.Equal(1, updates);

        map.HasWays = false;                                        // a refresh the map did not answer keeps them
        await provider.PrefetchAsync("XXXX", force: true);
        Assert.Contains(provider.GetTaxiPaths("XXXX"), r => r.Name == "B");
    }

    [Fact]
    public async Task Without_installed_scenery_or_with_online_data_off_navdata_stays_as_it_is()
    {
        foreach (var provider in new[] { Provider(new Map(), null), Provider(new Map(), (_, _, _) => null), Provider(new Map(), (_, _, _) => throw new IOException("x")),
                     Provider(new Map(), (_, _, _) => Ground(PaintOfB), enabled: false) })
        {
            await provider.PrefetchAsync("XXXX", force: true);
            Assert.Equal(Navdata().Count, provider.GetTaxiPaths("XXXX").Count);
        }
    }

    [Fact]
    public async Task After_a_database_switch_they_are_found_again_from_the_online_data_at_hand()
    {
        var cache = new TaxiDataCache(ttlDays: 1);
        await Provider(new Map(), null, cache).PrefetchAsync("XXXX", force: true);

        var next = Provider(new Map(), (_, _, _) => Ground(PaintOfB), cache);
        var updated = new TaskCompletionSource<string>();
        next.AirportDataUpdated += updated.SetResult;
        next.GetTaxiPaths("XXXX");
        Assert.Equal("XXXX", await updated.Task.WaitAsync(TimeSpan.FromSeconds(20)));
        Assert.Contains(next.GetTaxiPaths("XXXX"), r => r.Name == "B");
    }

    [Fact]
    public async Task Switching_the_scenery_setting_takes_effect_at_once()
    {
        bool on = true;
        var provider = Provider(new Map(), (_, _, _) => on ? Ground(PaintOfB) : null);
        await provider.PrefetchAsync("XXXX", force: true);
        Assert.Contains(provider.GetTaxiPaths("XXXX"), r => r.Name == "B");
        var updates = new System.Collections.Concurrent.ConcurrentQueue<string>();
        provider.AirportDataUpdated += updates.Enqueue;

        on = false;
        await provider.ReapplySceneryAsync();
        Assert.DoesNotContain(provider.GetTaxiPaths("XXXX"), r => r.Name == "B");
        Assert.Equal(new[] { "XXXX" }, updates);

        on = true;
        await provider.ReapplySceneryAsync();
        Assert.Contains(provider.GetTaxiPaths("XXXX"), r => r.Name == "B");
        Assert.Equal(new[] { "XXXX", "XXXX" }, updates);
    }

    [Fact]
    public async Task A_file_that_cannot_be_read_for_a_moment_takes_nothing_away()
    {
        AirportGround now = Ground(PaintOfB);
        var provider = Provider(new Map(), (_, _, _) => now);
        await provider.PrefetchAsync("XXXX", force: true);
        now = new AirportGround(new List<PaintedLine>(), new List<GroundShape>()) { Partial = true };       // an updater holds the package
        await provider.PrefetchAsync("XXXX", force: true);
        Assert.Contains(provider.GetTaxiPaths("XXXX"), r => r.Name == "B");

        now = now with { Partial = false };                                                                 // read to the end: B is gone from the scenery
        await provider.PrefetchAsync("XXXX", force: true);
        Assert.DoesNotContain(provider.GetTaxiPaths("XXXX"), r => r.Name == "B");

        now = Ground(PaintOfB) with { Partial = true };                                                     // nothing found before: some is better than none
        await provider.PrefetchAsync("XXXX", force: true);
        Assert.Contains(provider.GetTaxiPaths("XXXX"), r => r.Name == "B");
    }

    [Fact]
    public async Task Switching_the_scenery_off_removes_them_also_when_the_online_map_did_not_answer_since()
    {
        bool on = true;
        var map = new Map();
        var provider = Provider(map, (_, _, _) => on ? Ground(PaintOfB) : null);
        await provider.PrefetchAsync("XXXX", force: true);
        map.HasWays = false;
        await provider.PrefetchAsync("XXXX", force: true);
        Assert.Contains(provider.GetTaxiPaths("XXXX"), r => r.Name == "B");

        on = false;
        await provider.ReapplySceneryAsync();
        Assert.DoesNotContain(provider.GetTaxiPaths("XXXX"), r => r.Name == "B");

        on = true;                                                  // and on again: from the last answer that held taxiways
        await provider.ReapplySceneryAsync();
        Assert.Contains(provider.GetTaxiPaths("XXXX"), r => r.Name == "B");
    }

    [Fact]
    public async Task A_scan_under_way_when_the_scenery_is_switched_off_leaves_nothing_behind()
    {
        bool on = true;
        var reading = new TaskCompletionSource();
        var goOn = new ManualResetEventSlim();
        var provider = Provider(new Map(), (_, _, _) =>
        {
            if (!on) return null;
            reading.TrySetResult();
            goOn.Wait(TimeSpan.FromSeconds(20));                    // the first scan of all add-on packages
            return Ground(PaintOfB);
        });
        var fetch = provider.PrefetchAsync("XXXX", force: true);
        await reading.Task.WaitAsync(TimeSpan.FromSeconds(20));

        on = false;
        await provider.ReapplySceneryAsync();
        goOn.Set();
        await fetch;
        Assert.DoesNotContain(provider.GetTaxiPaths("XXXX"), r => r.Name == "B");
    }

    // ── Which files are read ────────────────────────────────────────────────

    [Fact]
    public void Every_package_with_the_airports_record_is_read_and_no_other()
    {
        string root = Path.Combine(Path.GetTempPath(), "msfsba-ground-" + Guid.NewGuid().ToString("N"));
        try
        {
            void Package(string name, double lat, double lon, PaintedLine line)
            {
                string dir = Path.Combine(root, "Community", name, "scenery", "world");
                Directory.CreateDirectory(dir);
                File.WriteAllBytes(Path.Combine(dir, "airport.bgl"), BglAirportPaintReaderTests.BuildBgl(0x113, 92, lat, lon, line));
                File.WriteAllText(Path.Combine(root, "Community", name, "layout.json"), "{}");
                File.WriteAllText(Path.Combine(root, "Community", name, "manifest.json"), "{\"content_type\":\"SCENERY\"}");
            }
            Package("base", 1.3592, 103.9890, Paint(Yellow, (0, 0), (1, 1), (2, 2)));
            Package("layer", 1.3427, 103.9769, Paint(Bar, (0, 0), (1, 1)));                              // WSSS: the file's own point, 2.3 km from navdata's
            Package("elsewhere", 1.4200, 103.9890, Paint(Yellow, (0, 0), (1, 1)));                       // 6.8 km north
            var dirs = new[] { Path.Combine(root, "Community") };
            string cache = Path.Combine(root, "cache");

            var files = new SceneryPackageCensus(cache).AirportFiles(dirs, 1.3592, 103.9890, AirportGroundSource.SameAirportMetres, out bool incomplete);
            Assert.False(incomplete);
            Assert.Equal(new[] { "base", "layer" }, files.Select(f => Path.GetRelativePath(dirs[0], f).Split('\\')[0]));
            Assert.All(files, f => Assert.True(File.Exists(f)));

            var ground = new AirportGroundSource(new SceneryPackageCensus(cache), () => true, () => dirs).Read("WSSS", 1.3592, 103.9890)!;   // this one from the cache on disk
            Assert.Equal(new[] { 3, 2 }, ground.Lines.Select(l => l.Points.Count));
            Assert.Null(new AirportGroundSource(new SceneryPackageCensus(cache), () => false, () => dirs).Read("WSSS", 1.3592, 103.9890));
            Assert.Null(new AirportGroundSource(new SceneryPackageCensus(cache), () => true, () => dirs).Read("XXXX", 10, 10));

            Assert.False(ground.Partial);
            using (new FileStream(files[1], FileMode.Open, FileAccess.Read, FileShare.None))                 // an updater at work on the layer
            {
                var some = new AirportGroundSource(new SceneryPackageCensus(cache), () => true, () => dirs).Read("WSSS", 1.3592, 103.9890)!;
                Assert.True(some.Partial);
                Assert.Equal(new[] { 3 }, some.Lines.Select(l => l.Points.Count));
            }
        }
        finally { Directory.Delete(root, true); }
    }
}
