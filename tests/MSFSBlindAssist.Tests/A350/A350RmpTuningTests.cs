using System.Globalization;
using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>
/// D4 (plan 28, task 8): each RMP's tuning panel tunes. A typed standby frequency presses that RMP's own keys (the VHF page, a fresh
/// entry on the line, the six digits, the line's key), 150 ms apart, and reads the RMP's screen back; a swap presses the VHF page and
/// the line's activation key. One tune or swap from the panel at a time; the stock mirrors' call-outs are the tune's echo.
/// </summary>
public class A350RmpTuningTests
{
    private long _now = 100_000;
    private readonly SpeechCapture _speech = new();
    private readonly List<string> _sent = new();
    private readonly Dictionary<string, double> _cache = new(StringComparer.Ordinal);
    private readonly SimConnectManager _sim = new(IntPtr.Zero);

    /// <summary>The RMP screens the definition reads, by RMP; none when absent.</summary>
    private readonly Dictionary<int, IReadOnlyList<RmpLine>> _screens = new();

    private IniBuildsA350Definition Definition(Func<int, Task>? delay = null)
    {
        var def = new IniBuildsA350Definition
        {
            Clock = () => _now,
            CanLand = _ => true,
            Send = (_, rpn) => _sent.Add(rpn),
            ReRead = (_, _) => { },
            Delay = delay ?? (_ => Task.CompletedTask),
            ReadFresh = (_, _, _) => Task.FromResult<double?>(null),
            Cached = (_, key) => _cache.TryGetValue(key, out var v) ? v : null,
            IsMuted = _ => false,
            ActiveBatches = _ => new[] { 0 },
            RmpScreenRead = rmp => Task.FromResult(_screens.TryGetValue(rmp, out var lines) ? lines : null),
        };
        def.Attach(_sim);
        _ = def.GetVariables();
        return def;
    }

    private static RmpLine Vhf(int line, string active, string standby) => new($"VHF{line}: active {active}, white; standby {standby}, cyan");

    private bool Type(IniBuildsA350Definition def, string key, string text) =>
        def.HandleUITypedText(key, text, def.GetVariables()[key], _sim, _speech);

    private static async Task Settled(Func<bool> done)
    {
        for (int i = 0; i < 200 && !done(); i++)
            await Task.Delay(5);
    }

    [Fact]
    public void A_tune_starts_from_the_vhf_page_with_a_fresh_entry()
    {
        Assert.Equal(new[] { "VHF", "CLR", "CLR", "CLR", "CLR", "CLR", "CLR", "CLR", "CLR", "LSK2", "1", "2", "1", "9", "0", "0", "LSK2" },
            A350Rmp.ComTuningKeys(121_900_000, false, 2));
    }

    // Live 2026-12-26: two keys of one entry fell into one slow frame, and the aircraft took the line's key before the last digit.
    [Fact]
    public async Task Each_key_of_a_tune_goes_once_the_aircraft_took_the_one_before()
    {
        var def = Definition();
        int asks = 0;
        def.RmpKeyTaken = (_, rmp, key) =>
        {
            Assert.Equal(A350Rmp.Press(2, key), _sent[^1]);   // the last key sent is the one asked for, and nothing goes before its answer
            Assert.Equal(2, rmp);
            return Task.FromResult<bool?>(++asks % 3 == 0);
        };
        Assert.True(Type(def, A350RmpTuning.StandbyKey(2, 1), "118.705"));
        await Settled(() => _speech.All.Count > 0);
        var keys = A350Rmp.ComTuningKeys(118_705_000, false, 1);
        Assert.Equal(keys.Select(k => A350Rmp.Press(2, k)), _sent);
        Assert.Equal(3 * keys.Count, asks);
    }

    // A key it never takes ends the run: the line's key would load a frequency short of a digit.
    [Fact]
    public async Task A_tune_whose_key_is_not_taken_loads_nothing()
    {
        var def = Definition();
        _screens[2] = new[] { Vhf(1, "118.750", "118___") };   // what stands: the half-typed entry, no frequency to read back
        def.RmpKeyTaken = (_, _, key) => Task.FromResult<bool?>(key != "7");
        Assert.True(Type(def, A350RmpTuning.StandbyKey(2, 1), "118.705"));
        await Settled(() => _speech.All.Count > 0);
        Assert.Equal(A350Rmp.Press(2, "7"), _sent[^1]);
        // Never "sent to VHF 1", and the RMP was read (review 2026-12-26).
        Assert.Equal("118.705 not set on VHF 1: the aircraft is not taking the RMP's keys", Assert.Single(_speech.All));
    }

