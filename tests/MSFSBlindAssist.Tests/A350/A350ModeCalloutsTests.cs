using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.Aircraft.MD11;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>The FCU's speed, heading and altitude modes are said, managed or selected, as the A380's are (plan 28, D8).</summary>
public class A350ModeCalloutsTests
{
    private const string SpeedRow = "A350_FCU_SPD_KNOB_PUSH";
    private const string SpeedPull = "A350_FCU_SPD_KNOB_PULL";
    private const string SpeedKey = "A350_FCU_SPEED_MODE";

    private readonly SpeechCapture _speech = new();
    private readonly HashSet<string> _muted = new(StringComparer.Ordinal);
    private readonly Dictionary<string, double> _cache = new(StringComparer.Ordinal);
    private readonly IniBuildsA350Definition _def;
    private long _now;

    public A350ModeCalloutsTests()
    {
        _def = new IniBuildsA350Definition
        {
            Clock = () => _now,
            CanLand = _ => true,
            Send = (_, _) => { },
            ReRead = (_, _) => { },
            Delay = _ => new TaskCompletionSource().Task,
            ReadFresh = (_, _, _) => Task.FromResult<double?>(null),
            Cached = (_, key) => _cache.TryGetValue(key, out var v) ? v : null,
            IsMuted = key => _muted.Contains(key),
            ActiveBatches = _ => new[] { 0 },
        };
        _def.Attach(new SimConnectManager(IntPtr.Zero));
    }

    // ---- the pure call-out ----

    private static Func<string, string?> Reads(string? speed, string? heading = null, string? altitude = null) => row => row switch
    {
        "A350_FCU_SPD_KNOB_PUSH" => speed,
        "A350_FCU_HDG_KNOB_PUSH" => heading,
        "A350_FCU_ALT_KNOB_PUSH" => altitude,
        _ => null,
    };

    private static void Settle(A350ModeCallouts modes, string state, long now = 0)
    {
        modes.Observe(Reads(state), now);
        modes.Observe(Reads(state), now);
    }

    [Fact]
    public void A_mode_change_is_said_in_the_a380s_words()
    {
        var modes = new A350ModeCallouts();
        Settle(modes, "Selected");
        modes.Observe(Reads("Managed"), 10_000);
        Assert.Equal(new[] { (SpeedKey, "Speed Mode: Managed") }, modes.Observe(Reads("Managed"), 10_000));
        modes.Observe(Reads("Selected"), 20_000);
        Assert.Equal(new[] { (SpeedKey, "Speed Mode: Selected") }, modes.Observe(Reads("Selected"), 20_000));
    }

    [Fact]
    public void The_three_modes_use_their_own_words()
    {
        var modes = new A350ModeCallouts();
        modes.Observe(Reads("Selected", "Selected", "Selected"), 0);
        modes.Observe(Reads("Selected", "Selected", "Selected"), 0);
        modes.Observe(Reads("Managed", "Managed", "Managed"), 10_000);
        Assert.Equal(new[] { "Speed Mode: Managed", "Heading Mode: Managed", "Altitude Mode: Managed" },
            modes.Observe(Reads("Managed", "Managed", "Managed"), 10_000).Select(s => s.Said));
    }

    [Fact]
    public void The_first_read_is_silent()
    {
        var modes = new A350ModeCallouts();
        Assert.Empty(modes.Observe(Reads("Managed"), 0));
        Assert.Empty(modes.Observe(Reads("Managed"), 1000));
        Assert.Empty(modes.Observe(Reads("Managed"), 2000));
    }

    [Fact]
    public void One_read_alone_says_nothing()
    {
        var modes = new A350ModeCallouts();
        Settle(modes, "Selected");
        Assert.Empty(modes.Observe(Reads("Managed"), 10_000));
        Assert.Empty(modes.Observe(Reads("Selected"), 11_000));   // a flicker back: never taken
        Assert.Empty(modes.Observe(Reads("Selected"), 12_000));
    }

