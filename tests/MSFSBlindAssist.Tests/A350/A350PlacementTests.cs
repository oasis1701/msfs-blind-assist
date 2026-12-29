using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>The one place rule of the A350's screens (<see cref="A350Placement"/>): only an On unit hosts, the center lower unit none
/// while an OIS covers it [A350-36], home first, else the first in unit order. The display service and the reconfiguration call-out
/// place through it, so they name the same unit for a display, on the measured units with the captain's OIS at home and on center.</summary>
public class A350PlacementTests
{
    // The units' numbers in the captures (as A350ScreenReadTests has them).
    private const int OuterLeft = 35227616, CenterLower = 40153200;

    private static readonly DateTime T0 = new(2026, 12, 19, 12, 0, 0, DateTimeKind.Utc);

    // Display types: 1 captain PFD, 2 first officer PFD, 3 captain ND, 4 first officer ND, 5 EWD, 6 SD, 7 captain MFD, 9 blank.
    private static A350UnitFacts Fact(int duType, int state, int left = 9, int right = 9) =>
        new(duType * 1000, duType, state, left, right, left * 10, right * 10);

    /// <summary>All six units On, each showing its home displays.</summary>
    private static List<A350UnitFacts> Cockpit() => new()
    {
        Fact(1, 2), Fact(2, 2, 1, 3), Fact(3, 2, 5, 6), Fact(4, 2, 7, 9), Fact(5, 2, 2, 4), Fact(6, 2),
    };

    private static (A350Unit, A350Half)? Where(A350Screen screen, IReadOnlyList<A350UnitFacts> facts, bool covered = false) =>
        A350Placement.Place(screen, facts, covered) is { } host ? (host.Unit, host.Half) : null;

    [Fact]
    public void A_screen_is_placed_on_an_On_unit_home_first()
    {
        Assert.Null(Where(A350Screen.CaptainPfd, Array.Empty<A350UnitFacts>()));
        Assert.Equal((A350Unit.InnerLeft, A350Half.Left), Where(A350Screen.CaptainPfd, Cockpit()));
        Assert.Equal((A350Unit.InnerLeft, A350Half.Right), Where(A350Screen.CaptainNd, Cockpit()));
        Assert.Equal((A350Unit.CenterUpper, A350Half.Right), Where(A350Screen.SystemDisplay, Cockpit()));
        Assert.Equal((A350Unit.CenterLower, A350Half.Left), Where(A350Screen.CaptainMfd, Cockpit()));

        // The captain's inner unit is off (it still answers its types, but only an On unit shows anything) and the center lower
        // unit shows the captain's displays: that unit hosts them, and the MFD it showed is shown nowhere.
        var moved = Cockpit();
        moved[1] = Fact(2, 0, 1, 3);
        moved[3] = Fact(4, 2, 1, 3);
        Assert.Equal((A350Unit.CenterLower, A350Half.Left), Where(A350Screen.CaptainPfd, moved));
        Assert.Equal((A350Unit.CenterLower, A350Half.Right), Where(A350Screen.CaptainNd, moved));
        Assert.Null(Where(A350Screen.CaptainMfd, moved));
        Assert.Equal("On the center lower screen.", A350UnitTables.Elsewhere(A350Screen.CaptainPfd, Where(A350Screen.CaptainPfd, moved)!.Value.Item1));

        // Home first: shown on two On units, its home unit wins.
        var twice = Cockpit();
        twice[3] = Fact(4, 2, 1, 9);
        Assert.Equal((A350Unit.InnerLeft, A350Half.Left), Where(A350Screen.CaptainPfd, twice));

        // The OIS screens are no unit's display.
        Assert.Null(Where(A350Screen.CaptainOis, Cockpit()));
        Assert.Null(Where(A350Screen.FirstOfficerOis, Cockpit()));
    }

    [Fact]
    public void Away_from_home_the_first_unit_in_unit_order_wins_whatever_the_order_read()
    {
        // The captain's MFD on the first officer's inner unit and on the captain's outer unit, its home off: the outer left comes first.
        var facts = new List<A350UnitFacts> { Fact(5, 2, 7, 4), Fact(4, 0, 7, 8), Fact(1, 2, 3, 7) };
        var host = A350Placement.Place(A350Screen.CaptainMfd, facts, false)!.Value;
        Assert.Equal((A350Unit.OuterLeft, A350Half.Right, 2), (host.Unit, host.Half, host.Index));
    }

    [Fact]
    public void An_OIS_on_center_leaves_the_center_lower_unit_hosting_nothing()
    {
        var facts = Cockpit();
        facts[0] = Fact(1, 2, 10, 7);   // the captain's outer unit with its outer MFD and the captain's MFD
        Assert.Equal((A350Unit.CenterLower, A350Half.Left), Where(A350Screen.CaptainMfd, facts));
        Assert.Equal((A350Unit.OuterLeft, A350Half.Right), Where(A350Screen.CaptainMfd, facts, covered: true));
        Assert.DoesNotContain(A350Placement.Hosts(facts, true), h => h.Unit == A350Unit.CenterLower);
        Assert.Equal(12, A350Placement.Hosts(facts, false).Count);
    }

