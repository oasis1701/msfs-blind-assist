using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.Tools.A350Capture;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>What the recordings of the flight from Dubai to Doha (2026-12-24, kept with tools/A350Capture) prove of the readers: for each,
/// the lines it was kept for, read as the app's windows and status displays read them. The head-up display's are in
/// <see cref="A350HudTests"/>, the checklists' in <see cref="A350MfdPageTests"/>. Only lines checked against the drawn texts stand here.</summary>
public class A350FlightRecordingTests
{
    private static void Reads(string fixture, string[] lines)
    {
        var read = CaptureText.Read(A350Fixtures.Capture(fixture + ".json"));
        Assert.All(read, p => Assert.Null(p.Note));   // each display has its reader, is lit, and none threw
        var said = read.SelectMany(p => p.Lines).ToList();
        foreach (string line in lines) Assert.Contains(line, said);
    }

    [Theory]
    [InlineData("v2_ewd_fuel_leak_question", "FUEL L WING TK LEVEL LO, amber", "? FUEL LEAK SUSPECTED ?, white", "YES or NO, white (YES selected)")]
    [InlineData("v2_unit_center_upper_flight1_098", "FUEL L+R WING TK LEVEL LO, amber", "CROSSFEED A: ON, cyan (selected)", "CROSSFEED B: ON, cyan")]
    [InlineData("v2_unit_center_upper_flight1_099", "CROSSFEED A ON, white", "CROSSFEED B ON, white", "CLEAR, cyan (selected, to do)")]
    public void A_procedure_reads_its_question_and_which_step_is_selected(string fixture, params string[] lines) => Reads(fixture, lines);

    [Theory]
    [InlineData("v2_unit_center_upper_ground1_047", "CABIN: READY, cyan", "TO CONFIG: TEST, cyan", "N/W STEER DISC, amber", "Engine 1 start valve: closed, green")]
    [InlineData("v2_unit_center_upper_flight1_002", "CABIN: READY, green", "TO CONFIG NORMAL, green", "WXR/PWS ON, green", "Pitch trim: 4.6 UP, green")]
    [InlineData("v2_unit_center_upper_flight1_006", "T.O INHIBIT, magenta", "CABIN READY, green", "Left elevator: down 10 percent, green")]
    [InlineData("v2_unit_center_upper_flight1_073", "LDG GEAR DOWN, green", "FLAPS: LDG, green", "GND SPLR: ARM, green", "Pack 1 inlet: flow, green")]
    [InlineData("v2_unit_center_upper_flight1_081", "REV, green", "LDG INHIBIT, magenta", "Brake 6 temperature: 40 °C, green")]
    [InlineData("v2_unit_center_upper_flight1_084", "COMPANY MSG, amber", "AUTO BRK OFF, green")]
    public void The_takeoff_and_landing_memos_read_done_and_to_do(string fixture, params string[] lines) => Reads(fixture, lines);

    [Theory]
    [InlineData("v2_unit_center_upper_powerup1_002", "MAILBOX NOT AVAIL", "FWS FWS 1+2 & CPIOM FAULT, amber", "Gross weight: -- KG, cyan")]
    [InlineData("v2_unit_center_upper_ground1_006", "Door 1L: open, amber", "Forward cargo door: open, amber", "MSG 1/2", "PGE 1/3")]
    [InlineData("v2_unit_center_upper_flight1_043", "Door 1L: closed, green; slide armed, white", "DEST EFOB, amber")]
    [InlineData("v2_unit_center_upper_flight1_044", "Door 1L: closed, green; slide armed, white", "Door 4R: closed, green; slide armed, white")]
    [InlineData("v2_unit_center_upper_flight1_065", "OVERSPEED, red", "VFE: 195, red", "Landing elevation: 50 FT, green")]
    [InlineData("v2_unit_center_upper_flight1_092", "APU generator voltage: 0 V, amber", "APU bleed valve: closed, green", "FLAP OPEN, green")]
    public void The_warnings_and_the_system_pages_read(string fixture, params string[] lines) => Reads(fixture, lines);