    // An activation key it never takes leaves the active alone; a swap says so of the active.
    [Fact]
    public async Task A_swap_whose_key_is_not_taken_says_the_keys_were_not_taken()
    {
        var def = Definition();
        def.RmpKeyTaken = (_, _, key) => Task.FromResult<bool?>(key != "ADK1");
        Assert.True(def.HandleUIVariableSet(A350RmpTuning.SwapKey(2, 1), 1, def.GetVariables()[A350RmpTuning.SwapKey(2, 1)], _sim, _speech));
        await Settled(() => _speech.All.Count > 0);
        Assert.Equal("VHF 1 not swapped: the aircraft is not taking the RMP's keys", Assert.Single(_speech.All));
    }

    // Second review 2026-12-26: the Surroundings window said "did not report back after tuning 118.705", as if it had been tuned.
    [Fact]
    public async Task A_surroundings_tune_whose_key_is_not_taken_says_why_and_the_next_one_forgets_it()
    {
        var def = Definition();
        def.RmpKeyTaken = (_, _, key) => Task.FromResult<bool?>(key != "7");
        Assert.Null(await def.TuneCom1Own(_sim, 118_705_000, false)!);
        Assert.Equal(A350Rmp.Press(1, "7"), _sent[^1]);
        Assert.Equal("118.705 not set on VHF 1: the aircraft is not taking the RMP's keys", def.OwnComTuningFailure);
        await def.TuneCom1Own(_sim, 121_900_000, false)!;
        Assert.Null(def.OwnComTuningFailure);
    }

    // Second review 2026-12-26: one ask with no answer (a simulator standing still for a second) sent the rest at the fixed pace, into the
    // one update that takes the line's key before the last digit. Asked before, it is asked again; too long, the key counts as not taken.
    [Theory]
    [InlineData(A350Rmp.UnansweredAsks - 1, true)]
    [InlineData(A350Rmp.UnansweredAsks, false)]
    public async Task An_ask_unanswered_in_the_middle_of_an_entry_is_asked_again(int unanswered, bool loads)
    {
        var def = Definition();
        int asks = 0;
        def.RmpKeyTaken = (_, _, key) => Task.FromResult<bool?>(key == "7" && asks++ < unanswered ? null : true);
        Assert.True(Type(def, A350RmpTuning.StandbyKey(2, 1), "118.705"));
        await Settled(() => _speech.All.Count > 0);
        Assert.Equal(A350Rmp.Press(2, loads ? "LSK1" : "7"), _sent[^1]);
        Assert.Equal(loads ? unanswered + 1 : unanswered, asks);
    }

    // A tune of 17 keys outlasts the echo's window when each waits for its frame: the radio call-out then said the standby beside the
    // read-back (review 2026-12-26). The window is armed again at each key.
    [Fact]
    public async Task The_stock_mirror_stays_the_tunes_echo_however_long_its_keys_take()
    {
        var def = Definition(ms => { _now += ms; return Task.CompletedTask; });
        long start = _now;
        int asks = 0, lapsed = 0;
        def.RmpKeyTaken = (_, _, _) =>
        {
            if (!def.WindowEchoActive(A350RadioCallouts.StandbyKey(1))) lapsed++;
            return Task.FromResult<bool?>(++asks % 10 == 0);   // some 400 ms a key
        };
        Assert.True(Type(def, A350RmpTuning.StandbyKey(2, 1), "118.705"));
        await Settled(() => _speech.All.Count > 0);
        Assert.True(_now - start > 2 * IniBuildsA350Definition.WindowEchoMs);
        Assert.Equal(0, lapsed);
    }

