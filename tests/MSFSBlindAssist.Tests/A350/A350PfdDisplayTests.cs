using System.Text.Json;
using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

// The displays on demand, as the A380's: a Displays section in the Panels list, one panel per display, each
// status display reading that display (Ctrl+3, F5, the 1 s refresh) from the monitor's latest draw.
public class A350PfdDisplayTests
{
    private static A350DrawCapture Fixture(string name) =>
        A350Fixtures.Capture(name + ".json");

    [Fact]
    public void The_displays_section_holds_every_display()
    {
        var def = new IniBuildsA350Definition();
        Assert.Equal(new[]
        {
            "Captain PFD", "First Officer PFD", "Captain ND", "First Officer ND", "Captain MFD", "First Officer MFD",
            "FCU display", "RMP 1 display", "RMP 2 display", "RMP 3 display",
            "Standby flight display", "Standby navigation display", "BAT display", "Refuel panel display", "Captain HUD display", "First Officer HUD display",
        }, def.GetPanelStructure()["Displays"]);
        foreach (var d in IniBuildsA350Definition.DisplayPanels)
        {
            Assert.Contains(d.Key, def.GetPanelDisplayVariables()[d.Panel]);
            Assert.True(def.GetVariables()[d.Key].ExcludeFromMonitorManager);
        }
    }

    /// <summary>Panels are found by name: a display panel named as a cockpit panel took its place, and the cockpit panel's
    /// rows were lost (the glareshield's Captain HUD and First Officer HUD keys, plan 23 2026-11-03). Since 2026-12-21 the
    /// glareshield's HUD rows are the one "HUD" panel's ([A350-44]: both pilots' keys, then each HUD unit's cover, combiner
    /// and visor), beside the "Captain HUD display" and "First Officer HUD display" panels: all twelve are still there.</summary>
    [Fact]
    public void No_display_panel_shares_a_name_with_a_cockpit_panel()
    {
        var def = new IniBuildsA350Definition();
        var cockpit = def.GetPanelStructure().Where(s => s.Key != "Displays").SelectMany(s => s.Value).ToHashSet(StringComparer.Ordinal);
        Assert.DoesNotContain(IniBuildsA350Definition.DisplayPanels.Select(d => d.Panel), cockpit.Contains);
        Assert.Equal(new[]
        {
            "A350_FCU_HUD_BRIGHTNESS_LEFT", "A350_FCU_HUD_XWIND_LEFT", "A350_INSTRUMENT_FCU_HUD_DECLUTTER_LEFT_IE_ID",
            "A350_HUD_LEFT", "A350_HUD_HANDLE_LEFT", "A350_HUD_VISOR_CPT_HIDE",
            "A350_FCU_HUD_BRIGHTNESS_RIGHT", "A350_FCU_HUD_XWIND_RIGHT", "A350_INSTRUMENT_FCU_HUD_DECLUTTER_RIGHT_IE_ID",
            "A350_HUD_RIGHT", "A350_HUD_HANDLE_RIGHT", "A350_HUD_VISOR_FO_HIDE",
        }, def.GetPanelControls()["HUD"]);
        var all = def.GetPanelStructure().SelectMany(s => s.Value).ToList();
        Assert.Empty(all.GroupBy(p => p, StringComparer.Ordinal).Where(g => g.Count() > 1).Select(g => g.Key));
    }

    /// <summary>The PFDs and NDs on the ground (2.0.0), each its own capture.</summary>
    private static Dictionary<A350Screen, A350DrawCapture> GroundScreens() => new()
    {
        [A350Screen.CaptainPfd] = A350PfdMonitorTests.Pfd("v2_pfd_cpt_ground"),
        [A350Screen.CaptainNd] = A350PfdMonitorTests.Nd("v2_nd_cpt_arc_20"),
        [A350Screen.FirstOfficerPfd] = A350PfdMonitorTests.Pfd("v2_pfd_fo_ground"),
        [A350Screen.FirstOfficerNd] = A350PfdMonitorTests.Nd("v2_nd_fo_arc_20"),
    };

