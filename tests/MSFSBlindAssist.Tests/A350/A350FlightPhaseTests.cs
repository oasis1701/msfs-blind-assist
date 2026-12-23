using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.Aircraft.MD11;
using MSFSBlindAssist.Forms.A350;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>The FMS's flight phase said as it changes and shown in the main window's title, as the FlyByWire A320 and A380 do theirs
/// (the owner, 2026-11-21: "Yes, both"). On the A350 it is also the only word of a take-off that never left preflight: without SRS on
/// the roll the phase stays 1 for the whole flight (2026-10-30: no pause at T/D, no ACTIVATE APPR, the take-off's F speed kept).</summary>
public class A350FlightPhaseTests
{
    private long _now = 100_000;
    private readonly SpeechCapture _speech = new();
    private readonly HashSet<string> _muted = new(StringComparer.Ordinal);
    private readonly IniBuildsA350Definition _def;

    public A350FlightPhaseTests()
    {
        _def = new IniBuildsA350Definition
        {
            Clock = () => _now,
            Cached = (_, _) => null,
            IsMuted = key => _muted.Contains(key),
            ActiveBatches = _ => new[] { 0 },
        };
        _def.Attach(new SimConnectManager(IntPtr.Zero));
    }

    private void Phase(double value) => _def.ProcessSimVarUpdate(_def.KeyForInput(A350FlightPhase.Var), value, _speech);

    /// <summary>The deliveries after a connect or a flight load have settled (the seed gate's ceiling).</summary>
    private void Settled()
    {
        _def.OnContinuousBatchDelivered(0);
        _now += Md11SeedGate.CeilingMs;
        _def.OnContinuousBatchDelivered(0);
    }

    [Theory]
    [InlineData(1, "Preflight")]
    [InlineData(2, "Takeoff")]
    [InlineData(3, "Climb")]
    [InlineData(4, "Cruise")]
    [InlineData(5, "Descent")]
    [InlineData(6, "Approach")]
    [InlineData(9, "Go Around")]
    public void The_fms_phases_carry_the_flybywire_names(double value, string name) => Assert.Equal(name, A350FlightPhase.Name(value));

    [Theory]
    [InlineData(0)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(10)]
    public void A_value_the_fms_was_never_seen_on_has_no_name(double value) => Assert.Null(A350FlightPhase.Name(value));

    [Fact]
    public void A_change_of_phase_is_said_in_the_flybywire_words()
    {
        Phase(1);
        Settled();
        Phase(2);
        Phase(3);
        Assert.Equal(new[] { "Entering Takeoff phase", "Entering Climb phase" }, _speech.All);
    }

    [Fact]
    public void The_first_phase_read_is_the_baseline_and_a_repeat_says_nothing()
    {
        Settled();
        Phase(4);   // the first read of a flight joined in cruise
        Phase(4);
        Assert.Empty(_speech.All);
        Assert.Equal("Cruise", _def.CurrentFlightPhase);
    }

    [Fact]
    public void While_a_load_settles_the_phase_is_followed_unsaid()
    {
        Phase(4);
        Phase(1);   // the new flight's, delivered while the seed settles
        Assert.Empty(_speech.All);
        Settled();
        Phase(2);
        Assert.Equal(new[] { "Entering Takeoff phase" }, _speech.All);
    }

    [Fact]
    public void The_main_windows_title_takes_the_phase()
    {
        Assert.Null(_def.CurrentFlightPhase);
        Phase(1);
        Assert.Equal("Preflight", _def.CurrentFlightPhase);
        Settled();
        Phase(6);
        Assert.Equal("Approach", _def.CurrentFlightPhase);
    }

    [Fact]
    public void A_value_with_no_name_says_nothing_and_keeps_the_last_phase()
    {
        Phase(5);
        Settled();
        Phase(7);
        Assert.Empty(_speech.All);
        Assert.Equal("Descent", _def.CurrentFlightPhase);
    }

    [Fact]
    public void Its_monitor_manager_row_mutes_it_and_the_title_still_follows()
    {
        _muted.Add(A350FlightPhase.MuteKey);
        Phase(1);
        Settled();
        Phase(2);
        Assert.Empty(_speech.All);
        Assert.Equal("Takeoff", _def.CurrentFlightPhase);
    }

    [Fact]
    public void It_has_one_row_in_the_monitor_manager()
    {
        var rows = A350MonitorManagerForm.BuildRows(_def.GetVariables());
        Assert.Single(rows, r => r.Key == A350FlightPhase.MuteKey);
        Assert.Equal("FMS flight phase call-out", rows.Single(r => r.Key == A350FlightPhase.MuteKey).Label);
        Assert.DoesNotContain(A350FlightPhase.MuteKey, _def.GetVariables().Keys);
    }

    // The phase's variable keeps reaching the First Officer, which reads it for its flaps (A350StateEvaluator.FmsPhase).
    [Fact]
    public void The_variable_is_the_first_officers_own()
    {
        Assert.Equal(MSFSBlindAssist.FirstOfficer.A350.A350StateEvaluator.FmsPhase, A350FlightPhase.Var);
        Assert.True(_def.ProcessSimVarUpdate(_def.KeyForInput(A350FlightPhase.Var), 1, _speech));
    }
}
