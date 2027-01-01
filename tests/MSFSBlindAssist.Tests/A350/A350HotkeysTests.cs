using System.Globalization;
using System.Text.Json;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.Hotkeys;

namespace MSFSBlindAssist.Tests.A350;

// The A350's own hotkeys, the A380's set (FBW_A380_Hotkeys.txt): each press drives the FCU row the panel offers, each
// read-out says what the cockpit shows in the words the A350's typed entries use ("FCU altitude 40000, managed").
public class A350HotkeysTests
{
    private static readonly HashSet<string> MapKeys = LoadMapKeys();

    private static HashSet<string> LoadMapKeys()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(
            ClaudeContextBudgetTests.RepoRoot(), "MSFSBlindAssist", "Resources", "a350_control_map.json")));
        return doc.RootElement.GetProperty("controls").EnumerateArray().Select(c => c.GetProperty("key").GetString()!).ToHashSet();
    }

    [Theory]
    [InlineData(HotkeyAction.ToggleAutopilot1, "A350_FCU_AP_1")]
    [InlineData(HotkeyAction.ToggleAutopilot2, "A350_FCU_AP_2")]
    [InlineData(HotkeyAction.ToggleAutothrust, "A350_FCU_ATHR")]
    [InlineData(HotkeyAction.ToggleLocalizer, "A350_FCU_LOC")]
    [InlineData(HotkeyAction.ToggleApproachMode, "A350_FCU_APPR")]
    [InlineData(HotkeyAction.FCUHeadingPush, "A350_FCU_HDG_KNOB_PUSH")]
    [InlineData(HotkeyAction.FCUHeadingPull, "A350_FCU_HDG_KNOB_PULL")]
    [InlineData(HotkeyAction.FCUAltitudePush, "A350_FCU_ALT_KNOB_PUSH")]
    [InlineData(HotkeyAction.FCUAltitudePull, "A350_FCU_ALT_KNOB_PULL")]
    [InlineData(HotkeyAction.FCUSpeedPush, "A350_FCU_SPD_KNOB_PUSH")]
    [InlineData(HotkeyAction.FCUSpeedPull, "A350_FCU_SPD_KNOB_PULL")]
    [InlineData(HotkeyAction.FCUVSPush, "A350_FCU_VS_KNOB_PUSH")]
    [InlineData(HotkeyAction.FCUVSPull, "A350_FCU_VS_KNOB_PULL")]
    public void A_press_hotkey_writes_what_pressing_the_fcu_panels_own_row_writes(HotkeyAction action, string row)
    {
        Assert.Contains(row, MapKeys);
        var byHotkey = Sends((def, sim) => Assert.True(def.HandleHotkeyAction(action, sim, new SpeechCapture(), null!, null!)));
        var byPanel = Sends((def, sim) => def.HandleUIVariableSet(row, 1, def.GetVariables()[row], sim, new SpeechCapture()));
        Assert.NotEmpty(byHotkey);
        Assert.Equal(byPanel, byHotkey);
    }

    /// <summary>What a fresh definition writes while <paramref name="act"/> runs (tools review 2026-10-30: the test only
    /// re-typed the table, so HandleHotkeyAction's press branch was never driven).</summary>
    private static List<string> Sends(Action<MSFSBlindAssist.Aircraft.IniBuildsA350Definition, MSFSBlindAssist.SimConnect.SimConnectManager> act)
    {
        var sent = new List<string>();
        var sim = new MSFSBlindAssist.SimConnect.SimConnectManager(IntPtr.Zero);
        var def = new MSFSBlindAssist.Aircraft.IniBuildsA350Definition
        {
            CanLand = _ => true,
            Cached = (_, _) => null,
            Send = (_, rpn) => sent.Add(rpn),
            ReRead = (_, _) => { },
            Delay = _ => new TaskCompletionSource().Task,
        };
        def.Attach(sim);
        act(def, sim);
        return sent;
    }

    // Parity (2026-10-29): another aircraft's window key the A350 has a page for opens its MFD window on that page, pressed
    // with the KCCU's own page key: the NAV radios (Ctrl+N, the PMDG 737's and the iFly's window) on RAD NAV, the checklists
    // (Ctrl+Shift+C, the A380's live ECL) on C/L MENU.
    [Theory]
    [InlineData(HotkeyAction.SetNavRadios, "RADNAV")]
    [InlineData(HotkeyAction.ShowChecklistECL, "CL_MENU")]
    public void A_window_key_opens_the_mfd_on_the_a350_s_own_page(HotkeyAction action, string key)
    {
        Assert.Equal(key, A350Hotkeys.MfdPages[action]);
        Assert.Contains(key, MSFSBlindAssist.Aircraft.A350.Display.A350Kccu.FunctionKeys);
    }

    // The A32NX's DCDU key opens the mailbox, where the A350 shows those messages: as a page key it took the switch's earlier
    // case and the mailbox's never ran (found 2026-10-30).
    // Live 2026-10-30: the FMS tunes VOR 1 on NAV 1, VOR 2 on NAV 2 and the LS on NAV 3 (110.10 for IDBL), which the generic Output N does not read.
    [Fact]
    public void Output_n_says_the_vors_and_the_landing_system()
    {
        var data = new MSFSBlindAssist.SimConnect.SimConnectManager.NavRadioData
        {
            Nav1Freq = 115.2, Nav1HasNav = 1, Nav1Ident = "MIN", Nav1Name = "", Nav1HasDME = 1, Nav1DME = 12.34,
            Nav2Freq = 115.2, Nav2HasNav = 0, Nav2Ident = "", Nav2Name = "",
        };
        // The deviation lines carry no label in front (the owner, 2026-12-21): each ends in its beam's name.
        string ls = A350Hotkeys.LandingSystem(new[] { "Speed: 200 knots", "LS: 110.10, 23 NM, magenta", "LS course: 119, magenta", "On the localizer", "More than 2 dots below glideslope", "Heading: 119" });
        Assert.Equal("LS: 110.10, 23 NM. LS course: 119. On the localizer. More than 2 dots below glideslope", ls);
        var culture = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("sv-SE");
            Assert.Equal("VOR 1: 115.20, MIN, DME 12.3 nautical miles. VOR 2: 115.20, no signal. " + ls, A350Hotkeys.NavRadios(data, ls));
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = culture;
        }
    }

    // Final review (Important 2): the read above pins the frequency and the DME under a comma culture, never the glideslope's figure, and
    // every aircraft's Output N formats a radio through this one helper.
    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void Output_ns_glideslope_reads_the_same_under_de_DE_and_sv_SE(string culture)
    {
        var old = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            Assert.Equal("Nav 1: 110.10, IDBL, localizer course 119, glideslope 3.0 degrees, DME 12.3 nautical miles",
                MSFSBlindAssist.Services.NavRadioFormat.Single("Nav 1", 110.1, 1, 1, 1, 1, 12.34, 119, 3.0, "IDBL", ""));
        }
        finally { CultureInfo.CurrentCulture = old; }
    }

    [Fact]
    public void Output_n_says_when_the_pfd_shows_no_landing_system() =>
        Assert.Equal("LS not shown", A350Hotkeys.LandingSystem(new[] { "Speed: 200 knots" }));

    [Fact]
    public void Output_n_with_no_answer_from_the_radios_says_the_landing_system() =>
        Assert.Equal("NAV radio data unavailable. LS not shown", A350Hotkeys.NavRadios(null, "LS not shown"));

    [Fact]
    public void The_dcdu_key_is_no_mfd_page() => Assert.False(A350Hotkeys.MfdPages.ContainsKey(HotkeyAction.ShowDCDU));

    [Theory]
    [InlineData("Speed window", "250 knots, managed", "FCU speed 250 knots, managed")]
    [InlineData("Speed window", "Mach 0.85", "FCU speed mach 0.85, selected")]
    [InlineData("Speed window", "Mach 0.80, preset", "FCU speed mach 0.80, preset")]
    [InlineData("Speed window", "Managed", "FCU speed managed")]
    [InlineData("Heading window", "Heading 293", "FCU heading 293, selected")]
    [InlineData("Heading window", "Track 120, preset", "FCU track 120, preset")]
    [InlineData("Heading window", "Managed", "FCU heading managed")]
    [InlineData("Heading window", "Dashes", "FCU heading dashes")]
    [InlineData("Altitude window", "40000 feet, managed", "FCU altitude 40000 feet, managed")]
    [InlineData("V/S window", "V/S +1200 feet per minute", "FCU vertical speed +1200 feet per minute")]
    [InlineData("V/S window", "FPA -3.0 degrees", "FCU flight path angle -3.0 degrees")]
    [InlineData("V/S window", "V/S managed", "FCU vertical speed managed")]
    [InlineData("V/S window", "FPA managed", "FCU flight path angle managed")]
    public void An_fcu_window_reads_as_the_typed_entries_say_it(string window, string shown, string spoken) =>
        Assert.Equal(spoken, A350Hotkeys.FcuReadout(window, shown));

    // The owner, 2026-11-21 (KJFK, on approach): Shift+S, H and A read "FCU speed 245 knots", "FCU heading 270", "FCU altitude 6000 feet"
    // with the windows selected, while a managed window said so. Every other Airbus read-out, and the A350's dial call-out, says selected.
    [Theory]
    [InlineData("Speed window", "245 knots", "FCU speed 245 knots, selected")]
    [InlineData("Heading window", "Heading 270", "FCU heading 270, selected")]
    [InlineData("Altitude window", "6000 feet", "FCU altitude 6000 feet, selected")]
    public void A_selected_fcu_window_says_selected(string window, string shown, string spoken) =>
        Assert.Equal(spoken, A350Hotkeys.FcuReadout(window, shown));

    [Fact]
    public void A_baro_line_is_never_called_selected() =>
        Assert.Equal("QNH 1013 hectopascals", A350Hotkeys.FcuReadout("Captain baro", "QNH 1013 hectopascals"));

    [Fact]
    public void The_altimeter_reads_standard_or_both_units()
    {
        Assert.Equal("Altimeter standard", A350Hotkeys.Altimeter(3, 1013.25));
        // Hectopascals as the PFD draws them, rounded half up (live 2026-11-17): 1011.8 shows 1012.
        Assert.Equal("Altimeter: 1012, 29.88", A350Hotkeys.Altimeter(0, 1011.8));
    }

    [Fact]
    public void The_altimeter_is_invariant_under_a_comma_culture()
    {
        var old = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            Assert.Equal("Altimeter: 1012, 29.88", A350Hotkeys.Altimeter(0, 1011.8));
        }
        finally { CultureInfo.CurrentCulture = old; }
    }

    [Theory]
    [InlineData(0, "Flaps Up")]
    [InlineData(1, "Flaps 1")]
    [InlineData(2, "Flaps 2")]
    [InlineData(3, "Flaps 3")]
    [InlineData(4, "Flaps Full")]
    public void Flaps_read_the_handle_as_the_a380_does(double handle, string spoken) =>
        Assert.Equal(spoken, A350Hotkeys.Flaps(handle));

    [Fact]
    public void The_gear_reads_its_lever() // the A350 gear lever row: 0 up, 1 down
    {
        Assert.Equal("Gear up", A350Hotkeys.Gear(0));
        Assert.Equal("Gear down", A350Hotkeys.Gear(1));
    }

    // W and Shift+W read the SD's own figures (the permanent data line, in the aircraft's unit): what the pilot sees.
    [Fact]
    public void Gross_weight_reads_the_sds_figures_in_either_unit_with_the_cg()
    {
        var kg = new[] { "TAT: +29 °C, green", "Gross weight: 199400 KG, green", "Gross weight CG: 30.1 %, green" };
        Assert.Equal("Gross weight 199400 kilograms, center of gravity 30.1 percent MAC", A350Hotkeys.GrossWeight(kg, pounds: false));
        Assert.Equal("Gross weight 439600 pounds, center of gravity 30.1 percent MAC", A350Hotkeys.GrossWeight(kg, pounds: true));
        var lbs = new[] { "Gross weight: 439600 LBS, green", "Gross weight CG: -- %, cyan" };
        Assert.Equal("Gross weight 199400 kilograms", A350Hotkeys.GrossWeight(lbs, pounds: false));
        Assert.Equal("Gross weight not available", A350Hotkeys.GrossWeight(new[] { "Gross weight: -- KG, cyan" }, pounds: false));
    }

    [Fact]
    public void Gross_weight_is_invariant_under_a_comma_culture()
    {
        var old = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            Assert.Equal("Gross weight 199400 kilograms, center of gravity 30.1 percent MAC",
                A350Hotkeys.GrossWeight(new[] { "Gross weight: 199400 KG, green", "Gross weight CG: 30.1 %, green" }, pounds: false));
        }
        finally { CultureInfo.CurrentCulture = old; }
    }

    // Plan 07 Task 7, live 2026-11-02 on 1.2.8 with OIS SETTINGS' AIRCRAFT WEIGHT UNITS at LBS: the SD drew "Gross weight: 313500 LBS"
    // (the sim's TOTAL WEIGHT 313455 lb) and "Fuel on board: 4800 LBS" (the stock fuel 4808 lb that F reads). W and Shift+W say the asked
    // unit from it, the same under a comma culture.
    [Fact]
    public void Gross_weight_from_the_aircraft_in_pounds_reads_under_de_DE()
    {
        var old = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            var lbs = new[] { "Gross weight: 313500 LBS, green", "Gross weight CG: 26.1 %, green" };
            Assert.Equal("Gross weight 313500 pounds, center of gravity 26.1 percent MAC", A350Hotkeys.GrossWeight(lbs, pounds: true));
            Assert.Equal("Gross weight 142200 kilograms, center of gravity 26.1 percent MAC", A350Hotkeys.GrossWeight(lbs, pounds: false));
        }
        finally { CultureInfo.CurrentCulture = old; }
    }

    // X: the stock transponder code, the squawk call-out's own source (the owner, 2026-12-20: "The sim has a stock var for
    // squawk"). X read the code off the captain's RMP, whose squawk line gives way to a message ("VHF1 RECEPTION NOT SELECTED",
    // on 2026-12-19): with VHF1 reception off it said "Squawk not shown" for his whole flight.
    [Fact]
    public void The_squawk_is_the_stock_code_whatever_the_rmp_shows()
    {
        var message = new[] { "VHF1: active 121.850, white; standby 124.300, cyan", "VHF1 RECEPTION NOT SELECTED, white" };
        Assert.Equal("Squawk 6523", A350Hotkeys.Squawk(0x6523, message));
        Assert.Equal("Squawk 6523", A350Hotkeys.Squawk(0x6523, null));
        Assert.Equal("Squawk 6523", A350Hotkeys.Squawk(0x6523, Array.Empty<string>()));
    }

    // The mode stays as the captain's RMP shows it beside its squawk; 2.0.0 draws none out of standby (v2_rmp1_vhf).
    [Fact]
    public void The_squawk_adds_the_mode_the_rmps_line_shows()
    {
        var standby = new[] { "VHF1: active 121.900, white; standby 118.700, cyan", "SQUAWK : 1272 - STBY, white" };
        Assert.Equal("Squawk 1272, standby", A350Hotkeys.Squawk(0x1272, standby));
        Assert.Equal("Squawk 4512, auto", A350Hotkeys.Squawk(0x4512, new[] { "SQUAWK : 4512 - AUTO, white" }));
        Assert.Equal("Squawk 2000", A350Hotkeys.Squawk(0x2000, new[] { "SQUAWK : 2000, white" }));
    }

    /// <summary>Output X pressed with no display running, the stock transponder code read as <paramref name="code"/>: what it says.</summary>
    private static IReadOnlyList<string> X(double? code)
    {
        var def = new MSFSBlindAssist.Aircraft.IniBuildsA350Definition { Cached = (_, key) => key == A350RadioCallouts.SquawkKey ? code : null };
        var sim = new MSFSBlindAssist.SimConnect.SimConnectManager(IntPtr.Zero);
        def.Attach(sim);
        var speech = new SpeechCapture();
        Assert.True(def.HandleHotkeyAction(HotkeyAction.ReadSquawkCode, sim, speech, null!, null!));
        return speech.All;
    }

    // The key needs no display: it said "The A350 displays are not available yet." or the RMP's dark sentence before.
    [Fact]
    public void X_says_the_stock_code_with_no_display_running() => Assert.Equal(new[] { "Squawk 6523" }, X(0x6523));

    [Fact]
    public void X_says_the_squawk_is_not_available_until_it_has_been_read() => Assert.Equal(new[] { "Squawk not available" }, X(null));

    [Fact]
    public void A_characteristic_speed_reads_in_knots_or_says_it_is_not_shown()
    {
        Assert.Equal("V L S 166 knots", A350Hotkeys.Speed("V L S", 165.911));
        Assert.Equal("V F E next not shown", A350Hotkeys.Speed("V F E next", 0));
    }

    /// <summary>Output Shift+5 pressed with the captain's PFD drawing <paramref name="fixture"/> (none: no display running), every
    /// variable reading <paramref name="everyVariable"/>: what it says.</summary>
    private static async Task<IReadOnlyList<string>> Shift5(string? fixture, double? everyVariable)
    {
        var def = new MSFSBlindAssist.Aircraft.IniBuildsA350Definition { Cached = (_, _) => everyVariable };
        var sim = new MSFSBlindAssist.SimConnect.SimConnectManager(IntPtr.Zero);
        def.Attach(sim);
        if (fixture != null)
        {
            var captain = A350Fixtures.OwnOf(fixture + ".json", "PFD")!;
            def.Pfd = A350PfdMonitorTests.Showing(s => s == MSFSBlindAssist.Aircraft.A350.Display.A350Screen.CaptainPfd ? captain : null, _ => false, _ => { });
            for (int t = 0; t < 8; t++) await def.Pfd.TickAsync();
        }
        var speech = new SpeechCapture();
        Assert.True(def.HandleHotkeyAction(HotkeyAction.ReadSpeedVS, sim, speech, null!, null!));
        return speech.All;
    }

    // Plan v2-06 Task 5: 2.0.0 keeps no variable for the alpha protection and alpha max speeds (INI_V_ALPHA_PROT_SPEED and
    // INI_V_ALPHA_MAX_SPEED are gone and read 0). Shift+5 reads them where the PFD's
    // speed scale draws them, the top of its amber-and-black band and of its red band, in whole knots. No committed capture draws either
    // band inside the visible scale, so on every one the reader gives no
    // speed, and the captain's PFD at flaps FULL with every variable reading 150 says them not available: never a variable's value.
    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public async Task The_speed_readout_says_the_alpha_speeds_from_their_2_0_0_source(string culture)
    {
        var old = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            Assert.Equal("Alpha protection speed 125 knots, alpha max 117 knots", A350Hotkeys.AlphaSpeeds(125.4, 116.5));
            Assert.Equal("Alpha protection speed 125 knots, alpha max not available", A350Hotkeys.AlphaSpeeds(125.4, null));
            foreach (var capture in A350PfdFlightTests.Captures())
                Assert.Equal<(double?, double?)>((null, null),
                    MSFSBlindAssist.Aircraft.A350.Display.A350Pfd.AlphaSpeeds(A350PfdFlightTests.Own((string)capture[0], (string)capture[1])));
            Assert.Equal(new[] { "Alpha protection not available" }, await Shift5("v2_pfd_cpt_flight_flaps_full", 150));
        }
        finally { CultureInfo.CurrentCulture = old; }
    }

    // The A350's PFD shows no stall speed: its low-speed bands start at alpha protection. An alpha speed unread is said as "not
    // available", the speeds that are read beside it; a 0 (what the gone variables read on 2.0.0, and 1.2.8's clean climb) is never
    // said as a speed.
    [Fact]
    public async Task An_unread_alpha_speed_is_said_as_not_available()
    {
        Assert.Equal("Alpha protection not available", A350Hotkeys.AlphaSpeeds(null, null));
        Assert.Equal("Alpha protection not available, alpha max 116 knots", A350Hotkeys.AlphaSpeeds(null, 116));
        Assert.Equal("Alpha protection not available", A350Hotkeys.AlphaSpeeds(0, 0));
        Assert.Equal(new[] { "Alpha protection not available" }, await Shift5(null, 0));
        Assert.Equal(new[] { "Alpha protection not available" }, await Shift5(null, null));
    }

    // Plan v2-06 Task 5: every Output read-out reads a source 2.0.0 has. A streamed read-out variable is registered and on no list of
    // what 2.0.0 dropped (Fixtures/variables-gone-in-2.0.0.txt); a literal name a read-out reads is registered too; and the
    // read-outs' code names no gone variable at all: what 1.2.8 read from one (the alpha speeds) is drawn, from the PFD.
    [Fact]
    public void Every_output_key_reads_a_registered_or_drawn_source()
    {
        var gone = new HashSet<string>(A350VanishedVariablesTests.Gone(), StringComparer.OrdinalIgnoreCase);
        var variables = new MSFSBlindAssist.Aircraft.IniBuildsA350Definition().GetVariables();
        var names = new HashSet<string>(variables.Values.Select(v => v.Name), StringComparer.OrdinalIgnoreCase);
        foreach (var name in A350Hotkeys.ReadoutVars)
        {
            Assert.False(gone.Contains(name), $"{name}: a read-out variable gone in 2.0.0");
            Assert.True(names.Contains(name), $"{name}: a read-out variable nothing registers");
        }
        foreach (var file in new[] { "Aircraft/A350/A350Hotkeys.cs", "Aircraft/IniBuildsA350Definition.Hotkeys.cs" })
        {
            string code = File.ReadAllText(Path.Combine(ClaudeContextBudgetTests.RepoRoot(), "MSFSBlindAssist", file));
            var named = gone.Where(v => System.Text.RegularExpressions.Regex.IsMatch(code, $@"\b{System.Text.RegularExpressions.Regex.Escape(v)}\b",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase)).OrderBy(v => v, StringComparer.Ordinal).ToList();
            Assert.True(named.Count == 0, $"{file} names variables gone in 2.0.0: {string.Join(", ", named)}");
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(code, @"CachedInput\(simConnect, ""([^""]+)""\)"))
                Assert.True(names.Contains(m.Groups[1].Value), $"{file} reads {m.Groups[1].Value}, which nothing registers");
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(code, @"\bCached\(simConnect, ""([^""]+)""\)"))
                Assert.True(variables.ContainsKey(m.Groups[1].Value), $"{file} reads the key {m.Groups[1].Value}, which nothing registers");
        }
    }

    // CORE-17: a figure another program drew is parsed as such, so "Infinity" (or "NaN") is no figure, never a weight said.
    [Fact]
    public void A_gross_weight_that_is_no_number_is_not_available()
    {
        Assert.Equal("Gross weight not available", A350Hotkeys.GrossWeight(new[] { "Gross weight: Infinity KG, green" }, pounds: false));
    }
}
