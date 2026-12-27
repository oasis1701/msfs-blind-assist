using System.Globalization;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>The display reconfiguration call-out (plan v2-06 Task 2): a display that moved to another unit without the pilot's own
/// press, and a unit that failed or went off, said once. Pure: the comparer of successive unit readings
/// (<see cref="A350UnitChangeCallout.Observe"/>) and the wiring that mutes it (<see cref="A350UnitChangeCallout.Feed"/>).</summary>
public class A350UnitChangeCalloutTests
{
    private static readonly DateTime T0 = new(2026, 12, 19, 12, 0, 0, DateTimeKind.Utc);

    private const int Off = 0, Starting = 1, On = 2, Failed = 3;
    private const int Blank = 9;

    // Unit numbers: 1 captain's outer, 2 captain's inner, 3 center upper, 4 center lower, 5 first officer's inner, 6 first officer's outer.
    // Display types: 1 captain's PFD, 2 first officer's PFD, 3 captain's ND, 4 first officer's ND, 5 EWD, 6 SD, 7 captain's MFD, 8 first
    // officer's MFD, 9 blank.
    private static A350UnitFacts Unit(int duType, int state, int left, int right) =>
        new(duType * 1000, duType, state, left, right, left * 10, right * 10);

    /// <summary>The cockpit on the ground, every unit in one state, each showing its home displays.</summary>
    private static List<A350UnitFacts> Cockpit(int state = On) => new()
    {
        Unit(1, state, Blank, Blank), Unit(2, state, 1, 3), Unit(3, state, 5, 6), Unit(4, state, 7, 8), Unit(5, state, 4, 2), Unit(6, state, Blank, Blank),
    };

    private static List<A350UnitFacts> With(List<A350UnitFacts> facts, params A350UnitFacts[] replacing)
    {
        var list = facts.ToList();
        foreach (var unit in replacing) list[list.FindIndex(f => f.Type == unit.Type)] = unit;
        return list;
    }

    private static readonly Func<DateTime?> NoPress = () => null;

    /// <summary>Feeds the readings one after another, half a second apart, and returns what the last said.</summary>
    private static IReadOnlyList<string> Observe(A350UnitChangeCallout callout, List<A350UnitFacts> facts, DateTime at, Func<DateTime?>? press = null) =>
        callout.Observe(facts, at, press ?? NoPress);

    /// <summary>The baseline, then the change read twice (the second reading is the one that agrees): what that second reading says.</summary>
    private static IReadOnlyList<string> Change(List<A350UnitFacts> before, List<A350UnitFacts> after, Func<DateTime?>? press = null,
        A350UnitChangeCallout? callout = null)
    {
        callout ??= new A350UnitChangeCallout();
        Assert.Empty(Observe(callout, before, T0, press));
        Assert.Empty(Observe(callout, after, T0.AddMilliseconds(500), press));
        return Observe(callout, after, T0.AddMilliseconds(1000), press);
    }

    // A display that moves with every unit still on: the first officer's PFD from the first officer's inner unit to its outer one.
    private static List<A350UnitFacts> PfdMovedOut() =>
        With(Cockpit(), Unit(5, On, 4, Blank), Unit(6, On, 2, Blank));

    [Fact]
    public void The_first_reading_says_nothing()
    {
        var callout = new A350UnitChangeCallout();
        Assert.Empty(Observe(callout, With(Cockpit(), Unit(4, Failed, Blank, Blank)), T0));
        Assert.Empty(Observe(callout, Cockpit(Off), T0.AddMilliseconds(500)));
        Assert.Empty(Observe(callout, new List<A350UnitFacts>(), T0.AddMilliseconds(1000)));
    }

    [Fact]
    public void A_move_nobody_pressed_for_is_said_once()
    {
        var callout = new A350UnitChangeCallout();
        var lines = Change(Cockpit(), PfdMovedOut(), callout: callout);
        Assert.Equal(new[] { "First officer's PFD now on the first officer's outer screen." }, lines);
        // Said once: the same arrangement read again says nothing, nor does a later reading of it.
        Assert.Empty(Observe(callout, PfdMovedOut(), T0.AddMilliseconds(1500)));
        Assert.Empty(Observe(callout, PfdMovedOut(), T0.AddMilliseconds(2000)));
    }