    [Fact]
    public async Task Each_display_line_reads_its_display()
    {
        var def = new IniBuildsA350Definition();
        Assert.True(def.TryGetDisplayOverride(IniBuildsA350Definition.PfdCaptainKey, 1, out var none));
        Assert.Equal("Captain PFD\r\nThe A350 displays are not available yet.", none);

        var screens = GroundScreens();
        var draws = new Dictionary<(string, int), A350DrawCapture>
        {
            [("FCU", 0)] = Fixture("v2_fcu_speed_heading_vs"), [("RMP", 0)] = Fixture("v2_rmp1_vhf"), [("BAT", 0)] = Fixture("v2_bat_0"),
        };
        def.Pfd = A350PfdMonitorTests.Showing(screens.GetValueOrDefault, _ => false, _ => { }, gauges: (g, i) => draws.GetValueOrDefault((g, i)));
        for (int t = 0; t < 8; t++) await def.Pfd.TickAsync();

        string Read(string panel)
        {
            var key = IniBuildsA350Definition.DisplayPanels.Single(d => d.Panel == panel).Key;
            Assert.True(def.TryGetDisplayOverride(key, 1, out var text));
            return text;
        }
        Assert.StartsWith("First Officer PFD\r\nFMA engagement: 1 FD 2, white\r\n", Read("First Officer PFD"));
        Assert.Contains("Ground speed: 0, green", Read("Captain ND"));
        Assert.Contains("Speed: 100 knots, white", Read("FCU display"));
        Assert.Contains("VHF1: active 122.800, white; standby 123.450, cyan; selected to transmit, green", Read("RMP 1 display"));
        Assert.Contains("Battery voltage: 28.0 V, grey", Read("BAT display"));
        Assert.Equal("RMP 2 display\r\nThe A350 displays are not available yet.", Read("RMP 2 display"));
    }

    /// <summary>The screens' own captures and the gauges' draws as the monitor reads them (the MFDs their readings of
    /// <paramref name="mfd"/>, when given), but for <paramref name="dark"/>'s panel: its screen's reading dark, or its gauge drawing
    /// nothing.</summary>
    private static Task<IniBuildsA350Definition> FedWithDark(Dictionary<A350Screen, A350DrawCapture> screens,
        Dictionary<(string, int), A350DrawCapture> draws, string? dark, IniBuildsA350Definition? def = null, string? mfd = null)
    {
        var panel = dark == null ? null : A350DarkTests.Panel(dark);
        return A350DarkTests.Fed(
            s =>
            {
                if (panel?.Screens.Contains(s) == true) return A350PfdMonitorTests.DarkReading(s);
                if (s is A350Screen.CaptainMfd or A350Screen.FirstOfficerMfd)
                    return mfd == null ? null : A350MfdFixtures.Reading(mfd, s == A350Screen.CaptainMfd ? 0 : 1);
                return screens.TryGetValue(s, out var cap) ? A350PfdMonitorTests.Lit(s, cap) : null;
            },
            (g, i) => panel?.Gauge == g && panel.Index == i ? A350DarkTests.Nothing(g) : draws.GetValueOrDefault((g, i)), def);
    }

