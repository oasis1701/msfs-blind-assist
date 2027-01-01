using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Services;
using MSFSBlindAssist.Settings;
using MSFSBlindAssist.SimConnect;
using MSFSBlindAssist.SimConnect.IFly;
using MSFSBlindAssist.Tests.FirstOfficer;

namespace MSFSBlindAssist.Tests;

/// <summary>How hand fly mode ends with the autopilot: how it is said, and which engaged autopilot flies the aircraft.</summary>
public class HandFlyAutopilotEndTests
{
    private sealed class SpeechLog : ScreenReaderAnnouncer
    {
        public SpeechLog() : base(IntPtr.Zero) { }
        public List<(string Kind, string Text)> All { get; } = new();
        public override void Announce(string message) => All.Add((nameof(Announce), message));
        public override void AnnounceImmediate(string message) => All.Add((nameof(AnnounceImmediate), message));
    }

    private static (HandFlyManager, SpeechLog, List<bool>) Active()
    {
        var speech = new SpeechLog();
        var handFly = new HandFlyManager(speech);
        handFly.UpdateSettings(HandFlyFeedbackMode.AnnouncementsOnly, HandFlyWaveType.Sine, 0, false, false);   // no tone here
        handFly.Toggle();
        speech.All.Clear();
        var changes = new List<bool>();
        handFly.HandFlyModeActiveChanged += (_, on) => changes.Add(on);
        return (handFly, speech, changes);
    }

    // The engagement is said by the aircraft and then by BA ("350 feet. Autopilot engaged."), both queued: an interrupting
    // "Hand fly mode off" a second later cut them off.
    [Fact]
    public void Ended_by_the_autopilot_it_waits_its_turn_to_say_so()
    {
        var (handFly, speech, changes) = Active();
        handFly.EndForAutopilot();
        Assert.False(handFly.IsActive);
        Assert.Equal(new[] { ("Announce", "Hand fly mode off") }, speech.All);
        Assert.Equal(new[] { false }, changes);
        handFly.EndForAutopilot();   // off already
        Assert.Single(speech.All);
        Assert.Single(changes);
    }

    [Fact]
    public void Ended_by_the_key_it_says_so_at_once()
    {
        var (handFly, speech, changes) = Active();
        handFly.Toggle();
        Assert.Equal(new[] { ("AnnounceImmediate", "Hand fly mode off") }, speech.All);
        Assert.Equal(new[] { false }, changes);
    }

    // In CWS the pilot steers with the yoke, so hand fly goes on; the auto-engage still leaves a CWS autopilot alone.
    [Theory]
    [InlineData("MCP_annunCMD_A", true, true)]
    [InlineData("MCP_annunCMD_B", true, true)]
    [InlineData("MCP_annunCWS_A", true, false)]
    [InlineData("MCP_annunCWS_B", true, false)]
    [InlineData("MCP_annunLNAV", false, false)]
    public void On_the_PMDG_737_only_CMD_flies_the_aircraft(string lit, bool engaged, bool flying)
    {
        double Read(string field) => field == lit ? 1 : 0;
        Assert.Equal(engaged, PMDG737Definition.AutopilotEngagedIn(Read));
        Assert.Equal(flying, PMDG737Definition.AutopilotFlyingIn(Read));
        Assert.Null(PMDG737Definition.AutopilotFlyingIn(null));   // no snapshot yet
    }

    [Theory]
    [InlineData(IFlySdkOffsets.CMD_A_Switch_Status, true)]
    [InlineData(IFlySdkOffsets.CMD_B_Switch_Status, true)]
    [InlineData(IFlySdkOffsets.CWS_A_Switch_Status, false)]
    [InlineData(IFlySdkOffsets.CWS_B_Switch_Status, false)]
    public void On_the_iFly_737_only_CMD_flies_the_aircraft(int offset, bool flying)
    {
        var sdk = new byte[IFlySdkOffsets.StructSize];
        sdk[offset] = 2;   // released, light bright
        var snap = new IFlySdkSnapshot(sdk);
        Assert.True(IFly737MAXDefinition.AutopilotEngagedIn(snap));
        Assert.Equal(flying, IFly737MAXDefinition.AutopilotFlyingIn(snap));
        Assert.Null(IFly737MAXDefinition.AutopilotFlyingIn(null));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0.0)]
    [InlineData(1.0)]
    public void Elsewhere_an_engaged_autopilot_flies_the_aircraft(double? master)
    {
        var def = new HorizonSim787Definition();
        try
        {
            var sim = master is double v ? SeededSimConnectCache.With(("HS787_APMaster", v)) : SeededSimConnectCache.With();
            Assert.Equal(master is null ? null : master > 0.5, def.IsAutopilotFlying(sim));
        }
        finally { (def as IDisposable)?.Dispose(); }
    }

    /// <summary>The guide names the one aircraft on which hand fly never ends by itself; an aircraft added without an
    /// autopilot reading belongs beside it.</summary>
    [Fact]
    public void Only_the_757_cannot_say_whether_its_autopilot_is_engaged()
    {
        var mute = typeof(BaseAircraftDefinition).Assembly.GetTypes()
            .Where(t => !t.IsAbstract && t.IsSubclassOf(typeof(BaseAircraftDefinition))
                && t.GetMethod(nameof(IAircraftDefinition.IsAutopilotEngaged))!.DeclaringType == typeof(BaseAircraftDefinition))
            .Select(t => t.Name);
        Assert.Equal(new[] { nameof(BBS757Definition) }, mute);
    }
}