    [Fact]
    public void A_move_after_the_pilots_own_press_is_silent()
    {
        // The press was a second before the move read: its own echo.
        Assert.Empty(Change(Cockpit(), PfdMovedOut(), () => T0.AddMilliseconds(-500)));
        // And the baseline moved with it: moving back, long after the press, is the change that is said.
        var callout = new A350UnitChangeCallout();
        Assert.Empty(Change(Cockpit(), PfdMovedOut(), () => T0, callout));
        Assert.Empty(Observe(callout, Cockpit(), T0.AddSeconds(30)));
        Assert.Equal(new[] { "First officer's PFD now on the first officer's inner screen." },
            Observe(callout, Cockpit(), T0.AddSeconds(31)));
    }

    [Fact]
    public void The_silence_after_a_press_lasts_five_seconds_and_no_longer()
    {
        Assert.Equal(TimeSpan.FromSeconds(5), A350UnitChangeCallout.OwnPressSilence);
        // The change is first seen at T0 + 0.5 s: judged by when it was first seen, never by when the second reading agreed.
        DateTime seen = T0.AddMilliseconds(500);
        Assert.Empty(Change(Cockpit(), PfdMovedOut(), () => seen - TimeSpan.FromMilliseconds(4999)));
        Assert.Single(Change(Cockpit(), PfdMovedOut(), () => seen - TimeSpan.FromSeconds(5)));
        // A press that moved nothing leaves no silence behind it beyond its five seconds: a move a minute later is said.
        Assert.Single(Change(Cockpit(), PfdMovedOut(), () => seen - TimeSpan.FromMinutes(1)));
        // A press the clock has not reached yet (the press noted after the reading) is still the press's own echo.
        Assert.Empty(Change(Cockpit(), PfdMovedOut(), () => seen + TimeSpan.FromMilliseconds(200)));
    }

    [Fact]
    public void A_failed_unit_is_said_with_its_name()
    {
        // The center lower unit failed: it hosted the two MFDs, which are now on no unit (no "now on" sentence for a display on no lit unit).
        var failed = With(Cockpit(), Unit(4, Failed, Blank, Blank));
        Assert.Equal(new[] { "Center lower screen failed." }, Change(Cockpit(), failed));
        Assert.Equal(new[] { "Captain's outer screen failed." },
            Change(Cockpit(), With(Cockpit(), Unit(1, Failed, Blank, Blank))));
        Assert.Equal(new[] { "First officer's inner screen failed." },
            Change(Cockpit(), With(Cockpit(), Unit(5, Failed, Blank, Blank))));
        // A unit that was starting and fails speaks too.
        Assert.Equal(new[] { "Center upper screen failed." },
            Change(With(Cockpit(), Unit(3, Starting, 5, 6)), With(Cockpit(), Unit(3, Failed, Blank, Blank))));
    }

    [Fact]
    public void A_unit_switched_off_is_said()
    {
        // The center upper unit off (the SD key): the E/WD and the system display go to the center lower unit, the MFDs to none.
        var off = With(Cockpit(), Unit(3, Off, Blank, Blank), Unit(4, On, 5, 6));
        Assert.Equal(new[]
        {
            "Center upper screen off.",
            "Engine and warning display now on the center lower screen.",
            "System display now on the center lower screen.",
        }, Change(Cockpit(), off));
        Assert.Equal(new[] { "First officer's outer screen off." },
            Change(Cockpit(), With(Cockpit(), Unit(6, Off, Blank, Blank))));
    }

    [Fact]
    public void A_failed_unit_is_said_before_one_that_is_off_and_each_unit_once()
    {
        var both = With(Cockpit(), Unit(1, Off, Blank, Blank), Unit(5, Failed, Blank, Blank), Unit(6, Failed, Blank, Blank));
        Assert.Equal(new[]
        {
            "First officer's inner screen failed.", "First officer's outer screen failed.", "Captain's outer screen off.",
        }, Change(Cockpit(), both));
    }

