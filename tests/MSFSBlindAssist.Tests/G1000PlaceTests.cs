using MSFSBlindAssist.Aircraft.G1000.Window;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// Where the selection goes when the G1000 has been read again. The display redraws all the time and
/// opens windows over its pages, and the pilot must stay on the line they were on.
/// </summary>
public class G1000PlaceTests
{
    private static G1000Line L(int id, string text, G1000Kind kind = G1000Kind.Button, string state = "", bool cur = false) =>
        new(id, kind, text, false, cur, state);

    private static G1000Screen Page(string page, params G1000Line[] lines) => Screen(page, page, lines);

    private static G1000Screen Over(string page, string view, params G1000Line[] lines) => Screen(page, view, lines);

    private static G1000Screen Screen(string page, string view, G1000Line[] lines, string question = "") =>
        new("MFD", view, page, "", view != page, false, false, question, lines, Array.Empty<G1000Softkey>(), Array.Empty<G1000Line>());

    private static readonly G1000Line Kpdk = L(1, "KPDK", G1000Kind.Leg), Mtl = L(2, "MTL, 127°, 91.7 NM", G1000Kind.Leg), Ahn = L(3, "AHN, 90°, 12.0 NM", G1000Kind.Leg);
    private static readonly G1000Screen Plan = Page("FPL", Kpdk, Mtl, Ahn);

    [Fact]
    public void TheSameScreenFollowsTheIdWhenALineIsAddedAbove() =>
        Assert.Equal(2, new G1000Place().After(Plan, 1, Page("FPL", Kpdk, L(9, "NELLO", G1000Kind.Leg), Mtl with { Text = "MTL, 120°, 80 NM" }, Ahn)));

    [Fact]
    public void IdenticalTextStaysOnItsOwnId()
    {
        G1000Line Row(int id) => L(id, "Enroute, blank row", G1000Kind.Blank);
        Assert.Equal(3, new G1000Place().After(Page("FPL", Row(1), Row(2), Row(3)), 1, Page("FPL", L(8, "X"), Row(5), Row(1), Row(2), Row(3))));
    }

    [Fact]
    public void AGoneIdFallsBackToItsTextThenItsNameThenItsPlaceThenTheLastLine()
    {
        var place = new G1000Place();
        Assert.Equal(0, place.After(Plan, 1, Page("FPL", L(11, Mtl.Text, G1000Kind.Leg), L(12, "KPDK", G1000Kind.Leg))));
        Assert.Equal(2, place.After(Plan, 1, Page("FPL", L(11, "KPDK", G1000Kind.Leg), L(12, "NELLO", G1000Kind.Leg), L(13, "MTL, 120°, 80 NM", G1000Kind.Leg))));
        Assert.Equal(1, place.After(Plan, 1, Page("FPL", L(11, "A"), L(12, "B"), L(13, "C"))));
        Assert.Equal(0, place.After(Plan, 2, Page("FPL", L(11, "A"))));
    }

    [Fact]
    public void ALineWithNoControlIsFollowedByItsTextThenByItsLabel()
    {
        G1000Line T(string t) => L(0, t, G1000Kind.Text);
        var place = new G1000Place();
        var before = Page("PFD", T("Airspeed: 80"), T("Altitude: 2500"), T("Time: 12:00:01"));
        Assert.Equal(2, place.After(before, 1, Page("PFD", T("CAS messages: 1"), T("Airspeed: 81"), T("Altitude: 2500"), T("Time: 12:00:02"))));
        Assert.Equal(3, place.After(before, 2, Page("PFD", T("CAS messages: 1"), T("Airspeed: 81"), T("Altitude: 2510"), T("Time: 12:00:02"))));
    }

    [Fact]
    public void OfSeveralEqualLinesWithNoControlTheNearestIsChosen()
    {
        G1000Line T(string t) => L(0, t, G1000Kind.Text);
        Assert.Equal(3, new G1000Place().After(Page("P", T("a"), T("x"), T("b"), T("x")), 3, Page("P", T("a"), T("x"), T("c"), T("x"), T("d"))));
    }

    [Fact]
    public void ANewPageGoesToItsFirstLine()
    {
        Assert.Equal(0, new G1000Place().After(Plan, 2, Page("Map", L(3, "same id"), L(4, "B"), L(5, "C"))));
        Assert.Equal(0, new G1000Place().After(null, -1, Plan));
    }