    [Theory]
    // Live 2026-10-28 (1.2.8): with the captain's outer display switched off its PFD and ND could still be read, and
    // MSFSBA said them as if lit; a sighted pilot sees a black screen. Since 2.0.0 (plan v2-01) a dark screen is told by its draw:
    // a unit off starts no display, and a display shown dark draws nothing.
    [InlineData("Captain PFD")]
    [InlineData("Captain ND")]
    [InlineData("First Officer PFD")]
    [InlineData("Captain MFD")]
    [InlineData("FCU display")]
    [InlineData("RMP 1 display")]
    [InlineData("Standby flight display")]
    [InlineData("Standby navigation display")]
    public async Task A_display_whose_screen_is_off_reads_dark(string panel)
    {
        var draws = new Dictionary<(string, int), A350DrawCapture>
        {
            [("FCU", 0)] = Fixture("v2_fcu_speed_heading_vs"), [("RMP", 0)] = Fixture("v2_rmp1_vhf"),
            // The SND as 1.2.8 drew it, lit: no 2.0.0 capture shows it fitted (A350NoOldVersionTests.Waiting).
            [("SFD", 0)] = Fixture("v2_sfd_ground"), [("SND", 0)] = Fixture("ground_SND"),
        };
        var key = IniBuildsA350Definition.DisplayPanels.Single(d => d.Panel == panel).Key;

        var dark = await FedWithDark(GroundScreens(), draws, panel, mfd: "v2_mfd_active_init");
        Assert.True(dark.TryGetDisplayOverride(key, 1, out var darkText));
        Assert.Equal(panel + "\r\nDark: its screen is off or has no power.", darkText);

        var lit = await FedWithDark(GroundScreens(), draws, null, mfd: "v2_mfd_active_init");
        Assert.True(lit.TryGetDisplayOverride(key, 1, out var litText));
        Assert.DoesNotContain("Dark", litText);
    }

    // Review 2026-10-28: with the captain's PFD dark, Ctrl+0 said "Approach capability none shown", which reads as no
    // capability at all; Ctrl+W ("No TO waypoint shown") read a dark ND the same way. A readout from a dark screen says it
    // is dark, as Alt+P does. (X read the RMP then; since 2026-12-20 it says the stock transponder code and needs no screen.)
    [Theory]
    [InlineData(MSFSBlindAssist.Hotkeys.HotkeyAction.ReadApproachCapability, "Captain PFD")]
    [InlineData(MSFSBlindAssist.Hotkeys.HotkeyAction.ReadSpeedGD, "Captain PFD")]
    [InlineData(MSFSBlindAssist.Hotkeys.HotkeyAction.ReadNDWaypoint, "Captain ND")]
    public async Task A_readout_from_a_dark_screen_says_it_is_dark(MSFSBlindAssist.Hotkeys.HotkeyAction action, string panel)
    {
        var def = new IniBuildsA350Definition { Cached = (_, _) => null };
        var sim = new SimConnect.SimConnectManager(IntPtr.Zero);
        def.Attach(sim);
        var draws = new Dictionary<(string, int), A350DrawCapture> { [("RMP", 0)] = Fixture("v2_rmp1_vhf") };
        // The captain's side alone: the first officer's PFD lit would answer for a dark captain's.
        var captainSide = GroundScreens().Where(s => s.Key is A350Screen.CaptainPfd or A350Screen.CaptainNd).ToDictionary();
        await FedWithDark(captainSide, draws, panel, def);
        var speech = new SpeechCapture();
        Assert.True(def.HandleHotkeyAction(action, sim, speech, null!, null!));
        Assert.Equal(new[] { panel + " dark: its screen is off or has no power." }, speech.All);
    }

    // Review 2026-10-29 (speech 1): a flight load reset the lights and levers but never the display call-outs; it rebaselines
    // both monitors, and the last flight's displays are no longer read as this one's.
    [Fact]
    public async Task A_flight_load_rebaselines_the_display_call_outs()
    {
        var def = new IniBuildsA350Definition();
        def.Pfd = A350PfdMonitorTests.Showing(s => s == A350Screen.CaptainPfd ? A350PfdMonitorTests.Pfd("v2_pfd_cpt_ground") : null, _ => false, _ => { });
        def.Ecam = new A350EcamMonitor(_ => false, _ => { });
        await def.Pfd.TickAsync();
        def.Ecam.Observe(A350DarkTests.UnitOf("v2_ewd_gen1a_procedure.json"));
        Assert.NotNull(def.Pfd.Latest(A350Screen.CaptainPfd));
        Assert.NotNull(def.Ecam.LatestCapture);
        def.OnSimContextReset();
        Assert.Null(def.Pfd.Latest(A350Screen.CaptainPfd));
        Assert.Null(def.Ecam.LatestCapture);
    }