    [Fact]
    public void The_captains_inner_unit_off_moves_its_displays_to_the_outer_unit_in_cockpit_order()
    {
        // The captain's ND on the outer unit's left half, its PFD on the right (the other way round from home).
        var off = With(Cockpit(), Unit(2, Off, Blank, Blank), Unit(1, On, 3, 1));
        Assert.Equal(new[]
        {
            "Captain's inner screen off.",
            "Captain's ND now on the captain's outer screen.",
            "Captain's PFD now on the captain's outer screen.",
        }, Change(Cockpit(), off));
    }

    [Fact]
    public void Cold_and_dark_to_powered_says_nothing_per_unit()
    {
        // The aircraft powering up: every unit changes state in one reading, and the displays settle on their units. Silent, moves too.
        Assert.Empty(Change(Cockpit(Off), Cockpit(On)));
        Assert.Empty(Change(Cockpit(Starting), Cockpit(On)));
        // Powering down is silent too.
        Assert.Empty(Change(Cockpit(On), Cockpit(Off)));
        // Four units changing state in one reading is silent, the moves in it as well; three is a handful of sentences, said.
        var four = Cockpit().Select((f, i) => i < 4 ? f with { State = Off, LeftType = Blank, RightType = Blank } : f).ToList();
        Assert.Empty(Change(Cockpit(), four));
        var three = Cockpit().Select((f, i) => i is 0 or 1 or 5 ? f with { State = Off, LeftType = Blank, RightType = Blank } : f).ToList();
        Assert.Equal(new[]
        {
            "Captain's outer screen off.", "Captain's inner screen off.", "First officer's outer screen off.",
        }, Change(Cockpit(), three));
    }

    [Fact]
    public void A_unit_that_comes_back_on_says_nothing_unless_it_had_failed()
    {
        var failed = With(Cockpit(), Unit(4, Failed, Blank, Blank));
        Assert.Equal(new[] { "Center lower screen working again." }, Change(failed, Cockpit()));
        Assert.Empty(Change(With(Cockpit(), Unit(4, Off, Blank, Blank)), With(Cockpit(), Unit(4, Starting, Blank, Blank))));
        // Off, then starting, then on: each step the pilot's own power key or the aircraft's power returning.
        var callout = new A350UnitChangeCallout();
        var off = With(Cockpit(), Unit(4, Off, Blank, Blank));
        Assert.Empty(Observe(callout, off, T0));
        Assert.Empty(Observe(callout, off, T0.AddMilliseconds(500)));
        Assert.Empty(Observe(callout, With(Cockpit(), Unit(4, Starting, 7, 8)), T0.AddMilliseconds(1000)));
        Assert.Empty(Observe(callout, With(Cockpit(), Unit(4, Starting, 7, 8)), T0.AddMilliseconds(1500)));
        Assert.Empty(Observe(callout, Cockpit(), T0.AddMilliseconds(2000)));
        Assert.Empty(Observe(callout, Cockpit(), T0.AddMilliseconds(2500)));
    }

    [Fact]
    public void A_state_the_tables_do_not_know_never_speaks()
    {
        Assert.Empty(Change(Cockpit(), With(Cockpit(), Unit(4, 7, 7, 8))));
        Assert.Empty(Change(With(Cockpit(), Unit(4, 7, 7, 8)), With(Cockpit(), Unit(4, Failed, Blank, Blank))));
        // A unit the reading lacks is no unit that went off.
        Assert.Empty(Change(Cockpit(), Cockpit().Take(5).ToList()));
        // And its unit number unknown: never a unit.
        Assert.Empty(Change(Cockpit(), With(Cockpit()).Append(Unit(9, Failed, Blank, Blank)).ToList()));
    }

    [Fact]
    public void A_display_that_moves_and_moves_back_between_agreed_readings_says_nothing()
    {
        var callout = new A350UnitChangeCallout();
        Assert.Empty(Observe(callout, Cockpit(), T0));
        Assert.Empty(Observe(callout, PfdMovedOut(), T0.AddMilliseconds(500)));   // one reading of the move: not agreed
        Assert.Empty(Observe(callout, Cockpit(), T0.AddMilliseconds(1000)));      // and back: never agreed
        Assert.Empty(Observe(callout, Cockpit(), T0.AddMilliseconds(1500)));
        Assert.Empty(Observe(callout, PfdMovedOut(), T0.AddMilliseconds(2000)));
        Assert.Empty(Observe(callout, Cockpit(), T0.AddMilliseconds(2500)));
        // A different change in between restarts the wait: agreement is of two equal readings, each state and display type.
        Assert.Empty(Observe(callout, PfdMovedOut(), T0.AddMilliseconds(3000)));
        Assert.Empty(Observe(callout, With(Cockpit(), Unit(4, Failed, Blank, Blank)), T0.AddMilliseconds(3500)));
        Assert.Equal(new[] { "Center lower screen failed." },
            Observe(callout, With(Cockpit(), Unit(4, Failed, Blank, Blank)), T0.AddMilliseconds(4000)));
    }

