using System.Globalization;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>
/// Every 2.0.0 MFD page family read once, line by line (plan v2-03 Task 7): for each family with no line-level test before, one
/// capture's page as the reader says it, each line checked against the capture's own texts and places. The page's own lines only:
/// from the title bar down (a click point at y 100 or more) to the scratchpad's CLEAR INFO key, the frame above (the system's menu,
/// the flight number, the page keys) and the scratchpad left to their own tests. All the captain's MFD (side 0) on the stand at EDHI.
/// Families with a line-level test of their own are not repeated here: F-PLN, FUEL&amp;LOAD, POSITION/REPORT and TIME, PRINTER,
/// SURV CONTROLS, the lateral revision menu, ACTIVE's open menu, the open list box and the FCU BKUP AFS keys.
/// </summary>
public class A350MfdEveryPageTests
{
    private const float FrameBottom = 100;

    /// <summary>The page's own lines: below the frame, above the scratchpad (with the frame for a capture whose open menu is the
    /// frame's).</summary>
    private static List<string> Body(string fixture, bool withFrame = false) =>
        A350MfdFixtures.Lines(fixture, 0).TakeWhile(l => l.Spoken != "CLEAR INFO button")
            .Where(l => withFrame || l.ClickY >= FrameBottom)
            .Select(l => l.Spoken).ToList();

    // DEPARTURE REQUEST's three textured keys, none with a text: the delete key on the title row (its icon a stroke, the X), and
    // the request list's scroll pair, one under the other left of the form (each icon one small white fill, no stroke) beside
    // the list's drawn scroll track. Only the first is the delete key.
    [Theory]
    [InlineData("v2_mfd_atc_departure_request")]
    [InlineData("v2_mfd_atc_departure_request_filled")]
    public void Only_the_title_rows_key_is_named_delete_and_the_pair_is_named_scroll(string fixture)
    {
        var lines = A350MfdFixtures.Lines(fixture, 0);
        var delete = Assert.Single(lines, l => l.Spoken == "Delete request button");
        Assert.Equal((560f, 172f), (delete.ClickX, delete.ClickY));
        var up = Assert.Single(lines, l => l.Spoken == "Scroll up button");
        Assert.Equal((517f, 564f), (up.ClickX, up.ClickY));
        var down = Assert.Single(lines, l => l.Spoken == "Scroll down button");
        Assert.Equal((517f, 608f), (down.ClickX, down.ClickY));
        Assert.DoesNotContain(lines, l => l.Spoken == "Unnamed key");
    }

    // Across every 2.0.0 capture, both MFDs: as many keys read "Delete request button" as there are textured keys with the
    // delete key's signature in the capture itself (a stroke inside the key, beside a title ending in REQUEST on its row), and
    // no key reads "Unnamed key".
    [Fact]
    public void Every_delete_key_name_stands_on_a_key_with_the_delete_signature()
    {
        foreach (var fixture in A350MfdFixtures.All())
            for (int side = 0; side < 2; side++)
            {
                if (A350MfdFixtures.Reading(fixture, side).Shown is not { } shown) continue;
                var own = shown.Capture;
                var shapes = own.Shapes ?? Array.Empty<DrawnShape>();
                int signed = own.Elements.Where(e => e.Class == "BaseTexturedButton" && e.RectW > 0 && e.RectH > 0)
                    .Select(e => (e.X, e.Y, e.RectW, e.RectH)).Distinct()
                    .Count(k => shapes.Any(s => s.Kind == "stroke" && s.Image == 0 && s.X0 >= k.X && s.X1 <= k.X + k.RectW
                            && s.Y0 >= k.Y && s.Y1 <= k.Y + k.RectH)
                        && own.Texts.Any(t => t.Text.EndsWith("REQUEST", StringComparison.Ordinal) && t.X < k.X
                            && t.Y >= k.Y && t.Y <= k.Y + k.RectH));
                var lines = A350MfdShapes.ReadCapture(own);
                int named = lines.Count(l => l.Spoken == "Delete request button");
                Assert.True(signed == named, $"{fixture} side {side}: {named} named delete, {signed} with the signature");
                // Every textured key in the captures is named: none reads "Unnamed key".
                Assert.DoesNotContain(lines, l => l.Spoken == "Unnamed key");
            }
    }

    // A textured key on a request page with neither signature (no stroke, no mark beside a scroll track) is named for what it
    // is not known to be: "Unnamed key", never the delete key.
    [Fact]
    public void A_textured_key_with_neither_signature_reads_unnamed()
    {
        var screen = new MfdScreen(0, "", true,
            new[] { new MfdScreenText("REQUEST", 34, 137, A350Rgba.Of("black"), MfdScreenText.PageOwn, A350Rgba.Of("grey")) },
            new[]
            {
                new MfdScreenElement("button", "BaseTexturedButton", 600, 400, 42, 40, MfdElementState.Shown | MfdElementState.Enabled, 0, 0),
            });
        var lines = A350MfdPage.Read(screen);
        var key = Assert.Single(lines, l => l.Kind == "button");
        Assert.Equal("Unnamed key", key.Spoken);
        Assert.Equal((621f, 420f), (key.ClickX, key.ClickY));
    }

    private static void Check(string fixture) =>
        Assert.Equal(Expected[fixture], Body(fixture, withFrame: fixture == "v2_mfd_selector_open"));