    // Where the state cannot be read the keys go at the fixed pace, as before, and are not asked for again in that run.
    [Fact]
    public async Task Where_a_key_cannot_be_asked_for_a_tune_keeps_its_pace()
    {
        var waits = new List<int>();
        var def = Definition(ms => { waits.Add(ms); return Task.CompletedTask; });
        int asks = 0;
        def.RmpKeyTaken = (_, _, _) => { asks++; return Task.FromResult<bool?>(null); };
        Assert.True(Type(def, A350RmpTuning.StandbyKey(2, 1), "118.705"));
        await Settled(() => _speech.All.Count > 0);
        var keys = A350Rmp.ComTuningKeys(118_705_000, false, 1);
        Assert.Equal(keys.Select(k => A350Rmp.Press(2, k)), _sent);
        Assert.Equal(1, asks);
        Assert.Equal(keys.Count, waits.Count(ms => ms == A350Rmp.KeyGapMs));
    }

    [Fact]
    // Final review M6: a swap starts from a fresh entry too, so a half-typed entry left on the RMP is never activated by it.
    public async Task A_swap_presses_the_vhf_page_a_fresh_entry_and_the_lines_activation_key()
    {
        var swapKeys = new[] { "VHF" }.Concat(Enumerable.Repeat("CLR", A350RmpEntry.ClearPresses)).Concat(new[] { "LSK2", "ADK2" }).ToArray();
        Assert.Equal(swapKeys, A350Rmp.SwapKeys(2));

        _cache[A350RadioCallouts.ActiveKey(2)] = 118.0;
        _cache[A350RadioCallouts.StandbyKey(2)] = 121.9;
        _screens[3] = new[] { Vhf(2, "121.900", "118.000") };
        var def = Definition();
        string key = A350RmpTuning.SwapKey(3, 2);
        Assert.True(def.HandleUIVariableSet(key, 1, def.GetVariables()[key], _sim, _speech));
        await Settled(() => _speech.All.Count > 0);
        Assert.Equal(swapKeys.Select(k => A350Rmp.Press(3, k)), _sent);
        Assert.Equal(new[] { "VHF 2 active 121.900" }, _speech.All);
    }

    // Deferred 11, wider: while a Surroundings tune runs, a panel tune on any RMP is refused (the radio is shared: a tune of VHF 1
    // from RMP 2 could replace the standby the Surroundings tune is about to swap in).
    [Fact]
    public void A_panel_tune_waits_for_a_surroundings_tune_on_any_rmp()
    {
        var def = Definition(_ => new TaskCompletionSource().Task);   // the Surroundings tune waits at its first gap
        _ = def.TuneCom1Own(_sim, 121_900_000, true);
        Assert.Single(_sent);
        foreach (int rmp in new[] { 1, 2, 3 })
            Assert.True(Type(def, A350RmpTuning.StandbyKey(rmp, 1), "118.1"));
        string swap = A350RmpTuning.SwapKey(2, 1);
        Assert.True(def.HandleUIVariableSet(swap, 1, def.GetVariables()[swap], _sim, _speech));
        Assert.Single(_sent);
        Assert.Equal(Enumerable.Repeat(IniBuildsA350Definition.TuningInProgress, 4), _speech.All);
    }

    [Fact]
    public async Task A_surroundings_tune_that_ends_frees_the_panels()
    {
        var def = Definition();
        Assert.Null(await def.TuneCom1Own(_sim, 121_900_000, false)!);
        _sent.Clear();
        Assert.True(Type(def, A350RmpTuning.StandbyKey(2, 1), "118.1"));
        await Settled(() => _speech.All.Count > 0);
        Assert.Equal(A350Rmp.ComTuningKeys(118_100_000, false, 1).Select(k => A350Rmp.Press(2, k)), _sent);
    }

    // Review of PR 392: the other way round nothing was refused. A panel's tune of VHF 1 on RMP 2 went on while the Surroundings
    // window's loaded the same shared standby, and its swap then made the panel's frequency active.
    [Fact]
    public async Task A_surroundings_tune_is_refused_while_a_panel_tunes()
    {
        var gate = new TaskCompletionSource();
        var def = Definition(_ => gate.Task);
        Assert.Null(def.OwnComTuningRefusal(_sim));
        Assert.True(Type(def, A350RmpTuning.StandbyKey(2, 1), "118.1"));
        Assert.Equal(IniBuildsA350Definition.TuningInProgress, def.OwnComTuningRefusal(_sim));
        gate.SetResult();
        await Settled(() => _speech.All.Count > 0);
        Assert.Null(def.OwnComTuningRefusal(_sim));
    }