    [Theory]
    [InlineData("v2_isis1_powerup1_001", "ATT flag, red", "SPD flag, red", "ALT flag, red", "INIT 90 s, red")]
    [InlineData("v2_sfd_powerup1_001", "ATT flag, red", "SPD flag, red", "ALT flag, red", "INIT 90 s, red")]
    [InlineData("v2_snd_powerup1_001", "INIT 90 s, red")]
    [InlineData("v2_isis1_flight1_008", "Speed: 218 knots", "Altitude: 22233 feet", "Pitch: 7.5 degrees up", "Baro: 1019, cyan", "Heading source: IR3, white")]
    [InlineData("v2_sfd_flight1_008", "Speed: 218 knots", "Altitude: 22233 feet", "Pitch: 7.5 degrees up", "Baro: 1019, cyan", "Heading source: IR3, white")]
    [InlineData("v2_snd_cruise", "Ground speed: 426, green", "Heading: 246, white", "Position source: GPIR3, white")]
    public void The_standby_displays_read_starting_and_in_flight(string fixture, params string[] lines) => Reads(fixture, lines);

    [Theory]
    [InlineData("v2_rmp1_datalink", "DATALINK ROUTER, white", "COM STATUS >, white", "VHF PROVIDER >, white")]
    [InlineData("v2_rmp1_comstatus", "VHF 3: EQPT STATUS DATA, DTLNK COM STATUS AVAIL, green", "SAT: EQPT STATUS DATA, DTLNK COM STATUS AVAIL, green")]
    [InlineData("v2_rmp1_ground1_004", "DATALINK INIT, white", "A/L IDENT: IN / INI, green")]
    [InlineData("v2_rmp1_ground1_006", "SCAN MODE: AUTO, green", "ACTIVE PROVIDER: CONNECTED, white", "MAN SCAN ACTIVATE, cyan")]
    [InlineData("v2_rmp1_flight1_002", "VHF1: active 118.750, white; standby 128.200, cyan; selected to transmit, green", "SQUAWK : 2441, white")]
    public void The_radios_datalink_pages_and_an_entry_under_way_read(string fixture, params string[] lines) => Reads(fixture, lines);

    [Theory]
    [InlineData("v2_unit_center_lower_flight1_014", "DIRECT TO: VEGEK, temporary, combo box, editable, collapsed", "DIRECT, check box, checked, temporary")]
    [InlineData("v2_unit_center_lower_flight1_015", "LEG RNP 1.00", "Destination OTHH34R: time none, EFOB none T, distance 246 NM, button")]
    [InlineData("v2_unit_center_lower_flight1_017", "Destination OTHH34R: time 13:08, EFOB 3.5 T, distance 276 NM, button")]
    [InlineData("v2_unit_center_lower_flight1_034", "UNDO *, button", "INSERT * TMPY, button", "DEST, button, dimmed")]
    [InlineData("v2_unit_center_lower_flight1_050", "TOSNA   TOSN2V 256° 15  \"    *FL220 12:50, ALT constraint met, button")]
    [InlineData("v2_unit_center_lower_flight1_053", "DISCONTINUITY, button", "OTHH34L C336° 336° 7   135  *70    13:10 FPA -3.0, ALT constraint met, button")]
    [InlineData("v2_unit_center_lower_flight1_063", "MUXED   TOSN2V 155° 4   *220 *3500  13:06, SPD constraint met, ALT constraint met, button")]
    [InlineData("v2_unit_center_lower_ground1_002", "460     C299° 299° 1        FL004, temporary, ALT constraint, button")]
    [InlineData("v2_unit_center_lower_ground1_003", "DB586   NABI3F 242° 4   190  2500, SPD constraint, ALT constraint, button")]
    public void The_flight_plan_reads_its_constraints_predictions_and_revisions(string fixture, params string[] lines) => Reads(fixture, lines);