    [Fact]
    public void An_unread_state_decides_nothing()
    {
        var modes = new A350ModeCallouts();
        Assert.Empty(modes.Observe(Reads(null), 0));
        Assert.Empty(modes.Observe(Reads("Selected"), 1000));
        Assert.Empty(modes.Observe(Reads(null), 2000));          // unread between two reads: neither agrees nor disagrees
        Assert.Empty(modes.Observe(Reads("Selected"), 3000));    // the first taken: the baseline
        Assert.Empty(modes.Observe(Reads("Managed"), 10_000));
        Assert.Empty(modes.Observe(Reads(null), 11_000));
        Assert.Equal(new[] { "Speed Mode: Managed" }, modes.Observe(Reads("Managed"), 12_000).Select(s => s.Said));
    }

    // R24 (review of the owner fixes, 2026-11-25): the First Officer's own step line ("FCU speed: managed") is the one voice for its knob
    // press, so a change of that mode agreed within FirstOfficerPressQuietMs is taken silently; later, another mode, or a hold never
    // set, is said.
    [Theory]
    [InlineData(SpeedRow)]
    [InlineData(SpeedPull)]
    public void A_first_officer_knob_press_is_taken_silently(string row)
    {
        var modes = new A350ModeCallouts();
        Settle(modes, "Selected");
        modes.HoldFirstOfficerPress(row, 10_000);
        modes.Observe(Reads("Managed"), 11_000);
        Assert.Empty(modes.Observe(Reads("Managed"), 12_000));
        modes.Observe(Reads("Selected"), 20_000);
        Assert.Equal(new[] { "Speed Mode: Selected" }, modes.Observe(Reads("Selected"), 20_000).Select(s => s.Said));
    }

    [Fact]
    public void A_change_after_the_first_officers_hold_is_said()
    {
        var modes = new A350ModeCallouts();
        Settle(modes, "Selected");
        modes.HoldFirstOfficerPress(SpeedRow, 10_000);
        modes.Observe(Reads("Managed"), 10_000 + A350ModeCallouts.FirstOfficerPressQuietMs);
        Assert.Equal(new[] { "Speed Mode: Managed" },
            modes.Observe(Reads("Managed"), 10_000 + A350ModeCallouts.FirstOfficerPressQuietMs).Select(s => s.Said));
    }

    [Fact]
    public void The_first_officers_hold_on_one_knob_leaves_the_others()
    {
        var modes = new A350ModeCallouts();
        modes.Observe(Reads("Selected", "Selected"), 0);
        modes.Observe(Reads("Selected", "Selected"), 0);
        modes.HoldFirstOfficerPress(SpeedRow, 10_000);
        modes.Observe(Reads("Managed", "Managed"), 11_000);
        Assert.Equal(new[] { "Heading Mode: Managed" }, modes.Observe(Reads("Managed", "Managed"), 11_000).Select(s => s.Said));
    }

    [Fact]
    public void Reset_makes_the_next_state_a_baseline()
    {
        var modes = new A350ModeCallouts();
        Settle(modes, "Selected");
        modes.Reset();
        Assert.Empty(modes.Observe(Reads("Managed"), 10_000));
        Assert.Empty(modes.Observe(Reads("Managed"), 10_000));
    }

    // ---- through the definition ----

    private void Seed()
    {
        _def.OnSimContextReset();
        _def.ProcessSimVarUpdate("SIM_ON_GROUND", 1, _speech);   // a delivery: the announcer a batch end speaks with
        Batch(1000);                       // the first full cycle
        Batch(Md11SeedGate.CeilingMs);     // nothing of the A350's own moved: seeded at the ceiling
    }

    private void Batch(long ms)
    {
        _now += ms;
        _def.OnContinuousBatchDelivered(0);
    }

    private void SetSpeed(bool managed) => _cache[_def.KeyForInput("INI_MANAGED_SPEED")] = managed ? 1 : 0;