    [Fact]
    public void A_reading_carries_its_OIS_fact_and_a_plain_list_none()
    {
        Assert.True(A350UnitsReading.CenterLowerShowsOisIn(new A350UnitsReading(Cockpit(), true)));
        Assert.False(A350UnitsReading.CenterLowerShowsOisIn(new A350UnitsReading(Cockpit(), false)));
        Assert.False(A350UnitsReading.CenterLowerShowsOisIn(Cockpit()));
        var reading = new A350UnitsReading(Cockpit(), true);
        Assert.Equal(Cockpit(), reading.ToList());
        Assert.Equal(6, reading.Count);
        Assert.Equal(Cockpit()[2], reading[2]);
    }

    // ---- the service and the call-out, on the measured units ----

    private static A350ScreenReadTests.Scripted Units(string rows) =>
        new(A350ScreenReadTests.Rows(rows))
        {
            Draws =
            {
                [CenterLower] = A350Fixtures.Capture(rows == "v2_units_ground" ? "v2_unit_center_lower_ground.json" : "v2_unit_center_lower_ois_on_center.json"),
                [OuterLeft] = A350Fixtures.Capture("v2_unit_outer_left_ois_on_center.json"),
            },
        };

    [Theory]
    [InlineData("v2_units_ground", false, A350Unit.CenterLower)]
    [InlineData("v2_units_ois_on_center_left", true, A350Unit.OuterLeft)]
    public async Task The_service_and_the_callout_place_the_captains_MFD_on_the_same_unit(string rows, bool covered, A350Unit expected)
    {
        using var service = new A350DisplayService(Units(rows))
            { Warned = _ => { }, Clock = () => T0, CenterLowerShowsOis = () => covered };
        IReadOnlyList<A350UnitFacts>? read = null;
        service.UnitsRead += (facts, _) => read = facts;
        var mfd = Assert.Single((await service.ReadAsync(A350Screen.CaptainMfd))!);
        Assert.Equal(expected, mfd.Shown!.Unit);
        Assert.Equal(expected, A350UnitChangeCallout.UnitShowing(read!, A350Screen.CaptainMfd));
    }

    /// <summary>A service on the measured units with a call-out fed by its own readings, as MainForm wires it.</summary>
    private sealed class Wired : IDisposable
    {
        public readonly A350ScreenReadTests.Scripted Units = A350PlacementTests.Units("v2_units_ground");
        public bool Covered;
        public DateTime? Pressed;
        public readonly List<string> Said = new();
        public readonly A350DisplayService Service;

        public Wired()
        {
            Service = new A350DisplayService(Units) { Warned = _ => { }, Clock = () => T0, CenterLowerShowsOis = () => Covered };
            var callout = new A350UnitChangeCallout(() => Pressed, _ => false, Said.Add);
            Service.UnitsRead += callout.Feed;
        }

        /// <summary>The units read twice (a reading the call-out agrees on).</summary>
        public async Task Read(string rows, bool covered, Func<A350ScreenReadTests.Row, A350ScreenReadTests.Row>? change = null)
        {
            Units.Rows = A350ScreenReadTests.Rows(rows).Select(change ?? (r => r)).ToList();
            Covered = covered;
            for (int n = 0; n < 2; n++) Assert.NotNull(await Service.UnitsAsync());
        }

        public void Dispose() => Service.Dispose();
    }

    [Fact]
    public async Task OIS_on_center_pressed_in_the_cockpit_says_the_captains_MFD_moved_and_back()
    {
        using var cockpit = new Wired();
        await cockpit.Read("v2_units_ground", false);   // the baseline
        Assert.Empty(cockpit.Said);

        // The captain's OIS ON CENTER: the captain's MFD now on the captain's outer screen. The first officer's MFD is on no screen
        // (the call-out has no sentence for that), the captain's outer MFD (type 10) has no name: neither is said.
        await cockpit.Read("v2_units_ois_on_center_left", true);
        Assert.Equal(new[] { A350UnitChangeCallout.NowOn(A350Screen.CaptainMfd, A350Unit.OuterLeft) }, cockpit.Said);
        Assert.Equal("Captain's MFD now on the captain's outer screen.", cockpit.Said[0]);

        // And pressed back: the counterpart.
        cockpit.Said.Clear();
        await cockpit.Read("v2_units_ground", false);
        Assert.Equal(new[] { A350UnitChangeCallout.NowOn(A350Screen.CaptainMfd, A350Unit.CenterLower) }, cockpit.Said);
        Assert.Equal("Captain's MFD now on the center lower screen.", cockpit.Said[0]);
    }

    [Fact]
    public async Task OIS_on_center_pressed_through_MSFSBA_is_its_own_echo()
    {
        using var cockpit = new Wired();
        await cockpit.Read("v2_units_ground", false);
        cockpit.Pressed = T0;   // the OIS ON CENTER key, pressed in the app as the reading was taken
        await cockpit.Read("v2_units_ois_on_center_left", true);
        Assert.Empty(cockpit.Said);
    }

    [Fact]
    public async Task A_center_lower_unit_failing_under_the_OIS_says_no_move_of_the_captains_MFD()
    {
        using var cockpit = new Wired();
        await cockpit.Read("v2_units_ois_on_center_left", true);   // the baseline: the captain's OIS on center
        await cockpit.Read("v2_units_ois_on_center_left", true, r => r.Ptr == CenterLower ? r with { State = 3 } : r);
        Assert.Equal(new[] { "Center lower screen failed." }, cockpit.Said);
    }
}
