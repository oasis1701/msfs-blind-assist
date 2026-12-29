using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

// A reading that caught the aircraft mid-change costs the pilot nothing: the draw is tried once more from a fresh reading
// ([A350-2]), and the retry's capture, or the screen read from it, is what a monitor gets. The flight of 2026-10-31 had two such
// readings in 3.6 hours.
public class A350TornRetryTests
{
    private static readonly DrawnText Hello = new("HELLO", 10, 20, 10, 20, 1, null);

    /// <summary>A component whose FCU draw is torn in the readings named.</summary>
    private static A350FakeEngine Torn(params int[] readings) => new()
    {
        DrawWith = (taken, display, _) => readings.Contains(taken) ? A350FakeEngine.Failed(display) : A350FakeEngine.Drawn(display, Hello),
    };

    [Fact]
    public async Task A_torn_draw_is_retried_once_from_a_fresh_reading()
    {
        var engine = Torn(1);
        using var service = new A350DisplayService(engine);
        var caps = await service.DrawAsync(("FCU", 0));
        Assert.Equal(2, engine.Taken);
        Assert.True(Assert.Single(caps!).Ok);
    }

    [Fact]
    public async Task Only_the_retry_reaches_the_monitor()
    {
        using var service = new A350DisplayService(Torn(1));
        var caps = await service.DrawAsync(("FCU", 0));
        var cap = Assert.Single(caps!);
        Assert.Null(cap.Error);
        Assert.Equal("HELLO", Assert.Single(cap.Texts).Text);
    }

    [Fact]
    public async Task A_second_torn_draw_in_one_request_is_not_retried()
    {
        var engine = Torn(1, 2);
        using var service = new A350DisplayService(engine);
        var caps = await service.DrawAsync(("FCU", 0), ("FCU", 0));
        Assert.Equal(2, engine.Taken);
        Assert.All(caps!, c => Assert.False(c.Ok));
    }

    // A draw that fails for another reason would fail the same way again: no second reading.
    [Fact]
    public async Task A_draw_that_failed_untorn_is_not_retried()
    {
        var engine = new A350FakeEngine { DrawWith = (_, display, _) => A350FakeEngine.Failed(display, torn: false) };
        using var service = new A350DisplayService(engine);
        Assert.False(Assert.Single((await service.DrawAsync(("FCU", 0)))!).Ok);
        Assert.Equal(1, engine.Taken);
    }

    [Fact]
    public async Task A_reading_that_draws_takes_no_second_one()
    {
        var engine = Torn();
        using var service = new A350DisplayService(engine);
        Assert.True(Assert.Single((await service.DrawAsync(("FCU", 0)))!).Ok);
        Assert.Equal(1, engine.Taken);
    }

    // A unit's torn draw costs a screen's reader nothing either: the request is read again from a fresh reading, and the screen
    // reads as it would have the first time (2.0.0: the engine and warning display on the center upper unit, on the ground).
    [Fact]
    public async Task A_torn_unit_draw_reads_the_screen_from_the_retry()
    {
        const int centerUpper = 46559632;
        var units = new A350ScreenReadTests.Scripted(A350ScreenReadTests.Rows("v2_units_ground"));
        units.Draws[centerUpper] = A350Fixtures.Capture("v2_unit_center_upper_ground.json");
        using var service = new A350DisplayService(units);
        var clean = Assert.Single((await service.ReadAsync(A350Screen.EngineWarning))!);

        units.DrawTorn = (taken, _) => taken == 2;   // the next request's first reading
        var retried = Assert.Single((await service.ReadAsync(A350Screen.EngineWarning))!);
        Assert.Equal(3, units.Taken);
        Assert.Equal(new[] { centerUpper, centerUpper, centerUpper }, units.DrawnUnits);
        Assert.Equal((clean.Said, clean.Dark, clean.State), (retried.Said, retried.Dark, retried.State));
        Assert.Equal(clean.Shown!.Capture.Texts, retried.Shown!.Capture.Texts);
        Assert.NotEmpty(retried.Shown.Capture.Texts);
    }

    // The ECAM monitor's side of a failed draw, on the 2.0.0 center upper unit's two screens as the bridge hands them (plan v2-05 Task 9).
    [Fact]
    public void A_failed_draw_between_two_agreeing_ecam_reads_says_nothing_new()
    {
        var said = new List<string>();
        var monitor = new A350EcamMonitor(_ => false, said.Add);
        var dark = A350DarkTests.DarkUnit();
        var fault = A350DarkTests.UnitOf("v2_ewd_alerts_3.json");
        foreach (var c in new[] { dark, dark, fault, fault }) monitor.Observe(c);
        var before = said.ToList();
        Assert.NotEmpty(before);
        foreach (var c in new[] { A350FakeEngine.Failed("DU_A350"), fault }) monitor.Observe(c);
        Assert.Equal(before, said);
    }
}
