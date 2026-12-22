using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>An OIS on the center lower screen covers it whole (plan v2-04 Task F4, [A350-36]): measured 2026-12-19 with the captain's
/// OIS ON CENTER key pressed, the center lower unit still answers types 7 / 8, but its screen shows the captain's OIS edge to edge.
/// While the service is told so, that unit hosts no display: the captain's MFD reads on the captain's outer screen, the first
/// officer's MFD on no screen until its DISPLAY CYCLE key puts it on the first officer's outer screen.</summary>
public class A350OisOnCenterTests
{
    // The units' ids in the measured readings (as A350ScreenReadTests has them).
    private const int OuterRight = 34097120, OuterLeft = 35227616, CenterLower = 40153200, CenterUpper = 46559632,
                      InnerRight = 48583552, InnerLeft = 62679968;

    private static readonly DateTime T0 = new(2026, 12, 19, 12, 0, 0, DateTimeKind.Utc);

    private static A350ScreenReadTests.Scripted Units(string rows, params (int Obj, string Capture)[] draws)
    {
        var units = new A350ScreenReadTests.Scripted(A350ScreenReadTests.Rows(rows));
        foreach (var (obj, capture) in draws) units.Draws[obj] = A350Fixtures.Capture(capture + ".json");
        return units;
    }

    /// <summary>The captain's OIS ON CENTER, every unit's draw measured with it.</summary>
    private static A350ScreenReadTests.Scripted OisOnCenter() => Units("v2_units_ois_on_center_left",
        (CenterLower, "v2_unit_center_lower_ois_on_center"), (OuterLeft, "v2_unit_outer_left_ois_on_center"),
        (InnerLeft, "v2_unit_inner_left_ground"), (InnerRight, "v2_unit_inner_right_ground"), (CenterUpper, "v2_unit_center_upper_ground"));

    private static A350DisplayService Service(A350ScreenReadTests.Scripted units, bool covered) =>
        new(units) { Warned = _ => { }, Clock = () => T0, CenterLowerShowsOis = () => covered };

    private static async Task<A350ScreenReading> Read(A350DisplayService service, A350Screen screen) =>
        Assert.Single((await service.ReadAsync(screen))!);

    [Fact]
    public async Task With_the_captains_OIS_on_center_the_captains_MFD_reads_on_the_captains_outer_screen()
    {
        var units = OisOnCenter();
        using var service = Service(units, covered: true);
        var mfd = await Read(service, A350Screen.CaptainMfd);
        Assert.Equal("On the captain's outer screen.", mfd.Said);
        Assert.Equal((A350UnitState.On, false), (mfd.State, mfd.Dark));
        Assert.Equal((A350Unit.OuterLeft, A350Half.Right), (mfd.Shown!.Unit, mfd.Shown.Half));
        Assert.Equal(841f, mfd.Shown.OriginX);   // the outer unit's type 7 object, its right half
        Assert.All(mfd.Shown.Capture.Texts, t => Assert.Equal(35376576, t.Display));
        Assert.NotEmpty(mfd.Shown.Capture.Texts);
        Assert.DoesNotContain(CenterLower, units.DrawnUnits);
    }

    [Fact]
    public async Task With_the_captains_OIS_on_center_the_first_officers_MFD_is_not_shown()
    {
        var units = OisOnCenter();
        using var service = Service(units, covered: true);
        var mfd = await Read(service, A350Screen.FirstOfficerMfd);
        Assert.Equal((A350ScreenReading.NotShown, (A350ShownDisplay?)null, false, A350UnitState.On), (mfd.Said, mfd.Shown, mfd.Dark, mfd.State));
        Assert.Empty(units.DrawnUnits);
    }

    [Fact]
    public async Task The_same_units_with_no_OIS_on_center_read_at_home()
    {
        // Not covered (also a place variable never delivered): today's reading, both MFDs at home on the center lower unit.
        var units = OisOnCenter();
        using var service = Service(units, covered: false);
        var readings = (await service.ReadAsync(A350Screen.CaptainMfd, A350Screen.FirstOfficerMfd))!;
        Assert.Equal((null, A350Unit.CenterLower, A350Half.Left), (readings[0].Said, readings[0].Shown!.Unit, readings[0].Shown!.Half));
        Assert.Equal((null, A350Unit.CenterLower, A350Half.Right), (readings[1].Said, readings[1].Shown!.Unit, readings[1].Shown!.Half));

        // The service's default is "not covered".
        using var plain = new A350DisplayService(OisOnCenter()) { Warned = _ => { }, Clock = () => T0 };
        Assert.Null((await Read(plain, A350Screen.CaptainMfd)).Said);
    }

    [Fact]
    public async Task The_first_officers_MFD_follows_its_display_cycle_to_its_outer_screen()
    {
        var units = Units("v2_units_ois_on_center_left_display_cycle_right",
            (CenterLower, "v2_unit_center_lower_ois_on_center"), (OuterLeft, "v2_unit_outer_left_ois_on_center"),
            (OuterRight, "v2_unit_outer_right_display_cycle"));
        using var service = Service(units, covered: true);
        var readings = (await service.ReadAsync(A350Screen.FirstOfficerMfd, A350Screen.CaptainMfd))!;
        var fo = readings[0];
        Assert.Equal("On the first officer's outer screen.", fo.Said);
        Assert.Equal((A350Unit.OuterRight, A350Half.Left, false), (fo.Shown!.Unit, fo.Shown.Half, fo.Dark));
        Assert.Equal("On the captain's outer screen.", readings[1].Said);
        Assert.DoesNotContain(CenterLower, units.DrawnUnits);
    }

