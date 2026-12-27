using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.Services;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>The FMS's landing runway for the Landing Exit Planner: what the aircraft says of it, and why there is none.</summary>
public class A350LandingRunwayTests
{
    private static async Task<AircraftLanding> Ask(A350ArrivalRunways? runways)
    {
        using var service = new A350DisplayService(new A350FakeEngine { Runways = runways });
        return await new IniBuildsA350Definition { Displays = service }.LandingRunwayAsync(TimeSpan.FromSeconds(20));
    }

    [Fact]
    public async Task The_landing_runway_comes_with_no_reason() =>
        Assert.Equal(new("OTHH", "34L", null), await Ask(new("OTHH", new[] { "16L", "34L" }, "34L")));

    [Fact]
    public async Task An_arrival_without_a_runway_keeps_its_airport() =>
        Assert.Equal(new("OTHH", null, "The FMS has no landing runway at OTHH yet: check the runway box."),
            await Ask(new("OTHH", new[] { "16L", "34L" }, null)));

    [Fact]
    public async Task No_arrival_says_so() => Assert.Equal(new(null, null, IniBuildsA350Definition.NoArrivalInFms), await Ask(null));

    [Fact]
    public async Task With_no_reader_running_it_says_the_displays_are_not_there() =>
        Assert.Equal(new(null, null, IniBuildsA350Definition.NotAvailableYet),
            await new IniBuildsA350Definition().LandingRunwayAsync(TimeSpan.FromSeconds(20)));

    [Fact]
    public async Task No_answer_in_time_says_so()
    {
        using var asked = new ManualResetEventSlim();
        using var service = new A350DisplayService(new Slow(asked));
        try
        {
            Assert.Equal(new(null, null, IniBuildsA350Definition.LandingRunwayNotRead),
                await new IniBuildsA350Definition { Displays = service }.LandingRunwayAsync(TimeSpan.FromMilliseconds(50)));
        }
        finally { asked.Set(); }
    }

    private sealed class Slow(ManualResetEventSlim until) : A350FakeEngine, IA350DisplayEngine
    {
        A350ArrivalRunways? IA350DisplayEngine.ArrivalRunways()
        {
            until.Wait(TimeSpan.FromSeconds(30));
            return null;
        }
    }
}
