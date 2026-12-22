using MSFSBlindAssist.Aircraft.Citation680;
using MSFSBlindAssist.Services;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// C680-BUGS "Yaw damper on the ground blocks rudder steering": "Yaw damper on, rudder won't steer" once per roll
/// (3 kt or more) or touchdown with the YD on, re-armed when the YD goes off, the aircraft is airborne or it slows
/// below 1 kt ([C680-50]).
/// </summary>
public class C680AnnounceYawDamperTests
{
    private static readonly SkywardC680Definition Def = new();
    private static readonly Dictionary<string, SimVarDefinition> Vars = Def.GetVariables();

    [Fact]
    public void TheLineIsTheAgreedWords()
        => Assert.Equal("Yaw damper on, rudder won't steer", C680YawDamperGround.Line);

    [Fact]
    public void ARollWithTheYdOnSaysItOnce()
    {
        var t = new C680YawDamperGround();
        Assert.False(t.Feed(true, true, 0));     // parked, YD on: nothing yet
        Assert.False(t.Feed(true, true, 2));     // creeping below 3 kt
        Assert.True(t.Feed(true, true, 3));      // rolling
        Assert.False(t.Feed(true, true, 8));
        Assert.False(t.Feed(true, true, 15));
        Assert.False(t.Feed(true, true, 2));     // slowing, still above 1 kt: same roll
        Assert.False(t.Feed(true, true, 5));
    }

    [Fact]
    public void StoppingReArmsSoTheNextRollSaysItAgain()
    {
        var t = new C680YawDamperGround();
        Assert.True(t.Feed(true, true, 10));
        Assert.False(t.Feed(true, true, 0.5));   // stopped (holding short)
        Assert.False(t.Feed(true, true, 2));
        Assert.True(t.Feed(true, true, 4));
    }

    [Fact]
    public void TheYdOffIsSilentAndReArms()
    {
        var t = new C680YawDamperGround();
        Assert.False(t.Feed(false, true, 10));   // YD off: never said
        Assert.False(t.Feed(false, true, 20));
        Assert.True(t.Feed(true, true, 20));     // YD back on while rolling: said
        Assert.False(t.Feed(false, true, 20));   // off again
        Assert.True(t.Feed(true, true, 20));     // and on again: said again
    }

    [Fact]
    public void ATouchdownWithTheYdOnSaysItOnceAndFlightIsSilent()
    {
        var t = new C680YawDamperGround();
        Assert.False(t.Feed(true, false, 140));  // airborne: never
        Assert.False(t.Feed(true, false, 120));
        Assert.True(t.Feed(true, true, 110));    // touchdown
        Assert.False(t.Feed(true, true, 80));    // the rollout: the same landing
        Assert.False(t.Feed(true, true, 20));
    }

    [Fact]
    public void ATouchdownIsSaidEvenBelowTheRollSpeed()
    {
        var t = new C680YawDamperGround();
        t.Feed(true, false, 2);
        Assert.True(t.Feed(true, true, 2));
    }

    [Fact]
    public void ATouchdownWithTheYdOffIsSilent()
    {
        var t = new C680YawDamperGround();
        t.Feed(false, false, 120);
        Assert.False(t.Feed(false, true, 110));
        Assert.False(t.Feed(false, true, 60));
    }

    [Fact]
    public void ResetForgetsTheTouchdownEdgeAndReArms()
    {
        var t = new C680YawDamperGround();
        Assert.True(t.Feed(true, true, 10));
        t.Reset();
        Assert.True(t.Feed(true, true, 10));
        t.Reset();
        Assert.False(t.Feed(true, true, 2));     // first sample after a reset: on the ground, no edge, below roll speed
    }

    [Fact]
    public void TheLineHasItsOwnCtrlMRowOnBothSimulators()
    {
        var row = Vars[SkywardC680Definition.YawDamperGroundKey];
        Assert.Equal("Yaw damper on the ground", row.DisplayName);
        Assert.True(row.IsAnnounced && row.UpdateFrequency == UpdateFrequency.Continuous && row.ExcludeFromBatch);
        foreach (var sim in new[] { "FS2020", "FS2024" })
        {
            var def = new SkywardC680Definition();
            def.AttachSimVersion(() => sim);
            Assert.Contains(SkywardC680Definition.YawDamperGroundKey,
                MonitorRowBuilder.Build(def.MonitorVariables()).Select(r => r.Key));
        }
    }

    /// <summary>The three rows it is judged from exist and are in the batch, so the cache holds them.</summary>
    [Fact]
    public void ItReadsTheYdRowAndTheBaseGroundRows()
    {
        foreach (var key in new[] { SkywardC680Definition.YawDamperKey, SkywardC680Definition.OnGroundKey, SkywardC680Definition.GroundSpeedKey })
        {
            Assert.True(Vars.TryGetValue(key, out var d), key);
            Assert.True(d!.UpdateFrequency == UpdateFrequency.Continuous && d.IsAnnounced && !d.ExcludeFromBatch, key);
        }
        Assert.Equal("AUTOPILOT YAW DAMPER", Vars[SkywardC680Definition.YawDamperKey].Name);
        Assert.Equal("SIM ON GROUND", Vars[SkywardC680Definition.OnGroundKey].Name);
        Assert.Equal("GROUND VELOCITY", Vars[SkywardC680Definition.GroundSpeedKey].Name);
    }
}