    [Fact]
    public async Task The_other_screens_read_as_before_with_an_OIS_on_center()
    {
        var screens = new[]
        {
            A350Screen.CaptainPfd, A350Screen.CaptainNd, A350Screen.FirstOfficerPfd, A350Screen.FirstOfficerNd,
            A350Screen.EngineWarning, A350Screen.SystemDisplay, A350Screen.CaptainOuterMfd,
        };
        using var covered = Service(OisOnCenter(), covered: true);
        using var open = Service(OisOnCenter(), covered: false);
        var withOis = (await covered.ReadAsync(screens))!;
        var without = (await open.ReadAsync(screens))!;
        for (int n = 0; n < screens.Length; n++)
        {
            var (a, b) = (withOis[n], without[n]);
            Assert.Equal((b.Said, b.Dark, b.State, b.Shown?.Unit, b.Shown?.Half), (a.Said, a.Dark, a.State, a.Shown?.Unit, a.Shown?.Half));
            Assert.Null(a.Said);
            Assert.False(a.Dark);
            Assert.Equal(A350UnitTables.HomeOf(screens[n]), a.Shown!.Unit);
            Assert.Equal(b.Shown!.Capture.Texts.Count, a.Shown.Capture.Texts.Count);
        }
    }

    /// <summary>Six unit views whose guids run from 145 in panel.cfg order (the crash reporter's guid skipped), as A350MfdInputTests has them.</summary>
    private static IReadOnlyDictionary<A350Unit, A350UnitView> SixViews() => new Dictionary<A350Unit, A350UnitView>
    {
        [A350Unit.InnerLeft] = new(A350Unit.InnerLeft, "VCockpit40 - WasmInstrument", 145, 1644, 1024),
        [A350Unit.InnerRight] = new(A350Unit.InnerRight, "VCockpit41 - WasmInstrument", 146, 1644, 1024),
        [A350Unit.CenterUpper] = new(A350Unit.CenterUpper, "VCockpit42 - WasmInstrument - crashReportA380", 147, 1644, 1024),
        [A350Unit.CenterLower] = new(A350Unit.CenterLower, "VCockpit43 - WasmInstrument", 149, 1638, 1024),
        [A350Unit.OuterLeft] = new(A350Unit.OuterLeft, "VCockpit44 - WasmInstrument", 150, 1644, 1024),
        [A350Unit.OuterRight] = new(A350Unit.OuterRight, "VCockpit45 - WasmInstrument", 151, 1644, 1024),
    };

    // Measured: with the captain's OIS ON CENTER the captain's header DATA at own (692, 86) landed
    // at view (1533, 86) of the captain's outer unit. The click goes where the service places the MFD; one on no screen is refused.
    [Fact]
    public async Task An_MFD_click_goes_to_the_unit_that_shows_the_MFD()
    {
        using var service = Service(OisOnCenter(), covered: true);
        var log = new List<string>();
        var input = new A350MfdInput(rpn => log.Add("send " + rpn), (_, _) => Task.CompletedTask,
            async screen => (await service.ReadAsync(screen))?.FirstOrDefault(),
            (view, x, y) =>
            {
                log.Add(FormattableString.Invariant($"click {view.Unit} {view.Guid} {x} {y}"));
                return Task.FromResult("ok");
            },
            _ => Task.FromResult<IReadOnlyDictionary<A350Unit, A350UnitView>?>(SixViews()),
            (_, _) => Task.FromResult<bool?>(true));

        Assert.Equal(MfdAction.Done, await input.ActAsync(0, 692, 86, null));
        Assert.Equal(new[] { "click OuterLeft 150 1533 86" }, log.Where(l => l.StartsWith("click", StringComparison.Ordinal)));

        log.Clear();
        Assert.Equal(MfdAction.NotShown, await input.ActAsync(1, 308, 86, "350"));
        Assert.Equal("The MFD is not shown on any screen.", input.LastRefusal);
        Assert.Empty(log);   // not even the cursor key
    }

    [Fact]
    public void The_center_lower_screen_shows_an_OIS_when_either_place_reads_3()
    {
        Assert.True(IniBuildsA350Definition.CenterLowerShowsOis(3, null));
        Assert.True(IniBuildsA350Definition.CenterLowerShowsOis(null, 3));
        Assert.True(IniBuildsA350Definition.CenterLowerShowsOis(3.2, 0));
        Assert.True(IniBuildsA350Definition.CenterLowerShowsOis(0, 3.2));
        foreach (double? pos in new double?[] { 0, 1, 2, null })
            Assert.False(IniBuildsA350Definition.CenterLowerShowsOis(pos, pos));
        Assert.False(IniBuildsA350Definition.CenterLowerShowsOis(1, 2));
    }
}