    // A comma-decimal PC reads every page as an English one: the decimals of PERF, HOLD, POSITION and DATA/STATUS keep their point.
    [Theory]
    [InlineData("v2_mfd_perf_clb", "de-DE")]
    [InlineData("v2_mfd_active_perf", "sv-SE")]
    [InlineData("v2_mfd_hold_tmpy", "de-DE")]
    [InlineData("v2_mfd_position_monitor", "sv-SE")]
    [InlineData("v2_mfd_position_irs_irs1", "de-DE")]
    [InlineData("v2_mfd_position_gnss", "sv-SE")]
    [InlineData("v2_mfd_position_navaids", "de-DE")]
    [InlineData("v2_mfd_data_status", "de-DE")]
    public void A_comma_decimal_culture_reads_the_same_lines(string fixture, string culture)
    {
        var was = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            Check(fixture);
        }
        finally
        {
            CultureInfo.CurrentCulture = was;
        }
    }

    // ACTIVE/INIT: FLT NBR, ACFT STATUS and CPNY F-PLN REQUEST on one row, left to right; MODE before TROPO, CI before the wind key.
    [Fact]
    public void Init_reads_row_by_row() => Check("v2_mfd_active_init");

    // PERF CLB: OPT and REC MAX with their empty values, the managed speed under MANAGED, SPD and MACH, the ECON speeds after SPD
    // LIM, the speed limit's slash joining its speed and altitude.
    [Fact]
    public void Perf_climb_reads_its_speeds_under_their_headings() => Check("v2_mfd_perf_clb");

    // PERF CRZ: SELECTED and MANAGED under MODE, MACH and SPD; the managed row's time and distance, under no heading, last.
    [Fact]
    public void Perf_cruise_reads_the_managed_row_under_its_headings() => Check("v2_mfd_perf_crz");

    // PERF DES (the page as left on ACTIVE/PERF): MANAGED's Mach and speed, ECON under them, the destination row as drawn (no
    // headings over it).
    [Fact]
    public void Perf_descent_reads_the_managed_speed_and_the_destination() => Check("v2_mfd_active_perf");

    // PERF APPR.
    [Fact]
    public void Perf_approach_reads_every_value_with_its_label() => Check("v2_mfd_perf_appr");

    // PERF GA.
    [Fact]
    public void Perf_go_around_reads_every_value_with_its_label() => Check("v2_mfd_perf_ga");

    // WIND CLB: five rows of ALT and T.WIND, empty (grey).
    [Fact]
    public void Wind_climb_reads_each_row_by_its_columns() => Check("v2_mfd_wind_clb");

    // WIND DES: ALTN TRIP WIND's altitude, direction and speed under their one label.
    [Fact]
    public void Wind_descent_reads_the_alternate_trip_wind_under_its_label() => Check("v2_mfd_wind_des");

    // HOLD (temporary): the sim draws no title text; TIME's check box before its box.
    [Fact]
    public void A_hold_reads_its_parameters_with_their_check_boxes() => Check("v2_mfd_hold_tmpy");

    // AIRWAYS (temporary).
    [Fact]
    public void Airways_read_their_boxes() => Check("v2_mfd_airways_tmpy");

    // VERT REV ALT.
    [Fact]
    public void Vert_rev_alt_reads_its_constraint_options() => Check("v2_mfd_vert_rev_alt");

    // VERT REV SPD.
    [Fact]
    public void Vert_rev_spd_reads_its_box() => Check("v2_mfd_vert_rev_spd");

    // VERT REV RTA.
    [Fact]
    public void Vert_rev_rta_reads_its_message() => Check("v2_mfd_vert_rev_rta");

    // VERT REV CMS (temporary): the title as drawn (VERT REV/ALT).
    [Fact]
    public void Vert_rev_cms_reads_its_three_boxes() => Check("v2_mfd_vert_rev_cms_tmpy");

    // VERT REV STEP ALTs (temporary): TMPY F-PLN drawn over INSERT, so INSERT is not read.
    [Fact]
    public void Vert_rev_step_alts_reads_the_key_on_top_only() => Check("v2_mfd_vert_rev_step_alts_tmpy");

    // VERT REV SPD constraint (temporary).
    [Fact]
    public void Vert_rev_spd_constraint_reads_yellow() => Check("v2_mfd_vert_rev_spd_cstr_tmpy");

    // POSITION/MONITOR: the bearing and distance under BRG / DIST TO, with that label.
    [Fact]
    public void Position_monitor_reads_bearing_and_distance_under_their_label() => Check("v2_mfd_position_monitor");

    // POSITION/IRS.
    [Fact]
    public void Position_irs_reads_each_irs() => Check("v2_mfd_position_irs");

    // POSITION/IRS with IRS 1's data: degrees true and east as degree signs.
    [Fact]
    public void Position_irs1_reads_degrees_true_and_east() => Check("v2_mfd_position_irs_irs1");

    // POSITION/GNSS: each receiver's position under its own heading, the track in degrees true.
    [Fact]
    public void Position_gnss_reads_each_receiver_under_its_heading() => Check("v2_mfd_position_gnss");

    // POSITION/NAVAIDS.
    [Fact]
    public void Position_navaids_reads_each_receiver() => Check("v2_mfd_position_navaids");

    // DATA/STATUS: the active and the second navigation database's periods on one line, under their labels.
    [Fact]
    public void The_second_navigation_database_reads() => Check("v2_mfd_data_status");

    // DATA/STATUS FMS P/N.
    [Fact]
    public void Data_status_part_numbers_read() => Check("v2_mfd_data_status_fms_pn");

    // DATA/WAYPOINT.
    [Fact]
    public void Data_waypoint_reads() => Check("v2_mfd_data_waypoint");

    // DATA/NAVAID: no title text drawn.
    [Fact]
    public void Data_navaid_reads() => Check("v2_mfd_data_navaid");

    // DATA/ROUTE: a stored route; the rows drawn past the list's clip are not read.
    [Fact]
    public void Data_route_reads_only_the_rows_on_the_screen() => Check("v2_mfd_data_route");

    // DATA/ROUTE DATABASE RTEs.
    [Fact]
    public void Data_route_database_reads() => Check("v2_mfd_data_route_database_rtes");

    // DATA/AIRPORT.
    [Fact]
    public void Data_airport_reads() => Check("v2_mfd_data_airport");

    // SEC INDEX.
    [Fact]
    public void Sec_index_reads_its_keys() => Check("v2_mfd_sec_index");

    // SEC1/F-PLN: the destination key's dashes read none.
    [Fact]
    public void Sec1_fpln_reads_no_destination_as_none() => Check("v2_mfd_sec1_fpln");

    // SEC1/INIT.
    [Fact]
    public void Sec1_init_reads_row_by_row() => Check("v2_mfd_sec1_init");

    // SEC1/WHAT IF: the two empty predictions at the bottom are two values, the second with its unit T (no label is drawn over
    // them).
    [Fact]
    public void What_if_reads() => Check("v2_mfd_sec1_what_if");

    // ATC COM CONNECT.
    [Fact]
    public void Atc_connect_reads() => Check("v2_mfd_atc_connect");

    // ATC COM REQUEST.
    [Fact]
    public void Atc_request_reads() => Check("v2_mfd_atc_request");

    // ATC COM D-ATIS: each airport's box before its menu and keys.
    [Fact]
    public void Atc_datis_reads_each_airport_with_its_keys() => Check("v2_mfd_atc_datis");

    // ATC COM EMER: its title bar is amber, read as a text.
    [Fact]
    public void Atc_emer_reads() => Check("v2_mfd_atc_emer");

    // ATC COM MSG RECORD.
    [Fact]
    public void Atc_msg_record_reads() => Check("v2_mfd_atc_msg_record");

    // ATC COM REPORT & MODIFY: only its title is drawn.
    [Fact]
    public void Atc_report_modify_reads() => Check("v2_mfd_atc_report_modify");

    // ATC COM departure request: every line, its three textured keys included.
    [Fact]
    public void Atc_departure_request_reads() => Check("v2_mfd_atc_departure_request");

    // SURV TRAFFIC.
    [Fact]
    public void Surv_traffic_reads() => Check("v2_mfd_surv_traffic");

    // SURV STATUS & SWITCHING: each box names its own system; values in the SYS 1 and SYS 2 boxes are two values.
    [Fact]
    public void Surv_status_reads_each_box_and_both_systems_values() => Check("v2_mfd_surv_status_switching");

    // SURV with failures, which it draws in amber: every system's, then system 1's alone (set on the tablet at the gate, 2026-12-25).
    [Fact]
    public void Surv_status_says_what_has_failed() => Check("v2_mfd_surv_status_all_failed");

    [Fact]
    public void Surv_status_says_which_system_has_failed() => Check("v2_mfd_surv_status_system_1_failed");

    [Fact]
    public void Surv_controls_say_what_has_failed() => Check("v2_mfd_surv_controls_all_failed");

    [Fact]
    public void Surv_controls_with_the_transponder_on_its_second_system() => Check("v2_mfd_surv_controls_system_1_failed");

    // FCU BKUP EFIS.
    [Fact]
    public void Fcu_backup_efis_reads() => Check("v2_mfd_fcu_bkup_efis");

    // C/L MENU.
    [Fact]
    public void The_checklist_menu_reads() => Check("v2_mfd_cl_menu");

    // POSITION's menu open over DATA/STATUS.
    [Fact]
    public void The_position_menu_open_reads_its_items() => Check("v2_mfd_menu_position_open");

    // SEC INDEX's menu open over DATA/STATUS.
    [Fact]
    public void The_sec_index_menu_open_reads_its_items() => Check("v2_mfd_menu_sec_index_open");

    // DATA's menu open over DATA/STATUS.
    [Fact]
    public void The_data_menu_open_reads_its_items() => Check("v2_mfd_menu_data_open");

    // The MFD's system selector open over ATC COM EMER (read from its menu, the frame included).
    [Fact]
    public void The_system_selector_open_reads_its_items() => Check("v2_mfd_selector_open");

    private static readonly Dictionary<string, string[]> Expected = new()
    {
        ["v2_mfd_active_init"] = new[]
        {
            "ACTIVE/INIT",
            "FLT NBR: DLH350, cyan",
            "ACFT STATUS button",
            "CPNY F-PLN REQUEST button, grey",
            "FROM: EDHI, grey",
            "TO: LFBO, grey",
            "ALTN: LEBL, cyan",
            "CPNY RTE: EDHILFBO, grey",
            "RTE SEL button",
            "ALTN RTE: NONE, cyan",
            "ALTN RTE SEL button",
            "CRZ FL: FL none, cyan",
            "CRZ TEMP: -56 °C, cyan",
            "MODE: ECON menu, cyan",
            "TROPO: 36090 FT, cyan",
            "CI: 94, grey",
            "RECEIVED CPNY WIND button",
            "TRIP WIND: HD 019, cyan",
            "WIND button",
            "IRS button",
            "DEPARTURE button, grey",
            "RTE SUMMARY button",
            "NAVAIDS button",
            "FUEL&LOAD button",
            "CPNY T.O REQUEST button",
            "T.O. PERF button",
        },
        ["v2_mfd_perf_clb"] = new[]
        {
            "ACTIVE/PERF",
            "CRZ: FL none, cyan",
            "OPT: none; REC MAX: none, white",
            "EO MAX: none, white",
            "T.O tab",
            "CLB tab, selected",
            "CRZ tab",
            "DES tab, active",
            "APPR tab",
            "GA tab",
            "ECON menu, cyan",
            "CI: 94, grey",
            "THR: CLB menu, grey",
            "PRED TO: 100 FT, cyan",
            "MODE SELECTED, SPD 100 KT, MACH .27, green",
            "MANAGED: SPD 250 KT, MACH .37, green",
            "SPD LIM, white",
            "ECON: SPD 290 KT, MACH .85, green",
            "CLB SPD LIM: 250 KT / 10000 FT, green",
            "TRANS: none FT, green",
            "SPD CSTR button",
            "ACTIVATE * APPR button, amber",
            "POS MONITOR button",
        },
        ["v2_mfd_perf_crz"] = new[]
        {
            "ACTIVE/PERF",
            "CRZ: FL none, cyan",
            "OPT: none; REC MAX: none, white",
            "EO MAX: none, white",
            "T.O tab",
            "CLB tab",
            "CRZ tab, selected",
            "DES tab, active",
            "APPR tab",
            "GA tab",
            "ECON menu, cyan",
            "CI: 94, grey",
            "MODE SELECTED, MACH none, SPD 100 KT, green",
            "MODE MANAGED, MACH none, SPD 265 KT, none, none, green",
            "CMS button",
            "STEP ALTs button",
            "ACTIVATE * APPR button, amber",
            "POS MONITOR button",
        },
        ["v2_mfd_active_perf"] = new[]
        {
            "ACTIVE/PERF",
            "CRZ: FL none, cyan",
            "OPT: none; REC MAX: none, white",
            "EO MAX: none, white",
            "T.O tab",
            "CLB tab",
            "CRZ tab",
            "DES tab, selected, active",
            "APPR tab",
            "GA tab",
            "ECON menu, cyan",
            "CI: 94, grey",
            "DES CABIN RATE: -350 FT/MN, cyan",
            "PRED TO: 100 FT, cyan",
            "MODE SELECTED, MACH none, SPD 100 KT, green",
            "MANAGED: MACH .85, SPD 250 KT, green",
            "ECON, white",
            "TRANS: FL none, cyan",
            "VERT DEV: none FT, green",
            "DEST: LFBO, 02:12, 0.0 T, green",
            "SPD CSTR button",
            "ACTIVATE * APPR button, amber",
            "POS MONITOR button",
        },
        ["v2_mfd_perf_appr"] = new[]
        {
            "ACTIVE/PERF",
            "CRZ: FL none, cyan",
            "OPT: none; REC MAX: none, white",
            "EO MAX: none, white",
            "T.O tab",
            "CLB tab",
            "CRZ tab",
            "DES tab, active",
            "APPR tab, selected",
            "GA tab",
            "APPR: none, LFBO; LW: none T, green",
            "MAG WIND: none°, cyan",
            "MAG WIND: none KT, cyan",
            "Green dot: none, green",
            "S: none, green",
            "HD: none; CROSS: none, green",
            "F: none, green",
            "OAT: none °C, cyan",
            "VREF: none KT, green",
            "QNH: none, cyan",
            "CONF3 check box, not checked",
            "MINIMUM, white",
            "FULL check box, checked, cyan",
            "BARO: none FT, cyan",
            "VLS: none KT, green",
            "RADIO: none FT, cyan",
            "VAPP: none KT, cyan",
            "TRANS: FL none, cyan",
            "VERT DEV: none FT, green",
            "ACTIVATE * APPR button, amber",
            "POS MONITOR button",
        },
        ["v2_mfd_perf_ga"] = new[]
        {
            "ACTIVE/PERF",
            "CRZ: FL none, cyan",
            "OPT: none; REC MAX: none, white",
            "EO MAX: none, white",
            "T.O tab",
            "CLB tab",
            "CRZ tab",
            "DES tab, active",
            "APPR tab",
            "GA tab, selected",
            "F: none, green",
            "S: none, green",
            "Green dot: none, green",
            "THR RED: none FT, cyan",
            "ACCEL: none FT, cyan",
            "EO ACCEL: none FT, cyan",
            "TRANS: none FT, green",
            "ACTIVATE * APPR button, amber",
            "POS MONITOR button",
        },
        ["v2_mfd_wind_clb"] = new[]
        {
            "ACTIVE/WIND",
            "HISTORY tab",
            "CLB tab, selected",
            "CRZ tab",
            "DES tab",
            "CLB WIND, white",
            "ALT 1: none, grey",
            "T.WIND 1: none°, grey",
            "T.WIND 1: none KT, grey",
            "ALT 2: none, grey",
            "T.WIND 2: none°, grey",
            "T.WIND 2: none KT, grey",
            "ALT 3: none, grey",
            "T.WIND 3: none°, grey",
            "T.WIND 3: none KT, grey",
            "ALT 4: none, grey",
            "T.WIND 4: none°, grey",
            "T.WIND 4: none KT, grey",
            "ALT 5: none, grey",
            "T.WIND 5: none°, grey",
            "T.WIND 5: none KT, grey",
            "RECEIVED CPNY WIND button",
            "RETURN button",
        },
        ["v2_mfd_wind_des"] = new[]
        {
            "ACTIVE/WIND",
            "HISTORY tab",
            "CLB tab",
            "CRZ tab",
            "DES tab, selected",
            "DES WIND, white",
            "ALT 1: none, cyan",
            "T.WIND 1: none°, cyan",
            "T.WIND 1: none KT, cyan",
            "ALT 2: none, cyan",
            "T.WIND 2: none°, cyan",
            "T.WIND 2: none KT, cyan",
            "ALT 3: none, cyan",
            "T.WIND 3: none°, cyan",
            "T.WIND 3: none KT, cyan",
            "ALT 4: none, cyan",
            "T.WIND 4: none°, cyan",
            "T.WIND 4: none KT, cyan",
            "ALT 5: none, cyan",
            "T.WIND 5: none°, cyan",
            "T.WIND 5: none KT, cyan",
            "ALTN TRIP WIND: FL 220, green",
            "ALTN TRIP WIND: none°, cyan",
            "ALTN TRIP WIND: none KT, cyan",
            "RECEIVED CPNY WIND button",
            "RETURN button",
        },
        ["v2_mfd_hold_tmpy"] = new[]
        {
            "TMPY, yellow",
            "COMPUTED HOLD AT: IDEKO, yellow",
            "DATABASE button, grey",
            "INBOUND CRS: 199°, yellow",
            "COMPUTED button, grey",
            "TURN, white",
            "LEFT check box, not checked",
            "RIGHT check box, checked, yellow",
            "LEG DEFINING PARAMETER, white",
            "TIME check box, checked, yellow",
            "TIME: 1.5 MN, yellow",
            "DIST check box, not checked",
            "LAST EXIT (FOR EXTRA FUEL = 0), white",
            "UTC none, EFOB none T, magenta",
            "TMPY F-PLN button, yellow",
        },
        ["v2_mfd_airways_tmpy"] = new[]
        {
            "ACTIVE/F-PLN/AIRWAYS; TMPY, yellow",
            "AIRWAYS FROM, white",
            "VIA: none, cyan",
            "TO: none, cyan",
            "Scroll down button", "Scroll up button",
        },
        ["v2_mfd_vert_rev_alt"] = new[]
        {
            "ACTIVE/F-PLN/VERT REV/ALT",
            "RTA tab",
            "SPD tab",
            "CMS tab",
            "ALT tab, selected",
            "STEP ALTs tab",
            "ALT CSTR AT: NINTU, cyan",
            "AT check box, not checked",
            "DELETE * ALT CSTR button, grey",
            "AT OR ABOVE check box, not checked",
            "AT OR BELOW check box, not checked",
            "RETURN button",
        },
        ["v2_mfd_vert_rev_spd"] = new[]
        {
            "ACTIVE/F-PLN/VERT REV/SPD",
            "RTA tab",
            "SPD tab, selected",
            "CMS tab",
            "ALT tab",
            "STEP ALTs tab",
            "SPD CSTR AT: EDHI, cyan",
            "SPD: none KT, cyan",
            "DELETE * SPD CSTR button, grey",
            "RETURN button",
        },
        ["v2_mfd_vert_rev_rta"] = new[]
        {
            "ACTIVE/F-PLN/VERT REV/RTA",
            "RTA tab, selected",
            "SPD tab",
            "CMS tab",
            "ALT tab",
            "STEP ALTs tab",
            "RTA NOT ALLOWED AFTER DES SPD LIMIT, amber",
            "RETURN button",
        },
        ["v2_mfd_vert_rev_cms_tmpy"] = new[]
        {
            "ACTIVE/F-PLN/VERT REV/ALT; TMPY, yellow",
            "RTA tab",
            "SPD tab",
            "CMS tab, selected",
            "ALT tab",
            "STEP ALTs tab",
            "CMS from: none, cyan",
            "CMS Mach: none, yellow",
            "CMS to: none, yellow",
            "DELETE CMS * button, grey",
            "INSERT button, yellow",
        },
        ["v2_mfd_vert_rev_step_alts_tmpy"] = new[]
        {
            "ACTIVE/F-PLN/VERT REV/ALT; TMPY, yellow",
            "RTA tab",
            "SPD tab",
            "CMS tab",
            "ALT tab",
            "STEP ALTs tab, selected",
            "STEP ALTs NOT ALLOWED IN DES, amber",
            "RETURN button",
            "TMPY F-PLN button, yellow",
        },
        ["v2_mfd_vert_rev_spd_cstr_tmpy"] = new[]
        {
            "ACTIVE/F-PLN/VERT REV/ALT; TMPY, yellow",
            "RTA tab",
            "SPD tab, selected",
            "CMS tab",
            "ALT tab",
            "STEP ALTs tab",
            "SPD CSTR AT: IDEKO, yellow",
            "SPD: none KT, yellow",
            "DELETE * SPD CSTR button, grey",
            "INSERT button, yellow",
        },
        ["v2_mfd_position_monitor"] = new[]
        {
            "POSITION/MONITOR",
            "NAV PRIMARY, green",
            "RNP: 2.00 NM, cyan",
            "EPU: 0.02 NM, green",
            "POS1: 53°32.3N/009°49.4E, (IRS/GNSS), green",
            "POS2: 53°32.3N/009°49.4E, (IRS/GNSS), green",
            "DEVIATION FROM POS1, white",
            "IRS1: 0.1 NM, green",
            "IRS2: 0.2 NM, green",
            "IRS3: 0.3 NM, green",
            "DISPLAY POS SENSORS button",
            "FREEZE * POS DATA button",
            "BRG / DIST TO: none, cyan",
            "POSITION UPDATE button, grey",
            "BRG / DIST TO: none / none, green",
            "NAVAIDS button",
            "GNSS button",
            "IRS button",
        },
        ["v2_mfd_position_irs"] = new[]
        {
            "POSITION/IRS",
            "IRS ALIGNED ON GNSS POS: 53°32.3N/009°49.4E, green",
            "DEVIATION FROM POS1, white",
            "IRS 1: NAV, 0.1 NM, green",
            "IRS 2: NAV, 0.2 NM, green",
            "IRS 3: NAV, 0.3 NM, green",
            "IRS 1 button",
            "IRS 2 button",
            "IRS 3 button",
        },
        ["v2_mfd_position_irs_irs1"] = new[]
        {
            "POSITION/IRS",
            "IRS ALIGNED ON GNSS POS: 53°32.3N/009°49.4E, green",
            "DEVIATION FROM POS1, white",
            "IRS 1: NAV, 0.1 NM, green",
            "IRS 2: NAV, 0.1 NM, green",
            "IRS 3: NAV, 0.3 NM, green",
            "IRS 1 button, selected",
            "IRS 2 button",
            "IRS 3 button",
            "FREEZE * IRS DATA button",
            "POSITION: 53°32.4N/009°49.4E, green",
            "T.TRK: 10.8 °T; T.HDG: 15.3 °T, green",
            "GND SPD: 0 KT; MAG HDG: 11.3°, green",
            "T.WIND: 100 /003 KT; MAG VAR: 4.0 °E, green",
            "GPIRS POSITION: 53°32.4N/009°49.4E, green",
            "ACCURACY: 4 M, green",
        },
        ["v2_mfd_position_gnss"] = new[]
        {
            "POSITION/GNSS",
            "GNSS SENSORS USED FOR ACFT POS, white",
            "GPS, white",
            "SELECTED check box, checked, cyan",
            "DESELECTED check box, not checked",
            "GNSS DATA, white",
            "GNSS 1 53°32.3N/009°49.4E, GNSS 2 53°32.3N/009°49.4E, green",
            "GNSS MODE: NAV SBAS, NAV SBAS, green",
            "NBR OF SAT: 9, 9, green",
            "ACCURACY: 6 M, 2 M, green",
            "TRK: 14.4 °T, 14.5 °T, green",
            "UTC: 02:13:19, 02:13:19, green",
            "ALT: 28 FT, 28 FT, green",
            "GND SPD: 0 KT, 0 KT, green",
            "AUGMENTATION MEANS, white",
            "(NOT USED FOR ACFT POS), white",
            "SBAS, white",
            "SELECTED check box, checked, cyan",
            "DESELECTED check box, not checked",
        },
        ["v2_mfd_position_navaids"] = new[]
        {
            "POSITION/NAVAIDS",
            "TUNED FOR DISPLAY tab, selected",
            "SELECTED FOR NAV tab",
            "VOR 1 VOR 2, white",
            "VOR 1 IDENT: ALF, cyan",
            "VOR 2 IDENT: ALF, cyan",
            "VOR 1 FREQ: 115.80, cyan",
            "VOR 2 FREQ: 115.80, cyan",
            "VOR 1 CRS: empty",
            "VOR 2 CRS: empty",
            "CLASS: DME, DME, green",
            "LS, white",
            "IDENT: empty",
            "FREQ/CHAN: empty",
            "CRS: empty",
        },
        ["v2_mfd_data_status"] = new[]
        {
            "DATA/STATUS",
            "ACFT STATUS tab, selected",
            "FMS P/N tab",
            "A350-900P / TRENT XWB-84, green",
            "IDLE: +0.0, green",
            "PERF: +0.0, green",
            "MODIFY button",
            "FUEL PENALTY: +000.0 %, cyan",
            "NAV DATABASE: SJ6192002, green",
            "SWAP * button",
            "ACTIVE 26NOV-24DEC, SECOND 29OCT-26NOV, green",
            "PILOT STORED ELEMENTS, white",
            "WAYPOINTS: 00; ROUTES: 08, green",
            "DELETE ALL * button",
            "NAVAIDS: 00; RUNWAYS: 00, green",
        },
        ["v2_mfd_data_status_fms_pn"] = new[]
        {
            "DATA/STATUS",
            "ACFT STATUS tab",
            "FMS P/N tab, selected",
            "ELEMENT: FMS SOFTWARE menu, cyan",
            "ELEMENT: 1/6, white",
            "Previous button", "Next button",
            "FMC-A: HNP2DXAL01XE002, green",
            "FMC-B: HNP2DXAL01XE002, green",
            "FMC-C: HNP2DXAL01XE002, green",
            "PRINT ALL P/N button",
        },
        ["v2_mfd_data_waypoint"] = new[]
        {
            "DATA/WAYPOINT",
            "DATABASE WPTs tab, selected",
            "PILOT STORED WPTs tab",
            "WPT IDENT: none, cyan",
        },
        ["v2_mfd_data_navaid"] = new[]
        {
            "DATABASE NAVAIDS tab, selected",
            "PILOT STORED NAVAIDS tab",
            "NAVAID IDENT: none, cyan",
            "RETURN button",
        },
        ["v2_mfd_data_route"] = new[]
        {
            "DATA/ROUTE",
            "DATABASE RTEs tab",
            "PILOT STORED RTEs tab, selected",
            "PILOT STORED RTEs: 1/8, white",
            "RTE IDENT: EDDFKBOS, cyan",
            "Previous button", "Next button",
            "FROM: EDDF; TO: KBOS, green",
            "IF: EDDF; DIR: OBOKA, green",
            "Z29: TORNU; DIR: VICOT, green",
            "DIR: GALSO; Q63: ERING, green",
            "L179: UGBET; Q60: OKSAW, green",
            "DIR: TEWXI; DIR: LIPGO, green",
            "DIR: INKUR; DIR: CON, green",
            "DIR: RESNO; DIR: 56N020W, green",
            "DIR: 57N030W; DIR: 56N040W, green",
            "Scroll down button", "Scroll up button",
            "DELETE * STORED RTE button",
            "DELETE ALL * STORED RTEs button",
            "NEW RTE button",
        },
        ["v2_mfd_data_route_database_rtes"] = new[]
        {
            "DATA/ROUTE",
            "DATABASE RTEs tab, selected",
            "PILOT STORED RTEs tab",
            "FROM: none, cyan",
            "TO: none, cyan",
            "RTE IDENT: none, cyan",
            "Previous button", "Next button",
            "Scroll down button", "Scroll up button",
        },
        ["v2_mfd_data_airport"] = new[]
        {
            "DATA/AIRPORT",
            "DATABASE ARPTs tab, selected",
            "PILOT STORED RWYs tab",
            "ARPT IDENT: none, cyan",
        },
        ["v2_mfd_sec_index"] = new[]
        {
            "SEC INDEX",
            "SEC 1 tab, selected",
            "SEC 2 tab",
            "SEC 3 tab",
            "IMPORT button",
            "CPNY F-PLN REQUEST button",
            "F-PLN button",
            "PERF button, grey",
            "WIND button, grey",
            "FUEL&LOAD button, grey",
            "INIT button",
            "WHAT IF button",
            "DELETE * button, grey",
            "Scroll down button, grey", "Scroll up button, grey",
            "SWAP * ACTIVE button, grey",
            "XFER TO * MAILBOX button, grey",
            "PRINT * button, grey",
        },
        ["v2_mfd_sec1_fpln"] = new[]
        {
            "SEC1/F-PLN",
            "END OF SEC F-PLN, white",
            "Destination none: time none, EFOB none T, distance none NM, white",
            "DEST button, grey",
            "INIT button",
            "F-PLN INFO button",
        },
        ["v2_mfd_sec1_init"] = new[]
        {
            "SEC1/INIT",
            "FLT NBR: none, white",
            "ACFT STATUS button",
            "CPNY F-PLN REQUEST button",
            "FROM: none, white",
            "TO: none, white",
            "CPNY RTE: none, grey",
            "RTE SEL button",
            "CRZ FL: FL none, grey",
            "CRZ TEMP: none °C, grey",
            "MODE: ECON menu, grey",
            "TROPO: 36090 FT, white",
            "CI: none, grey",
            "RECEIVED CPNY WIND button, grey",
            "TRIP WIND: none, grey",
            "WIND button",
            "IRS button, grey",
            "DEPARTURE button, grey",
            "RTE SUMMARY button, grey",
            "NAVAIDS button, grey",
            "FUEL&LOAD button, grey",
            "CPNY T.O REQUEST button",
            "T.O. PERF button, grey",
        },
        ["v2_mfd_sec1_what_if"] = new[]
        {
            "SEC1/WHAT IF",
            "ENGINE OUT check box, not checked",
            "AT: none, cyan",
            "DEPRESSURIZATION check box, not checked",
            "none, none T, white",
            "WIND button",
            "CANCEL * WHAT IF button, grey",
            "RETURN button",
        },
        ["v2_mfd_atc_connect"] = new[]
        {
            "CONNECT",
            "NOTIFY TO ATC: none, cyan",
            "NOTIFY button, grey",
            "ACTIVE ATC:, white",
            "DISCONNECT ALL button, grey",
            "NEXT ATC:, white",
            "MODIFY MAX UPLINK DELAY button, grey",
            "ADS-C: ARMED, selected, green",
            "ADS-C: OFF",
            "ADS-C EMERGENCY: ARMED",
            "ADS-C EMERGENCY: OFF, selected, white",
            "ADS-C CONNECTED GROUND STATIONS :, white",
        },
        ["v2_mfd_atc_request"] = new[]
        {
            "REQUEST",
            "VERTICAL button, grey",
            "LATERAL button, grey",
            "SPEED button, grey",
            "CLEARANCE button",
            "WHEN CAN WE EXPECT button, grey",
            "OTHER button, grey",
            "ADD TEXT button, grey",
        },
        ["v2_mfd_atc_datis"] = new[]
        {
            "D-ATIS/LIST",
            "Airport: EDHI, cyan",
            "DEP menu, cyan",
            "SEND REQUEST button",
            "AUTO UPDATE button, grey",
            "Airport: LFBO, cyan",
            "ARR menu, cyan",
            "SEND REQUEST button",
            "AUTO UPDATE button",
            "Airport: LEBL, cyan",
            "ARR menu, cyan",
            "SEND REQUEST button",
            "AUTO UPDATE button",
            "PRINT ALL button",
            "UPDATE ALL button",
        },
        ["v2_mfd_atc_emer"] = new[]
        {
            "EMERGENCY",
            "ADS-C EMERGENCY: ARMED",
            "ADS-C EMERGENCY: OFF, selected, white",
            "MAYDAY button",
            "PANPAN button",
            "CANCEL EMER button",
            "CLIMBING TO button",
            "DESCENDING TO button",
            "DIVERTING/VIA button",
            "OFFSETTING button",
            "REQUEST VOICE CONTACT button",
            "ENDURANCE & PERSONS button",
            "ADD FREETEXT button",
        },
        ["v2_mfd_atc_msg_record"] = new[]
        {
            "MSG RECORD",
            "ALL MSG button",
            "MONITORED MSG button",
        },
        ["v2_mfd_atc_report_modify"] = new[]
        {
            "REPORT&MODIFY",
        },
        ["v2_mfd_atc_departure_request"] = new[]
        {
            "REQUEST",
            "DEPARTURE REQUEST, white",
            "Delete request button",
            "REQUEST WILL BE SENT TO, white",
            "DEPARTURE ARPT: EDHI, cyan",
            "GATE: required, amber",
            "D-ATIS CODE: required, amber",
            "ACFT TYPE: A359, cyan",
            "DESTINATION: LFBO, cyan",
            "STATION: EDHI, cyan",
            "Scroll up button",
            "Scroll down button",
            "VERTICAL button, grey",
            "LATERAL button, grey",
            "SPEED button, grey",
            "CLEARANCE button",
            "WHEN CAN WE EXPECT button, grey",
            "OTHER button, grey",
            "ADD TEXT button, grey",
            "(NO NOTIFICATION REQUIRED), white",
            "CANCEL button",
            "XFR TO MAILBOX button, grey",
        },
        ["v2_mfd_surv_traffic"] = new[]
        {
            "TRAFFIC",
            "TRAFFIC DATA tab, selected",
            "ITP tab",
            "FLT ID DISPLAY ON ND: ON button",
            "ACFT BRG / RNG REL ALT, white",
            "Page up button", "Scroll up button", "Scroll down button", "Page down button",
        },
        ["v2_mfd_surv_status_all_failed"] = new[]
        {
            "STATUS & SWITCHING",
            "WXR SYS 1 button, selected",
            "WXR SYS 2 button",
            "WXR inop: WX DISPLAY 1 inop, WX DISPLAY 2 inop, green",
            "TURB 1 inop, TURB 2 inop, green",
            "PRED W/S 1 inop, PRED W/S 2 inop, green",
            "TAWS inop, white",
            "TERR SYS inop, green",
            "GPWS inop, green",
            "XPDR and TCAS SYS 1 button, selected",
            "XPDR and TCAS SYS 2 button",
            "XPDR inop: XPDR 1 inop, XPDR 2 inop, green",
            "TCAS inop: TCAS 1 inop, TCAS 2 inop, green",
        },
        ["v2_mfd_surv_status_system_1_failed"] = new[]
        {
            "STATUS & SWITCHING",
            "WXR SYS 1 button, selected",
            "WXR SYS 2 button",
            "WXR inop: WX DISPLAY 1 inop, WX DISPLAY 2, green",
            "TURB 1 inop, TURB 2, green",
            "PRED W/S 1 inop, PRED W/S 2, green",
            "TAWS, white",
            "TERR SYS, green",
            "GPWS, green",
            "XPDR and TCAS SYS 1 button, selected",
            "XPDR and TCAS SYS 2 button",
            "XPDR inop: XPDR 1 inop, XPDR 2, green",
            "TCAS inop: TCAS 1 inop, TCAS 2, green",
        },
        ["v2_mfd_surv_controls_all_failed"] = new[]
        {
            "CONTROLS",
            "WXR inop ELEVN/TILT inop, white",
            "AUTO check box, checked, unavailable",
            "WXR/PWS: AUTO, selected, white, inop",
            "TURB: AUTO, selected, white, inop",
            "MODE: WX, selected, white, inop",
            "GAIN: AUTO, selected, white, inop",
            "ELEVN check box, not checked, unavailable",
            "TILT check box, not checked, unavailable",
            "TAWS inop, white",
            "TERR SYS: ON, selected, white, inop",
            "GPWS: ON, selected, white, inop",
            "G/S MODE: ON, selected, white, inop",
            "FLAP MODE: ON, selected, white, inop",
            "XPDR inop, white",
            "MODE: AUTO, selected, green",
            "MODE: STBY",
            "ALT RPTG: ON, selected, white, inop",
            "ADS-B RPTG: ON, selected, white, inop",
            "SQWK inop: 1466, grey",
            "IDENT button, grey",
            "TCAS inop, white",
            "TA/RA check box, checked, unavailable",
            "NORM check box, checked, unavailable",
            "ADS-B TRAFFIC: ON, selected, white, inop",
            "TA ONLY check box, not checked, unavailable",
            "ABV check box, not checked, unavailable",
            "SURV DEFAULT SETTINGS button",
            "STBY check box, not checked, unavailable",
            "BLW check box, not checked, unavailable",
        },
        ["v2_mfd_surv_controls_system_1_failed"] = new[]
        {
            "CONTROLS",
            "WXR inop ELEVN/TILT inop, white",
            "AUTO check box, checked, unavailable",
            "WXR/PWS: AUTO, selected, white, inop",
            "TURB: AUTO, selected, white, inop",
            "MODE: WX, selected, white, inop",
            "GAIN: AUTO, selected, white, inop",
            "ELEVN check box, not checked, unavailable",
            "TILT check box, not checked, unavailable",
            "TAWS, white",
            "TERR SYS: ON, selected, green",
            "TERR SYS: OFF",
            "GPWS: ON, selected, green",
            "GPWS: OFF",
            "G/S MODE: ON, selected, green",
            "G/S MODE: OFF",
            "FLAP MODE: ON, selected, green",
            "FLAP MODE: OFF",
            "XPDR, white",
            "MODE: AUTO, selected, green",
            "MODE: STBY",
            "ALT RPTG: ON, selected, white, inop",
            "ADS-B RPTG: ON, selected, white, inop",
            "SQWK: 1466, cyan",
            "IDENT button, grey",
            "TCAS inop, white",
            "TA/RA check box, checked, unavailable",
            "NORM check box, checked, unavailable",
            "ADS-B TRAFFIC: ON, selected, white, inop",
            "TA ONLY check box, not checked, unavailable",
            "ABV check box, not checked, unavailable",
            "SURV DEFAULT SETTINGS button",
            "STBY check box, not checked, unavailable",
            "BLW check box, not checked, unavailable",
        },
        ["v2_mfd_surv_status_switching"] = new[]
        {
            "STATUS & SWITCHING",
            "WXR SYS 1 button, selected",
            "WXR SYS 2 button",
            "WXR: WX DISPLAY 1, WX DISPLAY 2, green",
            "TURB 1, TURB 2, green",
            "PRED W/S 1, PRED W/S 2, green",
            "TAWS, white",
            "TERR SYS, green",
            "GPWS, green",
            "XPDR and TCAS SYS 1 button, selected",
            "XPDR and TCAS SYS 2 button",
            "XPDR: XPDR 1, XPDR 2, green",
            "TCAS: TCAS 1, TCAS 2, green",
        },
        ["v2_mfd_fcu_bkup_efis"] = new[]
        {
            "EFIS CONTROL PANEL",
            "EFIS CP BACKUP, white",
            "CSTR button, grey",
            "WPT button, grey",
            "VORD button, grey",
            "NDB button, grey",
            "ARPT button, grey",
            "STD check box, not checked, unavailable",
            "QNH check box, checked, unavailable",
            "EFIS CP BACKUP: 1013 HPA, grey",
            "VOR1 button, grey",
            "WX button, grey",
            "TERR button, grey",
            "TRAF button, grey",
            "VOR2 button, grey",
            "HPA -> INHG button, grey",
            "MODE AND RANGE, white",
            "NORMAL check box, checked, unavailable",
            "COPY OFFSIDE check box, not checked, unavailable",
            "MODE AND RANGE: NAV menu, grey",
            "MODE AND RANGE: 10 menu, grey",
            "LS button, grey",
            "V V button, grey",
        },
        ["v2_mfd_cl_menu"] = new[]
        {
            "CHECKLISTS",
            "COCKPIT PREPARATION button, cyan",
            "BEFORE START button, cyan",
            "AFTER START button, cyan",
            "TAXI button, cyan",
            "<< DEPARTURE CHANGE >> button, cyan",
            "LINE-UP button, cyan",
            "APPROACH button, cyan",
            "LANDING button, cyan",
            "PARKING button, cyan",
            "SECURING THE AIRCRAFT button, cyan",
        },
        ["v2_mfd_menu_position_open"] = new[]
        {
            "MONITOR button",
            "REPORT button",
            "NAVAIDS button",
            "IRS button",
            "GNSS button",
            "TIME button",
            "DATA/STATUS",
            "FMS P/N tab",
            "IDLE: +0.0, green",
            "PERF: +0.0, green",
            "MODIFY button",
            "FUEL PENALTY: +000.0 %, cyan",
            "NAV DATABASE: SJ6192002, green",
            "SWAP * button",
            "ACTIVE 26NOV-24DEC, SECOND 29OCT-26NOV, green",
            "PILOT STORED ELEMENTS, white",
            "WAYPOINTS: 00; ROUTES: 08, green",
            "DELETE ALL * button",
            "NAVAIDS: 00; RUNWAYS: 00, green",
        },
        ["v2_mfd_menu_sec_index_open"] = new[]
        {
            "SEC 1 button",
            "SEC 2 button",
            "SEC 3 button",
            "DATA/STATUS",
            "ACFT STATUS tab, selected",
            "A350-900P / TRENT XWB-84, green",
            "IDLE: +0.0, green",
            "PERF: +0.0, green",
            "MODIFY button",
            "FUEL PENALTY: +000.0 %, cyan",
            "NAV DATABASE: SJ6192002, green",
            "SWAP * button",
            "ACTIVE 26NOV-24DEC, SECOND 29OCT-26NOV, green",
            "PILOT STORED ELEMENTS, white",
            "WAYPOINTS: 00; ROUTES: 08, green",
            "DELETE ALL * button",
            "NAVAIDS: 00; RUNWAYS: 00, green",
        },
        ["v2_mfd_menu_data_open"] = new[]
        {
            "STATUS button",
            "WAYPOINT button",
            "NAVAID button",
            "ROUTE button",
            "AIRPORT button",
            "PRINTER button",
            "DATA/STATUS",
            "ACFT STATUS tab, selected",
            "FMS P/N tab",
            "A350-900P / TRENT XWB-84, green",
            "IDLE: +0.0, green",
            "PERF: +0.0, green",
            "MODIFY button",
            "FUEL PENALTY: +000.0 %, cyan",
            "NAV DATABASE: SJ6192002, green",
            "SWAP * button",
            "ACTIVE 26NOV-24DEC, SECOND 29OCT-26NOV, green",
            "PILOT STORED ELEMENTS, white",
            "WAYPOINTS: 00; ROUTES: 08, green",
            "DELETE ALL * button",
            "NAVAIDS: 00; RUNWAYS: 00, green",
        },
        ["v2_mfd_selector_open"] = new[]
        {
            "ATC COM menu, cyan, menu open",
            "FMS 1 button",
            "ATC COM button",
            "SURV button",
            "C/L MENU button",
            "FCU BKUP button",
            "CHECK FMS MESSAGE, amber",
            "Flight number: DLH350, white",
            "REQUEST button",
            "REPORT & MODIFY button",
            "MSG RECORD button",
            "D-ATIS button",
            "EMER button, amber",
            "ADS-C EMERGENCY: ARMED",
            "ADS-C EMERGENCY: OFF, selected, white",
            "MAYDAY button",
            "PANPAN button",
            "CANCEL EMER button",
            "CLIMBING TO button",
            "DESCENDING TO button",
            "DIVERTING/VIA button",
            "OFFSETTING button",
            "REQUEST VOICE CONTACT button",
            "ENDURANCE & PERSONS button",
            "ADD FREETEXT button",
        },
    };
}
