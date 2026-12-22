using MSFSBlindAssist.Aircraft.A220;
using static MSFSBlindAssist.Aircraft.A220.A220FlightPlan;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The A220 flight plan read from the FMS's own store. The capture is the display agent's
/// plan() answer taken live on 2026-12-06: EGLL 27R BPK7F to EGCC LEST1M ILS 23R via MCT as
/// the active plan, with a pending modification that deletes TNT and the discontinuity
/// after DAYNE.
/// </summary>
public class A220FlightPlanTests
{
    private static Snapshot Captured() => Parse(File.ReadAllText(Path.Combine(
        Bbs757SeamsTests.RepoRoot(), "tools", "a220-gen", "reference", "flight-plan-modified-2026-12-06.json")))!;

    private static Plan Route(params string[] names) => new()
    {
        origin = "AAAA", destination = "BBBB",
        legs = names.Select((n, i) => new Leg { i = i, id = n == "*" ? null : n, disco = n == "*" }).ToList()
    };

    [Fact]
    public void Capture_HoldsTheWholeRoute_NotAPageOfIt()
    {
        var s = Captured();
        Assert.True(s.ok && s.whole);
        Assert.Equal(21, s.active!.legs.Count);
        Assert.Equal(19, s.modified!.legs.Count);
        Assert.Equal("EGLL", s.active.origin);
        Assert.Equal("EGCC", s.active.destination);
        Assert.Equal(Enumerable.Range(0, 21), s.active.legs.Select(l => l.i));   // the aircraft's own leg index
    }

    [Fact]
    public void ModificationSummary_NamesWhatExecWouldRemove_InRouteOrder()
    {
        var s = Captured();
        Assert.Equal("The modification removes TNT and a discontinuity", ModificationSummary(s.active, s.modified));
        Assert.Null(ModificationSummary(s.active, null));
    }

    [Fact]
    public void ModificationSummary_BringingAWaypointUp_RemovesTheLegsBetween()
    {
        // The pilot guide's case: LAM DET * DVR KONAN SANDY, with KONAN pasted onto the gap.
        var active = Route("LAM", "DET", "*", "DVR", "KONAN", "SANDY");
        Assert.Equal("The modification removes a discontinuity and DVR",
            ModificationSummary(active, Route("LAM", "DET", "KONAN", "SANDY")));
        Assert.Equal("The modification removes DET; adds BIG",
            ModificationSummary(active, Route("LAM", "BIG", "*", "DVR", "KONAN", "SANDY")));
    }

    [Fact]
    public void ModificationSummary_RepeatedNamesAreCountedAsASequence()
    {
        // CF23R is in the approach three times; removing one of them is one removal.
        Assert.Equal("The modification removes CF23R",
            ModificationSummary(Route("MCT", "CF23R", "CF23R", "CF23R", "FF23R"), Route("MCT", "CF23R", "CF23R", "FF23R")));
    }

    [Fact]
    public void ModificationSummary_NoWaypointMoved_SaysSo()
    {
        var a = Route("LAM", "DET");
        var m = Route("LAM", "DET");
        Assert.Equal("The modification changes no waypoints", ModificationSummary(a, m));
        m.legs[1].alt = new AltitudeConstraint { type = "AtOrBelow", altitude1 = 9000 };
        Assert.Equal("The modification keeps every waypoint and changes leg details", ModificationSummary(a, m));
    }

    [Fact]
    public void ModificationSummary_ALongListIsCut_WithACount()
    {
        var active = Route(Enumerable.Range(1, 12).Select(i => "W" + i).ToArray());
        Assert.Equal("The modification removes W2, W3, W4, W5, W6, W7 and 4 more",
            ModificationSummary(active, Route("W1", "W12")));
    }

    [Fact]
    public void RouteRows_ListEveryLegUnderItsPartOfTheRoute()
    {
        var rows = RouteRows(Captured().active, "Active plan");
        Assert.StartsWith("Active plan: EGLL to EGCC, 21 legs, ", rows[0]);
        Assert.EndsWith(", 1 discontinuity", rows[0]);
        Assert.Equal("Runway 27R, departure BPK7F, arrival LEST1M, approach ILS 23R, cruise 18000 feet", rows[1]);
        Assert.Equal("Departure BPK7F", rows[2]);
        Assert.Equal("1. (590), track 269, 0.9 nautical miles, at or above 590 feet", rows[3]);
        Assert.Contains("8. BPK, track 062, 17.1 nautical miles, at 6000 feet", rows);
        Assert.Contains("Arrival LEST1M", rows);
        Assert.Contains("12. DAYNE, track 310, 12.1 nautical miles, at 8000 feet, 230 knots", rows);
        Assert.Contains("13. Discontinuity", rows);
        Assert.Contains("Approach MCT.ILS 23R", rows);
        Assert.Contains("18. FF23R, track 232, 2.0 nautical miles, at or above 3500 feet, final approach fix", rows);
        Assert.Contains("Missed approach", rows);
        Assert.Equal(21, rows.Count(r => char.IsDigit(r[0])));
    }

    [Fact]
    public void RouteRows_SegmentsThatDoNotCoverTheLegs_AreLeftOut_NotMisplaced()
    {
        var p = Route("LAM", "DET", "DVR");
        p.segs = new() { new Segment { typ = 1, via = "X1A", len = 2 } };
        Assert.Equal(new[] { "1. LAM", "2. DET", "3. DVR" }, RouteRows(p, "Active plan").Skip(1));
    }

    [Fact]
    public void RouteRows_EmptyPlan_IsOneRow()
        => Assert.Equal(new[] { "Active plan: empty" }, RouteRows(new Plan(), "Active plan"));

    [Fact]
    public void Shown_IsTheModifiedPlanWhilePending_ElseTheSelectedOne()
    {
        var s = Captured();
        Assert.Equal("Modified plan, not executed yet", Shown(s).name);
        s.modified = null; s.selected = 1;
        Assert.Equal("Secondary plan", Shown(s).name);
        s.selected = 0;
        Assert.Same(s.active, Shown(s).plan);
    }

    [Fact]
    public void Usable_NeedsAWholeFreshCopy()
    {
        Assert.False(new Snapshot { ok = true, whole = false, ageMs = 10 }.Usable);
        Assert.False(new Snapshot { ok = true, whole = true, ageMs = 9000 }.Usable);
        Assert.False(new Snapshot { ok = true, whole = true, ageMs = -1 }.Usable);
        Assert.True(new Snapshot { ok = true, whole = true, ageMs = 400 }.Usable);
        Assert.Null(Parse("not json"));
    }

    [Theory]
    [InlineData("Between", 5000.0, 7000.0, "between 5000 and 7000 feet")]
    [InlineData("AtOrBelow", 9000.0, null, "at or below 9000 feet")]
    [InlineData("At", 8000.0005, null, "at 8000 feet")]
    public void Constraint_SaysTheAltitudeRule(string type, double a1, double? a2, string expected)
        => Assert.Equal(expected, Constraint(new Leg { alt = new AltitudeConstraint { type = type, altitude1 = a1, altitude2 = a2 } }));
}
