// The exit a pilot picks on the roll ("turn right at Charlie") stays the target. Heard in the simulator on
// 2026-12-30 (WSSS 02R, 40 kt): "New exit, taxiway MY3, 600 metres ahead." and one second later "Taking earlier
// exit, taxiway MY4, 240 metres ahead.", the exit the pilot had just been moved away from.
//
// Runway 09 on the equator, in metres from its threshold: rapid exits B at 1600 and C at 2000, both to the north
// onto taxiway A. The aircraft rolls at 40 kt through the real TaxiGuidanceManager.

using System.Reflection;
using MSFSBlindAssist.Database;
using MSFSBlindAssist.Database.Models;
using MSFSBlindAssist.Navigation;
using MSFSBlindAssist.Services;
using MSFSBlindAssist.Settings;
using MSFSBlindAssist.Utils;

namespace MSFSBlindAssist.Tests;

[Collection("TaxiFrameClock")]
public sealed class RolloutPickedExitTests : IDisposable
{
    private const double Deg = 1.0 / 111132.0;
    private const double Knots = 40;
    private const double BaseLat = 0.01;   // latitude 0 reads as "no position"

    private readonly bool _headless = TaxiSteeringTone.Headless;
    private readonly SpeechCapture _speech = new();
    private readonly TaxiGuidanceManager _manager;
    private readonly List<LandingExit> _exits;
    private DateTime _now = new(2026, 12, 30, 10, 0, 0, DateTimeKind.Utc);
    private double _along = 1300;

    public class EmptyProvider : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            var type = method!.ReturnType;
            return type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>) ? Activator.CreateInstance(type)
                : type == typeof(string) ? ""
                : type.IsValueType && type != typeof(void) ? Activator.CreateInstance(type) : null;
        }
    }

    public RolloutPickedExitTests()
    {
        TaxiSteeringTone.Headless = true;
        SimClock.Override = () => _now;
        var graph = TaxiGraph.Build(new List<TaxiPath>
        {
            Row("B", 1600, 0, 1700, 58), Row("B", 1700, 58, 1800, 116), Row("C", 2000, 0, 2100, 58), Row("C", 2100, 58, 2200, 116),
            Row("Z", 1250, 0, 1350, 58), Row("Z", 1350, 58, 1450, 116),   // behind the aircraft: the routes start there
            Row("A", 1450, 116, 1800, 116), Row("A", 1800, 116, 2200, 116), Row("A", 2200, 116, 2600, 116),
        }, new List<ParkingSpot>(), new List<StartPosition>());
        var runway = new Runway { RunwayID = "09", StartLat = BaseLat, StartLon = 0, EndLat = BaseLat, EndLon = 3300 * Deg, Heading = 90, Length = 3300 / 0.3048, Width = 148 };
        _exits = graph.GetLandingExits(runway);
        _manager = new TaxiGuidanceManager(_speech);
        _manager.BeginLandingRolloutNoGraph(Exit("C"), 90, runway, _exits, BaseLat, _along * Deg, new UserSettings(), graph,
            DispatchProxy.Create<IAirportDataProvider, EmptyProvider>(), "XXXX", Knots);
    }

    public void Dispose()
    {
        _manager.Dispose();
        SimClock.Override = null;
        TaxiSteeringTone.Headless = _headless;
    }

    private static TaxiPath Row(string name, double x1, double y1, double x2, double y2)
        => new() { Name = name, StartLon = x1 * Deg, StartLat = BaseLat + y1 * Deg, EndLon = x2 * Deg, EndLat = BaseLat + y2 * Deg };

    private LandingExit Exit(string name) => _exits.First(e => e.TaxiwayName == name);

    private void RollTo(double along)
    {
        for (; _along < along; _along += Knots * 0.5144 * 0.1, _now = _now.AddSeconds(0.1))
            _manager.UpdatePosition(BaseLat,_along * Deg, 90, 0, Knots);
    }

    [Fact]
    public void Slowing_down_early_takes_the_exit_before_the_planned_one()
    {
        RollTo(1450);
        Assert.Contains(_speech.All, s => s.StartsWith("Taking earlier exit, taxiway B"));
    }

    [Fact]
    public void An_exit_picked_on_the_roll_is_not_given_up_for_an_earlier_one()
    {
        _manager.UpdatePosition(BaseLat,_along * Deg, 90, 0, 60);
        Assert.True(_manager.TryRetargetActiveRolloutExit(Exit("C"), "09"));
        RollTo(1700);
        Assert.Contains(_speech.All, s => s.StartsWith("New exit, taxiway C"));
        Assert.DoesNotContain(_speech.All, s => s.Contains("earlier exit"));
    }

    [Fact]
    public void Picking_the_planned_exit_again_after_the_change_brings_it_back_for_good()
    {
        RollTo(1310);
        Assert.Contains(_speech.All, s => s.StartsWith("Taking earlier exit, taxiway B"));
        _speech.All.Clear();
        Assert.True(_manager.TryRetargetActiveRolloutExit(Exit("C"), "09"));
        _now = _now.AddSeconds(20);   // past the scan's own pause
        RollTo(1700);
        Assert.Contains(_speech.All, s => s.StartsWith("New exit, taxiway C"));
        Assert.DoesNotContain(_speech.All, s => s.Contains("earlier exit"));
    }
}
