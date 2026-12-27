using System.Globalization;
using MSFSBlindAssist.Database.Models;
using MSFSBlindAssist.Navigation;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// OTHH west of runway 16R/34L, cut from MSFS 2024's own navdata: L9 (the high-speed exit), which meets K twice, K from
/// 420 m south of it to 1 km north, and L10, L11 and J between K and the next parallel.
/// </summary>
internal static class OthhL9JunctionFixture
{
    /// <summary>Where the aircraft stopped on L9 after vacating 34L (2026-12-24 14:17), and its true heading.</summary>
    public static readonly RouteAircraft OnL9 =new(25.281852743, 51.595344078, 348.88);
    /// <summary>L9: the node 31 m ahead of the aircraft, the K junction ahead, the K junction behind.</summary>
    public static readonly (double Lat, double Lon) Ahead = (25.282133, 51.595360),
        JunctionAhead = (25.283442, 51.595055), JunctionBehind = (25.280859, 51.596195);
    /// <summary>K's southern end here, on the way to the gate.</summary>
    public static readonly (double Lat, double Lon) KSouth = (25.278074, 51.597427);

    // One stretch of taxiway per item: from latitude and longitude to latitude and longitude.
    private const string K = """
        25.281973 51.595699 25.282349 51.595535; 25.282528 51.595455 25.282715 51.595371
        25.285706 51.594051 25.286106 51.593876; 25.290041 51.592136 25.290430 51.591961
        25.284529 51.594570 25.285133 51.594299; 25.283930 51.594837 25.284529 51.594570
        25.283442 51.595055 25.283930 51.594837; 25.281618 51.595856 25.281801 51.595776
        25.282715 51.595371 25.283319 51.595104; 25.282349 51.595535 25.282528 51.595455
        25.280859 51.596195 25.281078 51.596096; 25.280172 51.596500 25.280354 51.596420
        25.278610 51.597191 25.278799 51.597107; 25.278074 51.597427 25.278238 51.597359
        25.278238 51.597359 25.278610 51.597191; 25.278799 51.597107 25.278976 51.597031
        25.290430 51.591961 25.291050 51.591686; 25.286510 51.593697 25.290041 51.592136
        25.286106 51.593876 25.286510 51.593697; 25.285133 51.594299 25.285706 51.594051
        25.283319 51.595104 25.283442 51.595055; 25.280527 51.596344 25.280859 51.596195
        25.279076 51.596985 25.279858 51.596638; 25.278976 51.597031 25.279076 51.596985
        25.279858 51.596638 25.280172 51.596500; 25.280354 51.596420 25.280527 51.596344
        25.281078 51.596096 25.281250 51.596020; 25.281250 51.596020 25.281618 51.595856
        25.281801 51.595776 25.281973 51.595699
        """;
    private const string L9 = """
        25.278191 51.595371 25.277506 51.595665; 25.278399 51.595303 25.278191 51.595371
        25.278988 51.595169 25.278399 51.595303; 25.280830 51.595242 25.279922 51.595123
        25.279469 51.595119 25.278988 51.595169; 25.279922 51.595123 25.279469 51.595119
        25.281275 51.595314 25.280830 51.595242; 25.281017 51.595345 25.280830 51.595242
        25.282795 51.595261 25.282133 51.595360; 25.283442 51.595055 25.282795 51.595261
        25.281704 51.595356 25.281275 51.595314; 25.282133 51.595360 25.281704 51.595356
        25.281176 51.595692 25.281134 51.595520; 25.281134 51.595520 25.281017 51.595345
        25.281075 51.596046 25.281157 51.595871; 25.280859 51.596195 25.281075 51.596046
        25.281157 51.595871 25.281176 51.595692
        """;
    private const string L11 = """
        25.290611 51.592472 25.290430 51.591961; 25.290710 51.592606 25.290611 51.592472
        25.290628 51.592636 25.290611 51.592472; 25.290977 51.592739 25.290836 51.592701
        25.291164 51.592705 25.290977 51.592739; 25.290836 51.592701 25.290710 51.592606
        25.290529 51.592926 25.290602 51.592800; 25.290373 51.593052 25.290529 51.592926
        25.290602 51.592800 25.290628 51.592636; 25.290506 51.592255 25.290363 51.592148
        25.290611 51.592472 25.290506 51.592255; 25.290363 51.592148 25.290224 51.592102
        25.290224 51.592102 25.290041 51.592136
        """;
    private const string L10 = """
        25.286253 51.594280 25.286106 51.593876; 25.286358 51.594490 25.286253 51.594280
        25.286726 51.594639 25.286533 51.594616; 25.286940 51.594578 25.286726 51.594639
        25.286533 51.594616 25.286358 51.594490; 25.286240 51.594082 25.286276 51.593941
        25.286253 51.594280 25.286240 51.594082; 25.286276 51.593941 25.286354 51.593815
        25.286156 51.594143 25.286032 51.594055; 25.286253 51.594280 25.286156 51.594143
        25.286032 51.594055 25.285896 51.594021; 25.286354 51.593815 25.286510 51.593697
        25.285896 51.594021 25.285706 51.594051
        """;
    private const string J = """
        25.290373 51.593052 25.286940 51.594578; 25.291164 51.592705 25.290373 51.593052
        """;

    public static TaxiGraph Build()
    {
        var paths = new List<TaxiPath>();
        foreach (var (name, stretches) in new[] { ("K", K), ("L9", L9), ("L11", L11), ("L10", L10), ("J", J) })
            foreach (string stretch in stretches.Split(';', '\n'))
            {
                double[] p = stretch.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(s => double.Parse(s, CultureInfo.InvariantCulture)).ToArray();
                if (p.Length == 0) continue;
                paths.Add(new TaxiPath
                {
                    StartLat = p[0], StartLon = p[1], EndLat = p[2], EndLon = p[3],
                    Name = name, Type = "PT", StartType = "N", EndType = "N", Width = 82.0,
                });
            }
        var runways = new List<Runway>
        {
            new Runway
            {
                RunwayID = "16R",
                StartLat = 25.290910720825195, StartLon = 51.5897216796875,
                EndLat = 25.255416870117188, EndLon = 51.605438232421875,
                Heading = 158.17, Width = 200.0, Length = 13941,
            },
        };
        var starts = new List<StartPosition>
        {
            new StartPosition { RunwayName = "16R", Latitude = 25.290911, Longitude = 51.589722, Heading = 158.17 },
            new StartPosition { RunwayName = "34L", Latitude = 25.255417, Longitude = 51.605438, Heading = 338.17 },
        };
        return TaxiGraph.Build(paths, new List<ParkingSpot>(), starts, runways);
    }
}