    [Fact]
    public void Reset_makes_the_next_reading_a_baseline_again()
    {
        var callout = new A350UnitChangeCallout();
        Observe(callout, Cockpit(), T0);
        callout.Reset();
        Assert.Empty(Observe(callout, With(Cockpit(), Unit(4, Failed, Blank, Blank)), T0.AddMilliseconds(500)));
        Assert.Empty(Observe(callout, With(Cockpit(), Unit(4, Failed, Blank, Blank)), T0.AddMilliseconds(1000)));
    }

    // The wiring: the row's mute, and a load settling.
    private static (A350UnitChangeCallout Callout, List<string> Said, HashSet<string> Muted) Wired()
    {
        var said = new List<string>();
        var muted = new HashSet<string>();
        return (new A350UnitChangeCallout(NoPress, key => muted.Contains(key), said.Add), said, muted);
    }

    [Fact]
    public void A_muted_row_says_nothing()
    {
        var (callout, said, muted) = Wired();
        muted.Add(A350MonitorSource.RowKey);
        callout.Feed(Cockpit(), T0);
        callout.Feed(With(Cockpit(), Unit(4, Failed, Blank, Blank)), T0.AddMilliseconds(500));
        callout.Feed(With(Cockpit(), Unit(4, Failed, Blank, Blank)), T0.AddMilliseconds(1000));
        Assert.Empty(said);
        // Unmuted, the change that happened while muted is the baseline: nothing is said about it, and the next change is.
        muted.Clear();
        callout.Feed(With(Cockpit(), Unit(4, Failed, Blank, Blank)), T0.AddMilliseconds(1500));
        Assert.Empty(said);
        callout.Feed(With(Cockpit(), Unit(4, Failed, Blank, Blank), Unit(1, Off, Blank, Blank)), T0.AddMilliseconds(2000));
        callout.Feed(With(Cockpit(), Unit(4, Failed, Blank, Blank), Unit(1, Off, Blank, Blank)), T0.AddMilliseconds(2500));
        Assert.Equal(new[] { "Captain's outer screen off." }, said);
    }

    [Fact]
    public void The_row_is_the_one_the_source_sentence_uses_and_is_on_by_default()
    {
        Assert.Equal("A350_DISPLAY_RECONFIGURATION", A350MonitorSource.RowKey);
        Assert.Contains((A350MonitorSource.RowKey, "Display reconfiguration call-out"), A350CalloutRows.Reconfiguration);
        Assert.Single(A350CalloutRows.All, row => row.Key == A350MonitorSource.RowKey);
    }

