using System.Globalization;
using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.Forms.A350;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>[A350-62]: the menus of the two standby units, recorded live on 2026-12-24 at a gate, and what a key of them says.</summary>
public class A350StandbyMenuTests
{
    private static A350DrawCapture Fixture(string name) => A350Fixtures.Capture("v2_" + name + ".json");
    private static IReadOnlyList<string> Read(string name) => A350StandbyDisplays.Read(Fixture(name));

    [Theory]
    [InlineData("isis_menu_spd_bug_100", "Menu: SET SPD BUG 1: 100")]
    [InlineData("isis_menu_spd_bug_off", "Menu: SET SPD BUG 2, OFF")]
    [InlineData("isis_menu_alt_bug_300", "Menu: ALT BUG: 300")]
    [InlineData("isis_menu_baro_unit", "Menu: SET BARO UNIT, INHG")]
    [InlineData("isis_menu_maintenance", "Menu: MAINTENANCE")]
    // The frame is what a push takes, the cyan word the last one confirmed, which need not be in force: the colours, and no claim.
    [InlineData("isis_menu_meters_off", "DISPLAY METERS: OFF chosen, cyan, or ON, white")]
    [InlineData("isis_menu_meters_on", "DISPLAY METERS: ON chosen, white, or OFF, cyan")]
    [InlineData("isis_menu_baro_unit_hpa", "SET BARO UNIT: HPA chosen, white, or INHG, cyan")]
    [InlineData("isis_menu_nav", "DISPLAY NAV: OFF chosen, white, or ON, cyan")]
    [InlineData("snd_menu_insert_wpt", "Menu: INSERT WPT")]
    [InlineData("snd_menu_edit_wpt", "EDIT WPT / FIX: WPT chosen, or FIX")]
    [InlineData("snd_menu_edit_fix", "EDIT WPT / FIX: FIX chosen, or WPT")]
    [InlineData("snd_menu_wpt_picked", "Menu: waypoint N2515/E05521 chosen")]
    [InlineData("snd_menu_clear_confirm", "CLEAR WPT / FIX: CONFIRM chosen, or CANCEL")]
    [InlineData("snd_menu_insert_next", "Menu: INSERT below NEXT N2515/E05521")]
    [InlineData("snd_menu_insert_after_plan", "Menu: INSERT below NEXT N2615/E05521")]
    [InlineData("snd_entry_lat_degrees", "INSERT WPT: N 25 15.2, E 055 21.0, setting the latitude's degrees")]
    [InlineData("snd_entry_lon_side", "INSERT WPT: N 27 20.2, E 055 21.0, setting the longitude's side")]
    [InlineData("snd_entry_lon_tenths", "INSERT WPT: N 27 20.2, E 055 21.0, setting the longitude's tenths of a minute")]
    [InlineData("snd_entry_confirm", "N 27 20.2, E 055 21.0: CONFIRM chosen, or MODIFY")]
    [InlineData("snd_entry_modify", "N 27 20.2, E 055 21.0: MODIFY chosen, or CONFIRM")]
    public void The_menu_is_the_first_line_and_said_once(string fixture, string menu)
    {
        var lines = Read(fixture);
        Assert.Equal(menu, lines[0]);
        Assert.Equal(menu, A350StandbyDisplays.Menu(Fixture(fixture)));
        // None of it is read again as something it is not.
        Assert.DoesNotContain(lines.Skip(1), l => l.StartsWith("LS:", StringComparison.Ordinal) || l.StartsWith("Baro:", StringComparison.Ordinal)
            || l.Contains("SET", StringComparison.Ordinal) || l.Contains("WPT", StringComparison.Ordinal) || l.Contains("CONFIRM", StringComparison.Ordinal)
            || l.Contains("INSERT", StringComparison.Ordinal) || l.Contains("OFF", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("isis_alt_bug_300")]
    [InlineData("isis_meters")]
    [InlineData("isis_fix")]
    [InlineData("snd_ground")]
    [InlineData("isis_fix_bearing")]
    [InlineData("snd_from_and_fix")]
    [InlineData("snd_plan_to")]
    [InlineData("snd_plan_three_waypoints")]
    [InlineData("sfd_flight_level_8000")]
    [InlineData("isis1_sfd_ground")]
    public void No_menu_up_is_no_menu_line(string fixture)
    {
        Assert.Null(A350StandbyDisplays.Menu(Fixture(fixture)));
        Assert.DoesNotContain(Read(fixture), l => l.StartsWith("Menu:", StringComparison.Ordinal) || l.Contains("chosen", StringComparison.Ordinal));
    }

    // The flight picture with its menu up keeps the rest: its tapes and its STD.
    [Fact]
    public void Under_the_menu_the_flight_picture_reads_on()
    {
        Assert.Equal(new[]
        {
            "Menu: SET SPD BUG 1: 100", "Speed: 30 knots or less", "Altitude: -182 feet", "Pitch: 0.3 degrees down", "Bank: wings level", "STD, cyan",
        }, Read("isis_menu_spd_bug_100"));
    }

    // The aircraft's own figure in meters holds the tape's reading below zero feet: -55 m is -180 ft.
    [Fact]
    public void The_altitude_below_zero_agrees_with_the_one_in_meters()
    {
        string feet = Assert.Single(Read("isis_meters"), l => l.StartsWith("Altitude: ", StringComparison.Ordinal));
        Assert.Equal(-55, int.Parse(feet.Split(' ')[1], System.Globalization.CultureInfo.InvariantCulture) * 0.3048, 1.0);
    }

    [Theory]
    [InlineData("isis_alt_bug_300", "Altitude bug: 300 feet, cyan")]
    [InlineData("isis_menu_alt_bug_300", "Altitude bug: 300 feet, cyan")]
    [InlineData("isis_alt_bug_qnh_inches", "Altitude bug: 300 feet, cyan")]
    [InlineData("isis_meters", "Altitude in meters: -55, green")]
    [InlineData("isis_fix", "FIX, white")]
    [InlineData("isis_fix_bearing", "Fix: 359 degrees, 59 NM, cyan")]
    [InlineData("snd_plan_to", "To waypoint: 270 degrees, 217 NM, green")]
    [InlineData("snd_plan_to", "TO: N2515/E05121, white")]
    [InlineData("snd_menu_insert_after_plan", "To waypoint: 270 degrees, 217 NM, green")]
    [InlineData("snd_from_and_fix", "FROM: N2515/E05521, green")]
    [InlineData("snd_from_and_fix", "FIX: 59 NM, green")]
    [InlineData("snd_from_and_fix", "Ground speed: 0, green")]
    [InlineData("snd_from_and_fix", "Heading source: IR3, white")]
    public void What_the_menus_set_is_a_row(string fixture, string row) => Assert.Contains(row, Read(fixture));

    // The TO waypoint stands where the menu's line does, the next leg where a choice's options do: neither is a menu.
    [Fact]
    public void The_plan_of_the_navigation_display_reads_as_rows()
    {
        var lines = Read("snd_plan_three_waypoints").ToList();
        string[] plan =
        {
            "To waypoint: 270 degrees, 217 NM, green", "FROM: N2515/E05521, green", "TO: N2515/E05121, white", "NEXT: N2615/E05521, green",
            "Next leg: track 074 degrees true, 224 NM, green",
        };
        Assert.Equal(plan, lines.Skip(lines.IndexOf(plan[0])).Take(plan.Length));
        Assert.DoesNotContain(lines, l => l.Contains("TO WPT", StringComparison.Ordinal) || l.StartsWith("NM", StringComparison.Ordinal));
        Assert.DoesNotContain(Read("snd_plan_to"), l => l.StartsWith("NEXT", StringComparison.Ordinal) || l.StartsWith("Next leg", StringComparison.Ordinal));
    }

    [Fact]
    public void No_altitude_bug_drawn_is_no_row()
    {
        Assert.DoesNotContain(Read("isis_menu_spd_bug_100"), l => l.StartsWith("Altitude bug", StringComparison.Ordinal));
        // Moved to stand on no hundred, or at the tape's end, it is not read as a value.
        var drawn = Fixture("isis_alt_bug_300");
        A350DrawCapture Moved(float by) => drawn with
        {
            Shapes = drawn.Shapes!.Select(s => s.Kind == "stroke" && s.Y1 - s.Y0 < 8 && Math.Abs(s.X0 - 238) < 2 ? s with { Y0 = s.Y0 + by, Y1 = s.Y1 + by } : s).ToList(),
        };
        Assert.Equal(300, A350StandbyDisplays.AltitudeBug(drawn));
        Assert.Equal(100, A350StandbyDisplays.AltitudeBug(Moved(28)));
        Assert.Null(A350StandbyDisplays.AltitudeBug(Moved(7)));
        Assert.Null(A350StandbyDisplays.AltitudeBug(Moved(-49)));
    }

    // Recorded in flight on 2026-12-28 at 250 knots, bug 1 set to 251 and in the second draw bug 2 to 237.
    [Fact]
    public void The_speed_bugs_on_the_tape_are_a_row_each()
    {
        Assert.Single(Read("isis_spd_bug_251"), l => l.StartsWith("Speed bug", StringComparison.Ordinal));
        Assert.Contains("Speed bug: 251 knots, cyan", Read("isis_spd_bug_251"));
        Assert.Equal(new[] { "Speed bug: 251 knots, cyan", "Speed bug: 237 knots, cyan" },
            Read("isis_menu_spd_bugs_251_237").Where(l => l.StartsWith("Speed bug", StringComparison.Ordinal)));
    }

    [Fact]
    public void A_speed_bug_off_the_knots_or_at_the_tapes_end_is_no_row()
    {
        Assert.Empty(A350StandbyDisplays.SpeedBugs(Fixture("isis_alt_bug_300")));
        var drawn = Fixture("isis_spd_bug_251");
        A350DrawCapture Moved(float by) => drawn with
        {
            Shapes = drawn.Shapes!.Select(s => s.Kind == "stroke" && s.Y1 - s.Y0 < 8 && Math.Abs(s.X0 - 39.5) < 1 ? s with { Y0 = s.Y0 + by, Y1 = s.Y1 + by } : s).ToList(),
        };
        Assert.Equal(new[] { 251 }, A350StandbyDisplays.SpeedBugs(drawn));
        Assert.Equal(new[] { 241 }, A350StandbyDisplays.SpeedBugs(Moved(22)));
        Assert.Empty(A350StandbyDisplays.SpeedBugs(Moved(1.1f)));
        Assert.Empty(A350StandbyDisplays.SpeedBugs(Moved(-114)));
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void The_menus_read_alike_in_a_comma_decimal_culture(string name)
    {
        var names = new[] { "isis_menu_alt_bug_300", "isis_alt_bug_300", "isis_spd_bug_251", "isis_meters", "snd_entry_confirm", "snd_from_and_fix", "isis_fix_bearing", "snd_plan_three_waypoints" };
        var expected = names.Select(Read).ToList();
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(name);
            Assert.Equal(expected, names.Select(Read));
        }
        finally { CultureInfo.CurrentCulture = culture; }
    }

    // MODE swaps the two units' pictures: a draw is read as what it shows, whichever gauge or reader it comes to.
    [Theory]
    [InlineData("snd_menu_insert_wpt", A350StandbyPicture.Navigation)]
    [InlineData("isis_menu_spd_bug_100", A350StandbyPicture.Flight)]
    public void The_picture_is_told_from_the_draw_not_from_the_unit(string fixture, A350StandbyPicture picture)
    {
        foreach (var gauge in new[] { "ISIS", "SFD", "SND" })
        {
            var drawn = Fixture(fixture) with { Gauge = gauge };
            Assert.Equal(picture, A350StandbyDisplays.Picture(drawn));
            Assert.Equal(Read(fixture), A350GroundDisplays.ReadSfd(drawn));
            Assert.Equal(Read(fixture), A350GroundDisplays.ReadSnd(drawn));
        }
    }

    // ---- the windows and the keys, through the definition ----

    private DateTime _now = new(2026, 12, 25, 9, 0, 0, DateTimeKind.Utc);
    private readonly Dictionary<(string, int), A350DrawCapture> _drawn = new();
    private readonly SpeechCapture _speech = new();
    private readonly List<string> _sent = new();
    private readonly SimConnectManager _sim = new(IntPtr.Zero);
    private Action<int>? _atTick;   // the tick after a press, counted from 1: what the unit draws from then on
    private int _tick;

    private async Task<IniBuildsA350Definition> Fitted()
    {
        var def = new IniBuildsA350Definition
        {
            CanLand = _ => true, Send = (_, rpn) => _sent.Add(rpn), ReRead = (_, _) => { }, IsMuted = _ => false,
            Cached = (_, key) => key == A350Options.For("AIRLINER_ISIS_MENU_2")!.Key ? _fitted : key.Contains("KOHLSMAN", StringComparison.Ordinal) ? 1013.25
                : _light.FirstOrDefault(l => key.EndsWith(l.Key, StringComparison.Ordinal)) is { Key: not null } light ? light.Value : 0,
        };
        def.Attach(_sim);
        def.Pfd = A350PfdMonitorTests.Showing(_ => null, _ => false, _ => { }, () => _now, gauges: (g, i) => _drawn.GetValueOrDefault((g, i)));
        for (int i = 0; i < 10; i++)
        {
            await def.Pfd.TickAsync();
            _now += TimeSpan.FromMilliseconds(A350PfdMonitor.PeriodMs);
        }
        int since = 0;
        def.Delay = async ms =>
        {
            _now += TimeSpan.FromMilliseconds(ms);
            for (since += ms; since >= A350PfdMonitor.PeriodMs; since -= A350PfdMonitor.PeriodMs)
            {
                _atTick?.Invoke(++_tick);
                await def.Pfd.TickAsync();
            }
        };
        return def;
    }

    /// <summary>The two units' light ("ISIS_SFD" unit 1's, "ISIS_SND" unit 2's), which the minus and plus keys turn.</summary>
    private readonly Dictionary<string, double> _light = new() { ["INI_BRIGHTNESS_ISIS_SFD"] = 1, ["INI_BRIGHTNESS_ISIS_SND"] = 1 };

    /// <summary>The index unit 1 has among the two "ISIS" gauges: the aircraft lists them in either order, one load to the next.</summary>
    private int _first = 1;
    private double _fitted = 1;

    private void Units(string isis, string snd)
    {
        _drawn[("ISIS", _first)] = _drawn[("SFD", 0)] = Fixture(isis);
        _drawn[("ISIS", 1 - _first)] = _drawn[("SND", 0)] = Fixture(snd);
    }

    private void Swap() =>
        (_drawn[("ISIS", 0)], _drawn[("ISIS", 1)]) = (_drawn[("ISIS", 1)], _drawn[("ISIS", 0)]);

    /// <summary>MODE's first state: unit 1 shows the flight display, unit 2 is dark and its light reads 0.</summary>
    private void SecondDark()
    {
        _drawn[("ISIS", _first)] = _drawn[("SFD", 0)];
        _drawn[("ISIS", 1 - _first)] = Fixture("isis1_after_mode_key");
        _light["INI_BRIGHTNESS_ISIS_SND"] = 0;
    }

    private void Press(IniBuildsA350Definition def, string row)
    {
        _tick = 0;
        def.HandleUIVariableSet(row, 1, def.GetVariables()[row], _sim, _speech);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(0)]   // 2026-12-26, the A350-900 ULR: the ISIS window read the second unit, and "dark" with that switched off by MODE
    public async Task Each_window_shows_what_its_unit_draws_also_after_mode(int first)
    {
        _first = first;
        Units("isis_alt_bug_300", "snd_ground");
        var def = await Fitted();
        Assert.Contains("Altitude bug: 300 feet, cyan", def.StandbyFeed(1).Read(def.StandbyFeed(1).Latest(0)!, 0));
        Assert.Contains("Ground speed: 0, green", def.SndFeed().Read(def.SndFeed().Latest(0)!, 0));
        Assert.Null(def.StandbyFeed(1).Said!(0));
        Assert.Null(def.SndFeed().Said!(0));

        Swap();
        for (int i = 0; i < 4; i++) await def.Delay(500);
        Assert.Contains("Ground speed: 0, green", def.StandbyFeed(1).Read(def.StandbyFeed(1).Latest(0)!, 0));
        Assert.Contains("Altitude bug: 300 feet, cyan", def.SndFeed().Read(def.SndFeed().Latest(0)!, 0));
        Assert.Equal("Shows the standby navigation display.", def.StandbyFeed(1).Said!(0));
        Assert.Equal("Shows the standby flight display.", def.SndFeed().Said!(0));
    }

    // Before the unit's own gauge has a draw, the ISIS window reads the flight picture's.
    [Fact]
    public async Task Without_its_own_gauge_the_isis_window_reads_the_flight_display()
    {
        Units("isis_meters", "snd_ground");
        _drawn.Remove(("ISIS", 1));
        _drawn.Remove(("ISIS", 0));
        var def = await Fitted();
        Assert.Contains("Altitude in meters: -55, green", def.StandbyFeed(1).Read(def.StandbyFeed(1).Latest(0)!, 0));
        Assert.Contains("Ground speed: 0, green", def.SndFeed().Read(def.SndFeed().Latest(0)!, 0));
    }

    // MODE's three states (2026-12-26): the second unit dark, each its own picture, the two swapped. The dark one is the second unit.
    [Theory]
    [InlineData(1)]
    [InlineData(0)]
    public async Task The_unit_mode_switches_off_is_the_second(int first)
    {
        _first = first;
        Units("isis_alt_bug_300", "snd_ground");
        SecondDark();
        var def = await Fitted();
        Assert.False(def.StandbyFeed(1).Dark!(0));
        Assert.Contains("Altitude bug: 300 feet, cyan", def.StandbyFeed(1).Read(def.StandbyFeed(1).Latest(0)!, 0));
        Assert.True(def.SndFeed().Dark!(0));
    }

    // Started while the pictures are swapped, the two units cannot be told apart yet; the first time one goes dark they are.
    [Fact]
    public async Task A_wrong_first_belief_is_put_right_when_the_second_unit_goes_dark()
    {
        Units("isis_alt_bug_300", "snd_ground");
        Swap();
        var def = await Fitted();
        Assert.Contains("Altitude bug: 300 feet, cyan", def.StandbyFeed(1).Read(def.StandbyFeed(1).Latest(0)!, 0));
        SecondDark();
        for (int i = 0; i < 4; i++) await def.Delay(500);
        Assert.False(def.StandbyFeed(1).Dark!(0));
        Assert.True(def.SndFeed().Dark!(0));
    }

    // Built without the second unit, whose gauge draws nothing or is not there: MODE then turns the ISIS itself dark, and it is said so.
    [Theory]
    [InlineData(1, true)]
    [InlineData(0, true)]
    [InlineData(1, false)]
    [InlineData(0, false)]
    public async Task Without_the_second_unit_the_lit_one_is_the_isis(int first, bool secondDraws)
    {
        _first = first;
        _fitted = 0;
        Units("isis_alt_bug_300", "snd_ground");
        if (secondDraws) _drawn[("ISIS", 1 - first)] = Fixture("isis1_after_mode_key");
        else _drawn.Remove(("ISIS", 1 - first));
        var def = await Fitted();
        Assert.False(def.StandbyFeed(1).Dark!(0));
        _drawn[("ISIS", first)] = Fixture("isis1_after_mode_key");
        for (int i = 0; i < 4; i++) await def.Delay(500);
        Assert.True(def.StandbyFeed(1).Dark!(0));
    }

    // A unit without power draws dark too; its light is not 0, so it is not taken for the second.
    [Fact]
    public async Task A_first_unit_without_power_stays_the_first()
    {
        Units("isis_alt_bug_300", "snd_ground");
        var def = await Fitted();
        Assert.False(def.StandbyFeed(1).Dark!(0));
        _drawn[("ISIS", 1)] = Fixture("isis1_after_mode_key");
        for (int i = 0; i < 4; i++) await def.Delay(500);
        Assert.True(def.StandbyFeed(1).Dark!(0));
        Assert.False(def.SndFeed().Dark!(0));
    }

    // The ISIS failure takes both units' lights to 0 at once (live 2026-12-26): the first seen dark a moment before the second stays the
    // first, as MODE leaves its light on.
    [Fact]
    public async Task A_first_unit_that_goes_dark_before_the_second_in_a_failure_of_both_stays_the_first()
    {
        Units("isis_alt_bug_300", "snd_ground");
        var def = await Fitted();
        Assert.False(def.StandbyFeed(1).Dark!(0));
        foreach (string light in new[] { "INI_BRIGHTNESS_ISIS_SFD", "INI_BRIGHTNESS_ISIS_SND" })
        {
            _light[light] = 0;
            def.ProcessSimVarUpdate(def.KeyForInput(light), 0, _speech);
        }
        _drawn[("ISIS", 1)] = Fixture("isis1_after_mode_key");
        for (int i = 0; i < 4; i++) await def.Delay(500);
        Assert.True(def.StandbyFeed(1).Dark!(0));
        Assert.False(def.SndFeed().Dark!(0));
    }

    // Turned down to 0 by its own minus key the second unit goes dark too, but its light's 0 can come before its dark picture: a first
    // unit dark meanwhile is not taken for it. Once MODE has put its light on and off again, the dark one is the second as ever.
    [Fact]
    public async Task A_first_unit_that_fails_beside_a_dimmed_second_stays_the_first()
    {
        Units("isis_alt_bug_300", "snd_ground");
        var def = await Fitted();
        Assert.False(def.StandbyFeed(1).Dark!(0));
        void Light(double value)
        {
            _light["INI_BRIGHTNESS_ISIS_SND"] = value;
            Assert.True(def.ProcessSimVarUpdate(def.KeyForInput("INI_BRIGHTNESS_ISIS_SND"), value, _speech));
        }
        foreach (double value in new[] { 1, 0.6, 0.15, 0 }) Light(value);
        _drawn[("ISIS", 1)] = Fixture("isis1_after_mode_key");
        for (int i = 0; i < 4; i++) await def.Delay(500);
        Assert.True(def.StandbyFeed(1).Dark!(0));
        Assert.False(def.SndFeed().Dark!(0));

        Light(1);
        Light(0);
        for (int i = 0; i < 4; i++) await def.Delay(500);
        Assert.False(def.StandbyFeed(1).Dark!(0));
        Assert.True(def.SndFeed().Dark!(0));
    }

    // The other unit's change is a sighted pilot's to see as well: from the first state to the second the pressed unit itself changes nothing.
    [Theory]
    [InlineData("A350_ISIS_MODE_1")]
    [InlineData("A350_ISIS_MODE_2")]
    public async Task Mode_says_what_it_does_to_either_unit(string row)
    {
        Units("isis_alt_bug_300", "snd_ground");
        SecondDark();
        var def = await Fitted();
        _atTick = t =>
        {
            if (t != 3) return;
            _drawn[("ISIS", 1 - _first)] = _drawn[("SND", 0)];
            _light["INI_BRIGHTNESS_ISIS_SND"] = 1;
        };
        Press(def, row);
        Assert.Equal(new[] { row.EndsWith('2') ? "Shows the standby navigation display" : "SND shows the standby navigation display" }, _speech.All);
    }

    [Fact]
    public async Task Mode_says_the_second_unit_goes_dark()
    {
        Units("isis_alt_bug_300", "snd_ground");
        var def = await Fitted();
        Assert.Null(def.SndFeed().Said!(0));
        Swap();
        for (int i = 0; i < 4; i++) await def.Delay(500);
        _tick = 0;
        _atTick = t => { if (t == 3) SecondDark(); };
        Press(def, "A350_ISIS_MODE_1");
        Assert.Equal(2, _speech.All.Count);
        Assert.Contains("SND is dark", _speech.All);
        Assert.Contains(_speech.All, s => s.StartsWith("Shows the standby flight display", StringComparison.Ordinal));
    }

    // The minus and plus keys turn their unit's light, 5 percent a press (2026-12-26).
    [Theory]
    [InlineData("A350_ISIS_MINUS_1", "INI_BRIGHTNESS_ISIS_SFD", 0.95, "Brightness 95 percent")]
    [InlineData("A350_ISIS_MINUS_2", "INI_BRIGHTNESS_ISIS_SND", 0.45, "Brightness 45 percent")]
    [InlineData("A350_ISIS_PLUS_1", "INI_BRIGHTNESS_ISIS_SFD", 1, "Brightness 100 percent")]   // at its end: the level that stays
    public async Task Minus_and_plus_say_the_units_brightness(string row, string light, double after, string said)
    {
        Units("isis_alt_bug_300", "snd_ground");
        var def = await Fitted();
        _atTick = t => { if (t == 2) _light[light] = after; };
        Press(def, row);
        Assert.Equal(new[] { said }, _speech.All);
    }

    [Theory]
    [InlineData("A350_ISIS_MENU_1", "isis_alt_bug_300", "isis_menu_spd_bug_100", "Menu: SET SPD BUG 1: 100")]
    [InlineData("A350_ISIS_KNOB_1#INC", "isis_menu_spd_bug_100", "isis_menu_spd_bug_off", "Menu: SET SPD BUG 2, OFF")]
    [InlineData("A350_ISIS_KNOB_BUTTON_1", "isis_menu_meters_on", "isis_menu_spd_bug_100", "Menu: SET SPD BUG 1: 100")]
    [InlineData("A350_ISIS_MENU_1", "isis_menu_spd_bug_100", "isis_alt_bug_300", "Menu closed")]
    [InlineData("A350_ISIS_KNOB_BUTTON_1", "isis_alt_bug_300", "isis_alt_bug_qnh_inches", "Baro: 30.19, cyan")]
    [InlineData("A350_ISIS_MODE_1", "isis_alt_bug_300", "snd_ground", "Shows the standby navigation display")]
    public async Task A_key_of_the_isis_says_what_its_screen_then_shows(string row, string before, string after, string said)
    {
        Units(before, "snd_ground");
        var def = await Fitted();
        _atTick = t => { if (t == 3) _drawn[("ISIS", 1)] = Fixture(after); };   // one step late, as measured
        Press(def, row);
        Assert.Equal(new[] { said }, _speech.All);
    }

    [Fact]
    public async Task A_key_of_the_snd_says_its_menu_line()
    {
        Units("isis_alt_bug_300", "snd_ground");
        var def = await Fitted();
        _atTick = t => { if (t == 2) _drawn[("ISIS", 0)] = _drawn[("SND", 0)] = Fixture("snd_menu_insert_wpt"); };
        Press(def, "A350_ISIS_MENU_2");
        Assert.Equal(new[] { "Menu: INSERT WPT" }, _speech.All);
    }

    // The menu left on a display with a TO waypoint is closed, not a menu line of that waypoint.
    [Fact]
    public async Task A_menu_left_on_a_plan_says_menu_closed()
    {
        Units("isis_alt_bug_300", "snd_menu_insert_wpt");
        var def = await Fitted();
        _atTick = t => { if (t == 2) _drawn[("ISIS", 0)] = _drawn[("SND", 0)] = Fixture("snd_plan_three_waypoints"); };
        Press(def, "A350_ISIS_MENU_2");
        Assert.Equal(new[] { "Menu closed" }, _speech.All);
    }

    // Two keys close together: the first one's line shows first, and the last line is said too.
    [Fact]
    public async Task Each_line_that_follows_is_said()
    {
        Units("isis_menu_spd_bug_100", "snd_ground");
        var def = await Fitted();
        _atTick = t =>
        {
            if (t == 2) _drawn[("ISIS", 1)] = Fixture("isis_menu_spd_bug_off");
            if (t == 4) _drawn[("ISIS", 1)] = Fixture("isis_menu_baro_unit");
        };
        Press(def, "A350_ISIS_KNOB_1#INC");
        Assert.Equal(new[] { "Menu: SET SPD BUG 2, OFF", "Menu: SET BARO UNIT, INHG" }, _speech.All);
    }

    // The push that starts setting a value changes nothing on the screen: the line as it stands, never "being set".
    [Fact]
    public async Task A_key_that_changes_nothing_says_the_menu_line_that_stays()
    {
        Units("isis_menu_spd_bug_100", "snd_ground");
        var def = await Fitted();
        Press(def, "A350_ISIS_KNOB_BUTTON_1");
        Assert.Equal(new[] { "Menu: SET SPD BUG 1: 100" }, _speech.All);
    }

    [Theory]
    [InlineData("A350_ISIS_LS_1", "LS/DIR TO pressed")]
    [InlineData("A350_ISIS_MENU_1", "Menu pressed")]
    [InlineData("A350_ISIS_KNOB_2#INC", "Set/sel knob increase pressed")]
    public async Task A_key_that_shows_nothing_says_pressed_once(string row, string said)
    {
        Units("isis_alt_bug_300", "snd_ground");
        var def = await Fitted();
        Press(def, row);
        Assert.Equal(new[] { said }, _speech.All);
    }

    // The typed QNH clicks the unit's knob, which turns the menu while that is open and the navigation display's while the unit shows it.
    [Fact]
    public async Task The_typed_qnh_is_refused_while_the_knob_works_something_else()
    {
        Units("isis_menu_spd_bug_100", "snd_ground");
        var def = await Fitted();
        def.IsisStdRead = () => false;
        void Type() => def.HandleUIVariableSet(A350IsisWindow.QnhRow, 1019, def.GetVariables()[A350IsisWindow.QnhRow], _sim, _speech);
        Type();
        Assert.Equal(new[] { A350BaroEntry.IsisMenuOpen }, _speech.All);

        _drawn[("SFD", 0)] = Fixture("isis_alt_bug_300");
        Swap();
        for (int i = 0; i < 4; i++) await def.Delay(500);
        Type();
        Assert.Equal(A350BaroEntry.IsisShowsNavigation, _speech.All[^1]);
        Assert.Empty(_sent);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void The_altimeter_entry_leaves_the_isis_out_while_its_menu_is_open(double link)
    {
        double? State(string name) => name switch
        {
            A350BaroEntry.LinkedVar => link,
            _ when name.StartsWith("KOHLSMAN", StringComparison.Ordinal) => 1013.25,
            _ when name.StartsWith("XMLVAR_Baro_Selector", StringComparison.Ordinal) => 1,
            _ => 0,
        };
        var plan = A350BaroEntry.Plan(1019, State, isisOnStd: false, A350BaroEntry.IsisMenuOpen);
        Assert.Null(plan.Refusal);
        Assert.DoesNotContain(plan.Targets, t => t.Field == A350TypedEntry.IsisQnh);
        // At CPT/FO & ISIS the captain's side carries it: nothing is left out.
        Assert.Equal(link == 2 ? null : A350BaroEntry.IsisMenuOpen, plan.Notice);
    }
}