    // Review 2026-10-29: with no capture (the reader still preparing, not available, or every draw failing) Ctrl+W said
    // "No TO waypoint shown" and Ctrl+0 "Approach capability none shown", as if the screen showed nothing there; Alt+P
    // says the displays are not available yet (X did too while it read the RMP, until 2026-12-20).
    [Theory]
    [InlineData(MSFSBlindAssist.Hotkeys.HotkeyAction.ReadApproachCapability)]
    [InlineData(MSFSBlindAssist.Hotkeys.HotkeyAction.ReadNDWaypoint)]
    public void A_readout_with_no_capture_says_the_displays_are_not_available(MSFSBlindAssist.Hotkeys.HotkeyAction action)
    {
        var def = new IniBuildsA350Definition { Cached = (_, _) => null };
        var sim = new SimConnect.SimConnectManager(IntPtr.Zero);
        def.Attach(sim);
        var speech = new SpeechCapture();
        Assert.True(def.HandleHotkeyAction(action, sim, speech, null!, null!));
        Assert.Equal(new[] { "The A350 displays are not available yet." }, speech.All);
    }

    // Shift+1 to 3 read the A380's green dot, S and F speeds; the A350 shows them only as symbols on the captain's PFD
    // speed tape, so they are read off it: "not shown" while the tape does not draw one, above or below the speed scale
    // while it is drawn outside the tape's visible window (as a sighted pilot sees it), "not available" while the displays
    // do not run.
    // Plan v2-01 Task 9: as Each_display_line_reads_its_display, through the bridge.
    // 2.0.0 in flight (plan v2-04 Task 4b): the green dot (171 kt) inside the tape with the aircraft at 212 kt and past its foot at
    // 215 kt, F at 137 kt with flaps 3 and clipped below the tape with flaps 2.
    [Theory]
    [InlineData("v2_pfd_cpt_flight_trk_fpa", MSFSBlindAssist.Hotkeys.HotkeyAction.ReadSpeedGD, "Green dot speed 171 knots", "Green dot speed not available")]
    [InlineData("v2_pfd_cpt_flight_flaps_3", MSFSBlindAssist.Hotkeys.HotkeyAction.ReadSpeedF, "F speed 137 knots", "F speed not available")]
    [InlineData("v2_pfd_cpt_flight_flaps_2", MSFSBlindAssist.Hotkeys.HotkeyAction.ReadSpeedF, "F speed below the speed scale", "F speed not available")]
    [InlineData("v2_pfd_cpt_flight_level_8000", MSFSBlindAssist.Hotkeys.HotkeyAction.ReadSpeedGD, "Green dot speed below the speed scale", "Green dot speed not available")]
    public async Task The_characteristic_speeds_read_off_the_captains_pfd_in_flight(string fixture, MSFSBlindAssist.Hotkeys.HotkeyAction action, string said,
        string displaysNotRunning) => await The_characteristic_speeds_read_off_the_captains_pfd(fixture, action, said, displaysNotRunning);