    [Fact]
    public void AnEmptyScreenSelectsNothing() => Assert.Equal(-1, new G1000Place().After(Plan, 2, Page("FPL")));

    [Fact]
    public void AChoiceListGoesToItsCurrentItemAndAnyOtherWindowToItsFirstLine()
    {
        Assert.Equal(1, new G1000Place().After(Plan, 0, Over("FPL", "ContextMenuDialog",
            L(20, "Celsius", G1000Kind.Item, "pick"), L(21, "Fahrenheit", G1000Kind.Item, "pick", cur: true))));
        Assert.Equal(0, new G1000Place().After(Plan, 1, Over("FPL", "MessageDialog", L(20, "OK"), L(21, "CANCEL", cur: true))));
    }

    [Fact]
    public void ClosingTheWindowReturnsToTheLineItWasOpenedFrom()
    {
        var place = new G1000Place();
        place.After(Plan, 1, Over("FPL", "MessageDialog", L(20, "OK"), L(21, "CANCEL")));
        Assert.Equal(1, place.After(Over("FPL", "MessageDialog", L(20, "OK"), L(21, "CANCEL")), 1, Plan));
    }

    [Fact]
    public void ClosingTwoWindowsAtOnceReturnsToTheLeg()
    {
        var place = new G1000Place();
        var info = Over("FPL", "WptInfo", L(30, "Waypoint: blank", G1000Kind.Edit), L(0, "Accept", G1000Kind.Accept));
        var twins = Over("FPL", "WptDup", L(40, "MTL, FRANCE", G1000Kind.Item, "pick", cur: true), L(41, "MTL, INDIA", G1000Kind.Item, "pick"));
        Assert.Equal(0, place.After(Plan, 2, info));
        Assert.Equal(0, place.After(info, 1, twins));
        Assert.Equal(3, place.After(twins, 1, Page("FPL", Kpdk, Mtl, L(50, "MTL", G1000Kind.Leg), Ahn)));
    }

    [Fact]
    public void ClosingTheUpperWindowReturnsToTheLineInTheLowerOneAndThenToThePage()
    {
        var place = new G1000Place();
        var refs = Over("PFD", "TimerRef", L(30, "Timer"), L(31, "Minimums: Off", G1000Kind.Combo), L(32, "Vx"));
        var list = Over("PFD", "ContextMenuDialog", L(40, "Off", G1000Kind.Item, "pick", cur: true));
        var pfd = Page("PFD", L(0, "Airspeed: 80", G1000Kind.Text), L(0, "Altitude: 2500", G1000Kind.Text));
        place.After(pfd, 1, refs);
        place.After(refs, 1, list);
        Assert.Equal(1, place.After(list, 0, refs));
        Assert.Equal(1, place.After(refs, 1, pfd));
    }

    [Fact]
    public void APageOpenedFromAWindowStartsAtItsFirstLineAndOldPlacesAreForgotten()
    {
        var place = new G1000Place();
        var ask = Over("Catalog", "MessageDialog", L(20, "OK"));
        place.After(Page("Catalog", L(1, "a"), L(2, "b")), 1, ask);
        Assert.Equal(0, place.After(ask, 0, Plan));
        // The catalog opened again later is a page of its own, not the end of that question.
        Assert.Equal(0, place.After(Plan, 1, Page("Catalog", L(1, "a"), L(2, "b"))));
    }

    [Fact]
    public void ASecondQuestionInTheSameWindowStartsAtItsFirstLine() =>
        Assert.Equal(0, new G1000Place().After(
            Screen("FPL", "MessageDialog", new[] { L(20, "OK"), L(21, "CANCEL") }, "Remove MTL?"), 1,
            Screen("FPL", "MessageDialog", new[] { L(22, "OK"), L(23, "CANCEL") }, "Remove AHN?")));

    [Fact]
    public void AfterTypingAWaypointTheAcceptLineIsChosen()
    {
        var typed = Over("FPL", "WptInfo", L(30, "Waypoint: MTL", G1000Kind.Edit), L(0, "Accept", G1000Kind.Accept));
        var redrawn = Over("FPL", "WptInfo", L(30, "Waypoint: MTL", G1000Kind.Edit), L(0, "MONTELIMAR", G1000Kind.Text), L(0, "Accept", G1000Kind.Accept));
        Assert.Equal(2, new G1000Place().After(typed, 1, redrawn));
    }
}