    [Theory]
    [InlineData("v2_unit_center_lower_flight1_029", "RWY, combo box, expanded", "34L 4250M, button", "TRANS, combo box, collapsed, dimmed", "Scratchpad: D-ATIS RECEIVED, edit")]
    [InlineData("v2_unit_center_lower_flight1_031", "APPR, combo box, expanded", "ILS34L, button", "RNV34L, button")]
    [InlineData("v2_unit_center_lower_ground1_008", "ILS34R, button", "RNV34R, button", "APPR 34R, FREQ/CHAN none, VIA NONE, STAR none, TRANS none, temporary")]
    [InlineData("v2_unit_center_lower_flight1_081", "CLB, tab, selected, active", "ACTIVATE APPR ?", "CANCEL, button", "CONFIRM *, button")]
    [InlineData("v2_unit_center_lower_ground1_043", "REQUEST FOR RWY: 12L, edit", "TOGA, check box, checked", "FLEX, check box, not checked", "SEND T.O REQUEST, button, dimmed")]
    [InlineData("v2_unit_center_lower_ground1_058", "MSG RECORD/ALL MSG", "1020Z TO OMDB REQ ATIS OMDB, button", "PRINT *, button, dimmed")]
    [InlineData("v2_unit_center_lower_ground1_076", "Airport: OMDB, edit", "UPDATE OR PRINT, button", "OMDB DUBAI INTL ARPT, INFO ECHO. 1000Z.", "30R. WIND 350 AT 10. CAVOK. TEMP 24, DP")]
    public void The_arrival_performance_and_atc_pages_read(string fixture, params string[] lines) => Reads(fixture, lines);

    [Theory]
    [InlineData("v2_unit_inner_left_ground1_005", "FMA vertical: ALT, cyan", "Parking brake: on", "Altitude: -128 feet, green")]
    [InlineData("v2_unit_inner_left_ground1_027", "FMA vertical: CLB, cyan", "Heading: 007", "Procedure: NABI3F, green")]
    [InlineData("v2_unit_inner_left_flight1_038", "FMA autothrust: MAN, white; FLX, white; +67, cyan; BRK RTO, cyan", "FMA lateral: RWY, green; NAV, cyan", "V1: 139, cyan")]
    [InlineData("v2_unit_inner_left_flight1_049", "FMA vertical: SRS, green; CLB, cyan", "S speed: 166, green", "Vertical speed: 6400 feet per minute up, amber", "AP OFF, red")]
    [InlineData("v2_unit_inner_left_flight1_055", "FMA autothrust: MAN; TOGA, white", "Traffic AXB137, 2300 feet below, descending, speed 160, white")]
    [InlineData("v2_unit_inner_left_flight1_066", "FMA autothrust: MAN; TOGA; LVR CLB, white", "Bank: 34 degrees left", "Green dot: 186, green", "Cross track error: 0.2 NM left, green")]
    [InlineData("v2_unit_inner_left_flight1_076", "Heading: 051", "MORA: 1600 feet, magenta")]
    [InlineData("v2_unit_inner_left_flight1_170", "FMA lateral: NAV, green; EXTEND SPD BRK, white", "Speed target: 250, magenta", "Vertical display: Flaps 1 point, white: 26 NM, 3500 feet", "Flaps 2 point, white")]
    [InlineData("v2_unit_inner_left_flight1_202", "FMA lateral: ROLL OUT, green", "FMA approach: LAND3; DUAL, white", "DECEL, green", "0.2 dots left of localizer", "Position: 16R-34L, yellow")]
    [InlineData("v2_unit_inner_left_flight1_203", "AUTO BRK OFF, amber", "LDG 34L WET-5, green")]
    [InlineData("v2_unit_inner_right_flight1_170", "FMA lateral: LOC*, green", "FMA approach: LAND3; SINGLE, white", "Linear deviation: 900 feet below the profile, green", "VFE next: 212, amber")]
    [InlineData("v2_unit_inner_right_flight1_187", "FMA lateral: FLARE, green", "FMA engagement: AP1+2; 1 FD 2, white", "Radio altitude: 5, amber", "On the localizer")]
    public void The_pfd_and_the_nd_read_from_the_stand_to_the_rollout(string fixture, params string[] lines) => Reads(fixture, lines);

    // Dubai's stand, 2026-12-24: the speed brake lever at half and at full, V1 off the speed scale beside the V2 target.
    [Theory]
    [InlineData("v2_pfd_spoilers_half", "Speed brake: half, green", "V1: 138, cyan", "Speed target: 148, magenta")]
    [InlineData("v2_pfd_spoilers_full", "Speed brake: full, green")]
    public void The_pfd_reads_the_speed_brake_its_wing_symbol_draws(string fixture, params string[] lines) => Reads(fixture, lines);