    // On the stand (clean, the tape at its floor) the tape draws neither S nor the green dot: the hotkeys say "not shown".
    [Theory]
    [InlineData("v2_pfd_cpt_ground", MSFSBlindAssist.Hotkeys.HotkeyAction.ReadSpeedS, "S speed not shown", "S speed not available")]
    [InlineData("v2_pfd_cpt_ground", MSFSBlindAssist.Hotkeys.HotkeyAction.ReadSpeedGD, "Green dot speed not shown", "Green dot speed not available")]
    public async Task The_characteristic_speeds_read_off_the_captains_pfd(string fixture, MSFSBlindAssist.Hotkeys.HotkeyAction action, string said,
        string displaysNotRunning)
    {
        var def = new IniBuildsA350Definition { Cached = (_, _) => null };
        var sim = new SimConnect.SimConnectManager(IntPtr.Zero);
        def.Attach(sim);
        var speech = new SpeechCapture();
        Assert.True(def.HandleHotkeyAction(action, sim, speech, null!, null!));
        Assert.Equal(new[] { displaysNotRunning }, speech.All);

        // The captain's PFD's own 2.0.0 capture.
        var captain = A350PfdMonitorTests.Pfd(fixture);
        def.Pfd = A350PfdMonitorTests.Showing(s => s == A350Screen.CaptainPfd ? captain : null, _ => false, _ => { });
        for (int t = 0; t < 8; t++) await def.Pfd.TickAsync();
        speech = new SpeechCapture();
        Assert.True(def.HandleHotkeyAction(action, sim, speech, null!, null!));
        Assert.Equal(new[] { said }, speech.All);
    }

    // Review 2026-10-28: Shift+M and Ctrl+Shift+R read the latest draw directly, so a screen the status display called
    // dark showed its whole content in its window, where the pilot could even click it.
    [Theory]
    [InlineData("Captain MFD")]
    [InlineData("First Officer MFD")]
    [InlineData("RMP 1 display")]
    [InlineData("RMP 2 display")]
    [InlineData("RMP 3 display")]
    public async Task A_window_reads_its_screen_dark_as_the_status_display_does(string panel)
    {
        var draws = new Dictionary<(string, int), A350DrawCapture>
        {
            [("RMP", 0)] = Fixture("v2_rmp1_vhf"), [("RMP", 1)] = Fixture("v2_rmp2_vhf"), [("RMP", 2)] = Fixture("v2_rmp3_vhf"),
        };
        Assert.False(new IniBuildsA350Definition().IsScreenDark(panel));   // unread: not dark, the read that follows decides
        Assert.True((await FedWithDark(GroundScreens(), draws, panel, mfd: "v2_mfd_active_init")).IsScreenDark(panel));
        Assert.False((await FedWithDark(GroundScreens(), draws, null, mfd: "v2_mfd_active_init")).IsScreenDark(panel));
    }

    [Fact]
    public void The_mfd_window_shows_a_dark_screen_as_dark_with_no_line_to_click()
    {
        var (lines, _, shown) = Forms.A350.A350MfdWindow.PageLines(A350MfdFixtures.Own("v2_mfd_active_init"), dark: true);
        Assert.Empty(lines);
        Assert.Equal(new[] { IniBuildsA350Definition.DarkScreen }, shown);
        var (litLines, litListed, litShown) = Forms.A350.A350MfdWindow.PageLines(A350MfdFixtures.Own("v2_mfd_active_init"), dark: false);
        Assert.NotEmpty(litLines);
        Assert.Equal(litListed.Select(A350MfdPage.Shown), litShown);   // each row with its role word (plan 09 Task 2, plan 25)
    }


    // Review 2026-10-29: with no capture the MFD window said the displays were not available but kept the old page's
    // lines, so Enter clicked where the last page had its fields.
    [Fact]
    public void The_mfd_window_with_no_capture_has_no_line_to_click()
    {
        var (lines, _, shown) = Forms.A350.A350MfdWindow.PageLines(null, dark: false);
        Assert.Empty(lines);
        Assert.Equal(new[] { IniBuildsA350Definition.NotAvailableYet }, shown);
    }

    [Fact]
    public void The_rmp_window_shows_a_dark_screen_as_dark() =>
        Assert.Equal(new[] { IniBuildsA350Definition.DarkScreen }, Forms.A350.A350RmpWindow.Lines(Fixture("v2_rmp1_vhf"), dark: true));
}