    [Fact]
    public void A_flight_load_says_nothing_while_it_settles()
    {
        var (callout, said, _) = Wired();
        callout.Feed(Cockpit(), T0);
        callout.Rebaseline();
        callout.Feed(Cockpit(), T0.AddSeconds(1));   // the new baseline, opening the settling window
        callout.Feed(With(Cockpit(), Unit(4, Failed, Blank, Blank)), T0.AddSeconds(2));
        callout.Feed(With(Cockpit(), Unit(4, Failed, Blank, Blank)), T0.AddSeconds(3));
        Assert.Empty(said);
        callout.Feed(With(Cockpit(), Unit(4, Failed, Blank, Blank), Unit(1, Off, Blank, Blank)), T0.AddSeconds(20));
        callout.Feed(With(Cockpit(), Unit(4, Failed, Blank, Blank), Unit(1, Off, Blank, Blank)), T0.AddSeconds(21));
        Assert.Equal(new[] { "Captain's outer screen off." }, said);
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void The_sentences_do_not_change_under_a_comma_decimal_culture(string culture)
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            Assert.Equal(new[] { "Center upper screen off.", "Engine and warning display now on the center lower screen.",
                "System display now on the center lower screen." },
                Change(Cockpit(), With(Cockpit(), Unit(3, Off, Blank, Blank), Unit(4, On, 5, 6))));
        }
        finally { CultureInfo.CurrentCulture = previous; }
    }

    // ---- the press window chains: a unit's start is the echo of the press that started it ----

    // The captain's inner unit off with its displays on the outer unit, then powered back on by a key: Starting, then On with the displays home.
    private static List<A350UnitFacts> InnerOff() => With(Cockpit(), Unit(2, Off, Blank, Blank), Unit(1, On, 3, 1));
    private static List<A350UnitFacts> InnerStarting() => With(Cockpit(), Unit(2, Starting, 1, 3), Unit(1, On, 3, 1));

    /// <summary>The baseline at T0, then a reading every half second until <paramref name="homeAt"/> seconds (the unit reading Starting), then
    /// the unit On with its displays home for four more seconds: everything said.</summary>
    private static List<string> PowerBackOn(Func<DateTime?> press, double homeAt)
    {
        var callout = new A350UnitChangeCallout();
        var said = new List<string>();
        said.AddRange(callout.Observe(InnerOff(), T0, press));
        for (double t = 0.5; t < homeAt; t += 0.5) said.AddRange(callout.Observe(InnerStarting(), T0.AddSeconds(t), press));
        for (double t = homeAt; t < homeAt + 4; t += 0.5) said.AddRange(callout.Observe(Cockpit(), T0.AddSeconds(t), press));
        return said;
    }

    // OTHH, 2026-12-25: a failed unit restarted as the ECAM asks (off, 5 s, on), the pilot's own presses: "working again" is said once.
    [Fact]
    public void A_failed_unit_that_comes_back_on_is_said_even_after_the_pilots_press()
    {
        var callout = new A350UnitChangeCallout();
        var pressed = T0.AddSeconds(20);
        Func<DateTime?> press = () => pressed;
        var failed = With(Cockpit(), Unit(2, Failed, Blank, Blank), Unit(1, On, 3, 1));
        Assert.Contains("Captain's inner screen failed.", Change(Cockpit(), failed, callout: callout));
        var said = new List<string>();
        void Read(List<A350UnitFacts> facts, double from, double to)
        {
            for (double t = from; t < to; t += 0.5) said.AddRange(callout.Observe(facts, T0.AddSeconds(t), press));
        }
        Read(InnerOff(), 20.5, 26);
        pressed = T0.AddSeconds(26);   // the key again: on
        Read(InnerStarting(), 26, 34);
        Read(Cockpit(), 34, 40);
        Assert.Equal(new[] { "Captain's inner screen working again." }, said);
    }

    [Theory]
    [InlineData(6.0)]
    [InlineData(20.0)]
    public void A_unit_starting_for_longer_than_five_seconds_after_the_pilots_press_is_silent(double homeAt)
    {
        Assert.Empty(PowerBackOn(() => T0.AddMilliseconds(200), homeAt));
    }

    [Fact]
    public void A_unit_starting_on_its_own_opens_no_window()
    {
        // No press: the displays coming home after the unit came back are said.
        Assert.Equal(new[] { "Captain's PFD now on the captain's inner screen.", "Captain's ND now on the captain's inner screen." },
            PowerBackOn(NoPress, 6.0));
        // A press long before it (a minute) opens no window for it either.
        Assert.Equal(2, PowerBackOn(() => T0.AddMinutes(-1), 20.0).Count);
    }

    [Fact]
    public void A_change_five_seconds_after_the_chain_ended_is_said()
    {
        var callout = new A350UnitChangeCallout();
        Func<DateTime?> press = () => T0;
        Assert.Empty(Observe(callout, Cockpit(), T0, press));
        Assert.Empty(Observe(callout, PfdMovedOut(), T0.AddSeconds(0.5), press));
        Assert.Empty(Observe(callout, PfdMovedOut(), T0.AddSeconds(1), press));   // agreed: the window renewed to 6 s
        // First seen inside the renewed window (5.9 s): its own, silent, and the window renews again to its agreement + 5 s.
        Assert.Empty(Observe(callout, Cockpit(), T0.AddSeconds(5.9), press));
        Assert.Empty(Observe(callout, Cockpit(), T0.AddSeconds(6.4), press));
        // Five seconds after that chain ended (6.4 + 5 = 11.4) a change is the aircraft's: said.
        Assert.Empty(Observe(callout, PfdMovedOut(), T0.AddSeconds(11.4), press));
        Assert.Equal(new[] { "First officer's PFD now on the first officer's outer screen." },
            Observe(callout, PfdMovedOut(), T0.AddSeconds(11.9), press));
    }

    [Fact]
    public void A_failure_inside_the_press_window_is_said()
    {
        // No display key makes a unit fail: the aircraft's own, said, while the move that came with it is the press's echo.
        var failed = With(Cockpit(), Unit(2, Failed, Blank, Blank), Unit(1, On, 3, 1));
        Assert.Equal(new[] { "Captain's inner screen failed." }, Change(Cockpit(), failed, () => T0));
    }

    [Fact]
    public void An_off_inside_the_press_window_is_silent()
    {
        var off = With(Cockpit(), Unit(3, Off, Blank, Blank), Unit(4, On, 5, 6));
        Assert.Empty(Change(Cockpit(), off, () => T0));
    }

    [Fact]
    public void More_than_three_units_changing_state_silence_the_moves_in_the_same_reading()
    {
        // The EWD moves to the captain's inner unit while four units go off: silent. With three going off, the move is said.
        var four = With(Cockpit(), Unit(1, Off, Blank, Blank), Unit(3, Off, Blank, Blank), Unit(4, Off, Blank, Blank),
            Unit(6, Off, Blank, Blank), Unit(2, On, 5, 3));
        Assert.Empty(Change(Cockpit(), four));
        var three = With(Cockpit(), Unit(1, Off, Blank, Blank), Unit(3, Off, Blank, Blank), Unit(4, Off, Blank, Blank), Unit(2, On, 5, 3));
        Assert.Equal(new[]
        {
            "Captain's outer screen off.", "Center upper screen off.", "Center lower screen off.",
            "Engine and warning display now on the captain's inner screen.",
        }, Change(Cockpit(), three));
    }

    // ---- the display keys: what a press of is the pilot's own echo ----

    [Fact]
    public void Every_display_key_is_a_2_0_0_control()
    {
        var map = A350ControlMap.Load();
        Assert.NotEmpty(A350DisplayKeys.Keys);
        Assert.Empty(A350DisplayKeys.Keys.Where(key => map.FindByKey(key) is null));
        Assert.Empty(A350DisplayKeys.Keys.GroupBy(k => k).Where(g => g.Count() > 1));
        // The six display power keys, and the keys of the two sides' display switching panel (OIS ON CENTER, DISPLAY CYCLE, VIEW OFFSIDE).
        Assert.Empty(A350UnitStates.PowerKeys.Keys.Except(A350DisplayKeys.Keys));
        foreach (var key in new[]
        {
            "A350_OIS_DISPLAY_TRANSFER_OIS_ON_CENTER_LEFT", "A350_OIS_DISPLAY_TRANSFER_OIS_ON_CENTER_RIGHT",
            "A350_OIS_DISPLAY_TRANSFER_DISPLAY_CYCLE_LEFT", "A350_OIS_DISPLAY_TRANSFER_DISPLAY_CYCLE_RIGHT",
            "A350_OIS_VIEW_OFFSIDE_LEFT", "A350_OIS_VIEW_OFFSIDE_RIGHT",
        })
            Assert.Contains(key, A350DisplayKeys.Keys);
    }

    [Fact]
    public void A_display_keys_press_is_noted_and_any_other_is_not()
    {
        var press = new A350DisplayKeyPress();
        Assert.Null(press.Last);
        Assert.False(press.Note("A350_FCU_SPD_PUSH", T0));
        Assert.Null(press.Last);
        Assert.True(press.Note("A350_DISPLAY_SD_PWR", T0.AddSeconds(1)));
        Assert.Equal(T0.AddSeconds(1), press.Last);
        Assert.True(press.Note("A350_OIS_VIEW_OFFSIDE_LEFT", T0.AddSeconds(2)));
        Assert.Equal(T0.AddSeconds(2), press.Last);
        press.Reset();
        Assert.Null(press.Last);
    }
}