    // The other flight's recordings of the same symbol: the ground spoilers armed on the final, out on the runway.
    [Theory]
    [InlineData("v2_pfd_cpt_flight2_final_gs_loc", "Ground spoilers: armed, cyan")]
    [InlineData("v2_pfd_cpt_flight2_stopped_on_runway", "Ground spoilers: extended, green")]
    public void The_pfd_reads_the_ground_spoilers_its_wing_symbol_draws(string fixture, params string[] lines) => Reads(fixture, lines);

    // OTHH 34L's arrivals, open: 22 under nine rows, before and after Page Down.
    [Theory]
    [InlineData("v2_mfd_star_list_p1", "STAR, combo box, expanded", "NONE, button, highlighted", "LAEB1J, button, more below")]
    [InlineData("v2_mfd_star_list_p2", "LAEB1L, button, more above", "TOSN2J, button", "TOVO2L, button, highlighted, more below")]
    [InlineData("v2_mfd_dir_list", "DIRECT TO: none, combo box, editable, expanded", "TOSNA, button, more below")]
    public void An_open_list_says_where_it_goes_on(string fixture, params string[] lines) => Reads(fixture, lines);

    [Theory]
    [InlineData("v2_mfd_dir_crs_in", "CRS IN, check box, checked, temporary", "CRS IN: 282°, temporary, edit", "CRS OUT, check box, not checked, dimmed")]
    [InlineData("v2_mfd_cl_approach", "BARO REF: blank (BOTH), check box, not checked", "SEAT BELTS ON, check box, checked", "MINIMUM: blank, check box, not checked")]
    [InlineData("v2_mfd_cl_landing", "LDG, button", "LDG GEAR DOWN, check box, checked", "GND SPLRs: ARM, check box, not checked")]
    public void The_direct_to_course_and_the_open_checklists_read(string fixture, params string[] lines) => Reads(fixture, lines);

    // 128.200 as it was typed, each digit drawn alone: one entry, not a line a digit.
    [Fact]
    public void Digits_being_typed_into_the_radio_read_as_one_entry()
    {
        var lines = A350RmpPage.Read(A350Fixtures.Capture("v2_rmp1_flight1_002.json"));
        Assert.Equal(new[]
        {
            "VHF1: active 118.750, white; standby 128.200, cyan; selected to transmit, green", "VHF2: active 121.500, white; standby 124.850, white",
            "VHF3: active DATA, white; standby 121.500, white", "SQUAWK : 2441, white",
        }, lines.Select(l => l.Spoken));
        // Typed is not loaded: a tune's read-back never takes it for the standby.
        Assert.Null(A350RmpPage.VhfHz(lines, 1, active: false));
        Assert.Equal(118_750_000, A350RmpPage.VhfHz(lines, 1, active: true));
        Assert.Equal(124_850_000, A350RmpPage.VhfHz(lines, 2, active: false));
        Assert.True(A350RmpPage.IsRadio(lines, 1));
    }

    // MOBUL passed beside the ground speed on the take-off run, and stood in it: "Ground speed: MOBUL 58".
    [Fact]
    public void A_waypoint_beside_the_ground_speed_stays_out_of_it()
    {
        var lines = Nd("v2_unit_inner_left_flight1_038");
        Assert.Contains("Ground speed: 58, green", lines);
        Assert.Contains("True airspeed: 64, green", lines);
        Assert.Contains("MOBUL, green", lines);
    }