    // Review of PR 392: with no way to write to the aircraft every key was dropped, one gap after the other, and the radio was blamed.
    [Fact]
    public void A_surroundings_tune_that_cannot_reach_the_aircraft_is_refused_at_once()
    {
        var def = Definition();
        def.CanLand = _ => false;
        Assert.Equal("COM 1 unavailable", def.OwnComTuningRefusal(_sim));
        Assert.Null(new FlyByWireA320Definition().OwnComTuningRefusal(_sim));
    }

    // Deferred 12: a tune that throws says what it can, never nothing.
    [Fact]
    public async Task A_tune_that_fails_says_it_was_sent_and_not_read()
    {
        var def = Definition();
        def.Send = (_, _) => throw new InvalidOperationException("no sim");
        Assert.True(Type(def, A350RmpTuning.StandbyKey(1, 2), "121.9"));
        await Settled(() => _speech.All.Count > 0);
        Assert.Equal(new[] { "121.900 sent to VHF 2. The RMP could not be read." }, _speech.All);

        _speech.All.Clear();
        string swap = A350RmpTuning.SwapKey(1, 3);
        Assert.True(def.HandleUIVariableSet(swap, 1, def.GetVariables()[swap], _sim, _speech));
        await Settled(() => _speech.All.Count > 0);
        Assert.Equal(new[] { "VHF 3 swap sent. The RMP could not be read." }, _speech.All);
    }

    // Deferred 14: an open RMP window is told which RMP a panel or the Surroundings window tuned (its CLR presses emptied that RMP's
    // entry), so it drops its own record of a half-typed entry there.
    [Fact]
    public void A_tune_tells_the_rmp_window_which_rmp_it_cleared()
    {
        var def = Definition(_ => new TaskCompletionSource().Task);
        var told = new List<int>();
        def.RmpTuned += told.Add;
        Assert.True(Type(def, A350RmpTuning.StandbyKey(3, 1), "121.9"));
        Assert.Equal(new[] { 3 }, told);

        var other = Definition(_ => new TaskCompletionSource().Task);
        other.RmpTuned += told.Add;
        _ = other.TuneCom1Own(_sim, 121_900_000, false);
        Assert.Equal(new[] { 3, 1 }, told);
    }