    private void Observed(int batches = 2)
    {
        for (int i = 0; i < batches; i++)
            Batch(1000);
    }

    [Fact]
    public void A_hotkey_press_is_said()
    {
        SetSpeed(false);
        Seed();
        Observed();
        Assert.Empty(_speech.All);
        SetSpeed(true);
        Assert.True(_def.PressRow(SpeedRow, new SimConnectManager(IntPtr.Zero), _speech, origin: A350PressOrigin.Hotkey));
        _speech.All.Clear();
        Observed();
        Assert.Equal(new[] { "Speed Mode: Managed" }, _speech.All);
    }

    // The owner, 2026-11-25 (F4): the knob buttons no longer carry the mode on their label, so a press from anywhere (a dialog, the
    // panel, a hotkey) hears the new mode once, in the mode call-out's words, and nothing else. The First Officer's own step line says
    // its press (R24): the call-out takes that change silently.
    [Theory]
    [InlineData(0, SpeedRow)]
    [InlineData(1, SpeedRow)]
    [InlineData(2, SpeedRow)]
    [InlineData(3, SpeedRow)]
    [InlineData(1, SpeedPull)]
    [InlineData(3, SpeedPull)]
    public void A_knob_press_from_anywhere_says_the_new_mode_once(int originIndex, string row)
    {
        var origin = new[] { A350PressOrigin.Panel, A350PressOrigin.Window, A350PressOrigin.Hotkey, A350PressOrigin.FirstOfficer }[originIndex];
        SetSpeed(row == SpeedPull);
        Seed();
        Observed();
        Assert.Empty(_speech.All);
        SetSpeed(row != SpeedPull);
        Assert.True(_def.PressRow(row, new SimConnectManager(IntPtr.Zero), _speech, origin: origin));
        Observed(4);
        if (origin == A350PressOrigin.FirstOfficer)
            Assert.Empty(_speech.All);
        else
            Assert.Equal(new[] { row == SpeedPull ? "Speed Mode: Selected" : "Speed Mode: Managed" }, _speech.All);
    }

    [Fact]
    public void A_push_that_changes_nothing_says_nothing()
    {
        SetSpeed(true);
        Seed();
        Observed();
        Assert.True(_def.PressRow(SpeedRow, new SimConnectManager(IntPtr.Zero), _speech, origin: A350PressOrigin.Window));
        Observed(4);
        Assert.Empty(_speech.All);
    }

    [Fact]
    public void A_muted_row_says_nothing()
    {
        _muted.Add(SpeedKey);
        SetSpeed(false);
        Seed();
        Observed();
        SetSpeed(true);
        Observed();
        Assert.Empty(_speech.All);
        _muted.Clear();
        SetSpeed(false);   // unmuted again: the muted change was still taken, so this one is news
        Observed();
        Assert.Equal(new[] { "Speed Mode: Selected" }, _speech.All);
    }

    [Fact]
    public void A_flight_load_makes_the_next_state_a_baseline()
    {
        SetSpeed(false);
        Seed();
        Observed();
        SetSpeed(true);
        _def.OnSimContextReset();
        _def.ProcessSimVarUpdate("SIM_ON_GROUND", 1, _speech);
        Batch(1000);
        Batch(Md11SeedGate.CeilingMs);
        Observed();
        Assert.Empty(_speech.All);
    }

    [Fact]
    public void The_three_rows_are_in_ctrl_m()
    {
        Assert.Equal(
            new[] { ("A350_FCU_SPEED_MODE", "Speed Mode"), ("A350_FCU_HEADING_MODE", "Heading Mode"), ("A350_FCU_ALTITUDE_MODE", "Altitude Mode") },
            A350CalloutRows.Fcu);
        Assert.All(A350CalloutRows.Fcu, row => Assert.Contains(row, A350CalloutRows.All));
    }
}