    // The runway's label 30R lay almost where a target's flight ID is drawn: "Traffic 30R" and KNE205 as a map name before.
    [Fact]
    public void A_target_is_named_by_its_flight_id_not_by_a_runway_label()
    {
        var lines = Nd("v2_unit_inner_left_ground1_027");
        Assert.Contains("Traffic KNE205, 700 feet above, descending, speed 195, white", lines);
        Assert.Contains(lines, l => l.StartsWith("Traffic A6-KOX, 1600 feet above", StringComparison.Ordinal) && l.EndsWith(", speed 115, white", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, l => l.StartsWith("Traffic 30R", StringComparison.Ordinal));
        Assert.All(lines.Where(l => l.Contains("KNE205", StringComparison.Ordinal)), l => Assert.Contains("Traffic KNE205", l));   // no map name
    }

    private static List<string> Nd(string fixture) =>
        CaptureText.Read(A350Fixtures.Capture(fixture + ".json")).SelectMany(p => p.Lines).ToList();

    // The metric altitudes: the setting and the altitude each have a line of their own on the PFD.
    [Fact]
    public void The_pfd_reads_the_metric_altitudes() =>
        Reads("v2_pfd_metric_alt", new[] { "Selected altitude in meters: 6710, cyan", "Altitude in meters: 6710, green", "Altitude: 21999 feet, green" });

    // The airport map's ARPT SEL tab: which way of naming the airport is picked, and the keys the tab grays.
    [Fact]
    public void The_nd_window_reads_the_airport_selection_tab() =>
        Reads("v2_nd_tab_arptsel", new[] { "Window: ARPT SEL tab, selected", "Window: ICAO, selected", "Window: DISPLAY AIRPORT button, grey" });

    // The ECP's ALL key at Dubai's stand B1 (2026-12-24): for a few seconds a menu of its fourteen pages lies over the permanent data. Its
    // names stood in them ("Flight time: EL/AC, white; 00:00, green"); now one line, and only what the menu leaves in sight after it.
    [Theory]
    [InlineData("v2_unit_center_upper_page_menu_fctl", "F/Ctl page", "F/CTL")]
    [InlineData("v2_unit_center_upper_page_menu_eng", "Engine page", "ENG")]
    public void The_page_menu_reads_as_one_line_and_leaves_the_permanent_data_clean(string fixture, string head, string on)
    {
        var lines = SystemPage(fixture);
        Assert.Equal(head, lines[0]);
        Assert.Equal(new[]
        {
            "Page menu: ENG, DOOR, WHEEL, FUEL, EL/AC, EL/DC, HYD, F/CTL, APU, BLEED, COND, PRESS, VIDEO, C/B; on " + on,
            "Permanent data:", "Gross weight CG: -- %, cyan", "Fuel on board: 12000 KG, green",
        }, lines.TakeLast(4));
    }

    // ALL's last page, after VIDEO: C/B, on which iniBuilds draws its title and one amber "CB". It read "not readable yet".
    [Fact]
    public void The_cb_page_reads_what_little_it_draws() => Assert.Equal(new[]
    {
        "C/B page", "CB, amber", "Permanent data:", "TAT: +17 °C, green", "Flight time: 00:00, green", "Gross weight: -- KG, cyan",
        "SAT: +17 °C, green", "Gross weight CG: -- %, cyan", "UTC: 21:58:00, green", "Fuel on board: 12000 KG, green",
    }, SystemPage("v2_unit_center_upper_cb_page"));

    /// <summary>The SD window's text of a unit's recording, on the page its draw shows.</summary>
    private static string[] SystemPage(string fixture)
    {
        var unit = A350Fixtures.Capture(fixture + ".json");
        return A350SdText.Build(unit, A350SdPage.PageOf(A350Ewd.Read(unit).SystemDisplay) ?? A350SdText.UnreadablePage).Split("\r\n");
    }

    // Every recording of the flight is named by a test, here or in the class it belongs to: one nobody reads proves nothing.
    [Fact]
    public void Every_recording_of_the_flight_is_named_in_a_test()
    {
        string tests = Path.GetDirectoryName(A350Fixtures.Dir)!;
        string source = string.Join("\n", Directory.EnumerateFiles(tests, "*.cs").Select(File.ReadAllText));
        var hud = System.Text.RegularExpressions.Regex.Matches(source, "InlineData\\(\"(\\d{3})\"|v2_hud_cpt_flight1_(\\d{3})")
            .Select(m => "v2_hud_cpt_flight1_" + m.Groups[1].Value + m.Groups[2].Value).ToHashSet();
        var unread = Directory.EnumerateFiles(A350Fixtures.Dir, "v2_*.json").Select(f => Path.GetFileNameWithoutExtension(f)!)
            .Where(f => System.Text.RegularExpressions.Regex.IsMatch(f, "_(flight1|ground1|powerup1)_\\d{3}$"))
            .Where(f => !hud.Contains(f) && !source.Contains($"\"{f}", StringComparison.Ordinal)).ToList();
        Assert.True(unread.Count == 0, "no test names: " + string.Join(", ", unread));
    }
}