    [Theory]
    [InlineData("121.9", "en-US", 121_900_000)]
    [InlineData("121.900", "en-US", 121_900_000)]
    [InlineData("121900", "en-US", 121_900_000)]
    [InlineData("21900", "en-US", 121_900_000)]
    [InlineData("121", "en-US", 121_000_000)]
    [InlineData("121,9", "de-DE", 121_900_000)]
    [InlineData("118.005", "en-US", 118_005_000)]
    [InlineData("136.990", "sv-SE", 136_990_000)]
    // Ruling R12 (final review M7): digits alone are read as the RMP's own keypad reads them, padded with zeros on the right to
    // six, with a leading 1 put in front when that alone is out of the band.
    [InlineData("219", "en-US", 121_900_000)]
    [InlineData("1219", "en-US", 121_900_000)]
    [InlineData("12190", "en-US", 121_900_000)]
    [InlineData("185", "en-US", 118_500_000)]
    [InlineData("1850", "en-US", 118_500_000)]
    [InlineData("18500", "en-US", 118_500_000)]
    [InlineData("12190", "de-DE", 121_900_000)]
    [InlineData("21900", "sv-SE", 121_900_000)]
    // Ruling R25 as amended (the RMP's keypad measured 2026-11-26): two digits or more; three or more are tried as typed first, two
    // only with a 1, then 11, in front, as the keypad completes 8 7 to 118.700 and takes 12 not at all.
    [InlineData("87", "en-US", 118_700_000)]
    [InlineData("875", "en-US", 118_750_000)]
    [InlineData("90", "en-US", 119_000_000)]
    [InlineData("36", "en-US", 136_000_000)]
    [InlineData("18", "en-US", 118_000_000)]
    [InlineData("19", "en-US", 119_000_000)]
    [InlineData("20", "en-US", 120_000_000)]
    [InlineData("80", "en-US", 118_000_000)]
    [InlineData("120", "en-US", 120_000_000)]
    [InlineData("87", "de-DE", 118_700_000)]
    public void A_typed_frequency_is_read_in_every_form(string typed, string culture, int expectedHz)
    {
        var was = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            Assert.True(A350RmpTuning.TryParseFrequency(typed, out int hz), typed);
            Assert.Equal(expectedHz, hz);
        }
        finally
        {
            CultureInfo.CurrentCulture = was;
        }
    }

    [Fact]
    public void A_frequency_out_of_band_is_refused()
    {
        // "1219" was refused before ruling R12, and "87" before ruling R25; the RMP's keypad reads them as 121.900 and 118.700, and so
        // does the field now. 12 and 13 the keypad does not take (measured 2026-11-26), 77 and 37 it refuses.
        foreach (var typed in new[] { "108.5", "137", "abc", "", "136.995", "117.999", "1219000", "1234567", "-121.9", "121.9.0", "7", "77",
                     "37", "12", "13", "99999", "1" })
            Assert.False(A350RmpTuning.TryParseFrequency(typed, out _), typed);

        var def = Definition();
        Assert.True(Type(def, A350RmpTuning.StandbyKey(1, 1), "137"));   // claimed: never MainForm's generic write
        Assert.Equal(new[] { A350RmpTuning.RangeRefusal }, _speech.All);
        Assert.Equal("Enter a frequency from 118.000 to 136.990", A350RmpTuning.RangeRefusal);
        Assert.Empty(_sent);
    }

    [Fact]
    public async Task The_keys_go_to_the_panels_own_rmp()
    {
        _cache[A350RadioCallouts.StandbyKey(1)] = 118.0;
        _screens[2] = new[] { Vhf(1, "122.800", "121.900") };
        var gaps = new List<int>();
        var def = Definition(ms => { gaps.Add(ms); return Task.CompletedTask; });
        Assert.True(Type(def, A350RmpTuning.StandbyKey(2, 1), "121.9"));
        await Settled(() => _speech.All.Count > 0);
        Assert.Equal(A350Rmp.ComTuningKeys(121_900_000, false, 1).Select(k => A350Rmp.Press(2, k)), _sent);
        Assert.All(_sent, rpn => Assert.EndsWith("_2_Set)", rpn));
        Assert.Equal(A350Rmp.KeyGapMs, gaps[1]);   // after the wait before the ask: the test's sim cannot be asked
        Assert.Equal(new[] { "VHF 1 standby 121.900" }, _speech.All);   // the read-back, once
    }

    [Fact]
    public void The_read_back_says_the_standby_or_that_it_is_unchanged()
    {
        Assert.Equal("VHF 2 standby 121.900", A350RmpTuning.ReadBack(2, false, 121_900_000, 118_000_000, 121_900_000));
        Assert.Equal("VHF 1 active 121.900", A350RmpTuning.ReadBack(1, true, 121_900_000, 118_000_000, 121_900_000));
        Assert.Equal("121.900: standby unchanged. VHF 2 standby 118.000",
            A350RmpTuning.ReadBack(2, false, 121_900_000, 118_000_000, 118_000_000));
        Assert.Equal("121.900 sent to VHF 2. The RMP could not be read.", A350RmpTuning.ReadBack(2, false, 121_900_000, 118_000_000, null));
        var was = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("sv-SE");
            Assert.Equal("124.850: standby unchanged. VHF 3 standby 118.005",
                A350RmpTuning.ReadBack(3, false, 124_850_000, 118_005_000, 118_005_000));
        }
        finally
        {
            CultureInfo.CurrentCulture = was;
        }
    }

    [Fact]
    public void An_unknown_before_never_says_unchanged()
    {
        Assert.Equal("121.900: not taken. VHF 3 standby 118.000", A350RmpTuning.ReadBack(3, false, 121_900_000, null, 118_000_000));
        Assert.Equal("121.900: not taken. VHF 2 standby 121.950",
            A350RmpTuning.ReadBack(2, false, 121_900_000, 118_000_000, 121_950_000));   // neither asked nor before
        Assert.Equal("121.900: not taken. VHF 1 active 118.000", A350RmpTuning.ReadBack(1, true, 121_900_000, null, 118_000_000));
        Assert.Equal("121.900: not taken. VHF 2 active 118.000", A350RmpTuning.SwapReadBack(2, 121_900_000, null, 118_000_000));
        Assert.Equal("121.900: active unchanged. VHF 2 active 118.000", A350RmpTuning.SwapReadBack(2, 121_900_000, 118_000_000, 118_000_000));
        var was = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            Assert.Equal("124.850: not taken. VHF 3 standby 118.005", A350RmpTuning.ReadBack(3, false, 124_850_000, null, 118_005_000));
        }
        finally
        {
            CultureInfo.CurrentCulture = was;
        }
    }

    [Fact]
    public void A_second_tune_before_the_first_ends_is_refused()
    {
        var def = Definition(_ => new TaskCompletionSource().Task);   // the first tune waits at its first gap
        Assert.True(Type(def, A350RmpTuning.StandbyKey(1, 2), "121.9"));
        Assert.Single(_sent);
        Assert.True(Type(def, A350RmpTuning.StandbyKey(1, 3), "118.1"));
        string swap = A350RmpTuning.SwapKey(1, 1);
        Assert.True(def.HandleUIVariableSet(swap, 1, def.GetVariables()[swap], _sim, _speech));
        Assert.Single(_sent);   // nothing sent for either
        Assert.Equal(new[] { IniBuildsA350Definition.TuningInProgress, IniBuildsA350Definition.TuningInProgress }, _speech.All);
        Assert.Equal("Tuning in progress, press Enter again when it finishes", IniBuildsA350Definition.TuningInProgress);
    }

    [Fact]
    public async Task A_tune_that_ends_frees_the_panel_for_the_next()
    {
        var def = Definition();
        Assert.True(Type(def, A350RmpTuning.StandbyKey(1, 2), "121.9"));
        await Settled(() => _speech.All.Count > 0);
        Assert.Equal(new[] { "121.900 sent to VHF 2. The RMP could not be read." }, _speech.All);
        _sent.Clear();
        Assert.True(Type(def, A350RmpTuning.StandbyKey(1, 2), "118.1"));
        await Settled(() => _speech.All.Count > 1);
        Assert.Equal(A350Rmp.ComTuningKeys(118_100_000, false, 2).Select(k => A350Rmp.Press(1, k)), _sent);
    }

    [Fact]
    public void The_mirrors_own_call_out_stays_quiet_after_a_tune()
    {
        var def = Definition(_ => new TaskCompletionSource().Task);
        _cache[A350RadioCallouts.ActiveKey(2)] = 122.8;
        _cache[A350RadioCallouts.StandbyKey(2)] = 123.45;
        _now += 1000;
        def.OnContinuousBatchDelivered(0);
        _now += MSFSBlindAssist.Aircraft.MD11.Md11SeedGate.CeilingMs;
        def.OnContinuousBatchDelivered(0);
        Assert.True(def.ProcessSimVarUpdate(A350RadioCallouts.StandbyKey(2), 123.45, _speech));   // the call-out's baseline

        Assert.True(Type(def, A350RmpTuning.StandbyKey(2, 2), "121.9"));
        Assert.True(def.ProcessSimVarUpdate(A350RadioCallouts.StandbyKey(2), 121.9, _speech));
        Assert.Empty(_speech.All);
        _now += IniBuildsA350Definition.WindowEchoMs + 1;
        Assert.True(def.ProcessSimVarUpdate(A350RadioCallouts.StandbyKey(2), 124.85, _speech));   // a change from elsewhere still speaks
        Assert.Equal(new[] { "VHF 2 standby 124.850" }, _speech.All);
    }

    [Fact]
    public void The_surroundings_tune_is_unchanged()
    {
        var clear = Enumerable.Repeat("CLR", 8);
        Assert.Equal(new[] { "VHF" }.Concat(clear).Concat(new[] { "LSK1", "1", "1", "8", "7", "0", "0", "LSK1", "ADK1" }),
            A350Rmp.ComTuningKeys(118_700_000, true));
        Assert.Equal(new[] { "VHF" }.Concat(clear).Concat(new[] { "LSK1", "1", "1", "8", "7", "0", "0", "LSK1" }),
            A350Rmp.ComTuningKeys(118_700_000, false));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(117.5)]
    public void A_frequency_line_out_of_the_band_reads_not_available(double mhz)
    {
        var was = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            var def = new IniBuildsA350Definition();
            Assert.True(def.TryGetDisplayOverride(A350RadioCallouts.ActiveKey(1), mhz, out var shown));
            Assert.Equal("not available", shown);
            Assert.True(def.TryGetDisplayOverride(A350RadioCallouts.StandbyKey(2), 121.9, out shown));
            Assert.Equal("121.900", shown);
        }
        finally
        {
            CultureInfo.CurrentCulture = was;
        }
    }
}
