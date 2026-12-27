using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.Aircraft.A350.Display;
using static MSFSBlindAssist.Aircraft.A350.A350BtvArming;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>Plan 08 Task 2: BTV armed from the ND window in one step, by the aircraft's own path measured on 1.2.8 at VCBI (2026-11-03):
/// PLAN at the 2 NM zoom, SET LDG RWY on the runway's ident, the exit's distance into the LANDING tab's BTV EXIT AT, then A/BRK pressed
/// after the exit (pressed before, it arms BRK MED and stays), and the pilot's EFIS mode and range put back.</summary>
public class A350BtvArmingTests
{
    // The ND's own capture in a whole inner unit capture (plan v2-04 Task 5: the ND on its own screen, no side to place it).
    private static A350DrawCapture Cap(string fixture) => A350Fixtures.OwnOf(fixture + ".json", "ND")!;

    // TJSJ, 2.0.0 (2026-12-22): runway 10 set as the landing runway; each taxiway once, nearest the threshold first, the far end last.
    [Fact]
    public void The_exits_of_the_landing_runway_are_listed()
    {
        var read = ExitsOf(Cap("v2_nd_cpt_plan_zoom_landing_tab_10"));
        Assert.Equal("10", read.Runway);
        Assert.Equal(new[] { ("J1", 210), ("H1", 220), ("H2", 320) }, read.Exits.Take(3).Select(e => (e.Name, e.Metres)));
        Assert.Contains(new Exit("H6", 1830), read.Exits);
        Assert.Equal(new Exit("END", 2330), read.Exits[^1]);
        Assert.Equal(read.Exits.Count, read.Exits.Select(e => e.Name).Distinct().Count());
        Assert.StartsWith("Runway 10 exits: J1 210 meters, H1 220, H2 320, ", ExitsSentence(read));
        Assert.EndsWith(", END 2330.", ExitsSentence(read));
    }

    [Fact]
    public void A_runway_with_no_exit_says_so()
    {
        Assert.Empty(ExitsOf(Cap("v2_nd_cpt_plan_zoom_airport")).Exits);   // the airport map, no landing runway
        var read = ExitsOf(Cap("v2_nd_cpt_arc_20"));   // no airport map drawn
        Assert.Empty(read.Exits);
        Assert.Equal("The airport map shows no exits for the landing runway.", ExitsSentence(read));
    }

    [Fact]
    public void Arming_an_exit_takes_the_aircrafts_own_steps() =>
        Assert.Equal(new Step[]
        {
            new SetEfis(PlanMode, ZoomRange), new SetLandingRunway("04"), new OpenLandingTab(), new TypeExit(2430, "B"), new CloseFunctions(),
            new PressAutobrake(1), new ReadExitRow(), new SetEfis(3, 6),
        }, ArmSteps("04", new Exit("B", 2430), mode: 3, range: 6, autobrake: null));

    // Pressed before the exit, A/BRK arms BRK MED and an exit set after leaves it there; off and on again with the exit set arms BTV.
    [Theory]
    [InlineData(null, 1)]
    [InlineData("BRK MED", 2)]
    [InlineData("BRK LO", 2)]
    public void Autobrake_is_pressed_after_the_exit_as_often_as_it_takes(string? autobrake, int presses)
    {
        var steps = ArmSteps("04", new Exit("B", 2430), 3, 6, autobrake);
        Assert.Equal(new PressAutobrake(presses), steps.OfType<PressAutobrake>().Single());
        Assert.True(steps.ToList().IndexOf(new PressAutobrake(presses)) > steps.ToList().IndexOf(new TypeExit(2430, "B")));
    }

    // The owner's flights of 27 November, 8 and 19 December 2026: another exit chosen with BTV armed gave "not armed: the FMA shows
    // BRK MED" each time, and worked on the next press. On 2.0.0, A/BRK pressed off while the autobrake is on BTV wipes the exit;
    // the window typed the new exit first and then pressed
    // A/BRK off and on, so the off press wiped what it had just typed and the on press armed BRK MED. On BTV, A/BRK goes off first.
    [Fact]
    public void With_btv_armed_a_brk_goes_off_before_the_new_exit_is_typed() =>
        Assert.Equal(new Step[]
        {
            new SetEfis(PlanMode, ZoomRange), new SetLandingRunway("09"), new OpenLandingTab(), new PressAutobrake(1),
            new TypeExit(1629, "U", AutobrakeOff: true), new CloseFunctions(), new PressAutobrake(1), new ReadExitRow(), new SetEfis(3, 7),
        }, ArmSteps("09", new Exit("U", 1629), mode: 3, range: 7, autobrake: "BTV"));

    // OMDB 30L, 2026-12-22 (cruise, BTV armed on K9 at 1839 m): the ND's exit row read "EXIT 1970 M TOO SHORT", the distance and
    // the two words amber, and Arm exit had said "BTV armed, exit K9, 1839 meters." and nothing of it. A sighted pilot arming on
    // the zoomed map has that row in front of them. The owner the same day ("Yes, say it"): the read-back says what the row
    // shows. The row is on the zoomed map alone, so it is read after the last A/BRK press and before the ND goes back.
    [Theory]
    [InlineData(null)]
    [InlineData("BRK MED")]
    [InlineData("BTV")]
    public void The_exit_row_is_read_after_a_brk_and_before_the_nd_goes_back(string? autobrake)
    {
        var steps = ArmSteps("30L", new Exit("K9", 1839), mode: 3, range: 7, autobrake).ToList();
        int row = steps.IndexOf(new ReadExitRow());
        Assert.Equal(steps.FindLastIndex(s => s is PressAutobrake) + 1, row);
        Assert.Equal(steps.Count - 2, row);
        Assert.IsType<SetEfis>(steps[^1]);
        // Nothing to read back for a runway alone or a clear.
        Assert.DoesNotContain(RunwaySteps("30R", 3, 7), s => s is ReadExitRow);
        Assert.DoesNotContain(ClearSteps(3, 7, autobrake), s => s is ReadExitRow);
    }

    // The row as the ND window reads it (A350GroundDisplays.BtvRow): the distance alone as 2.0.0 draws it, or the exit's name
    // ahead of it (1.2.8, an exit chosen on the map); what follows the distance is the aircraft's own words; the colour last.
    [Theory]
    [InlineData("BTV exit: 1970 M, TOO SHORT, amber", "TOO SHORT")]
    [InlineData("BTV exit: M6, 1500 M, TOO SHORT, orange", "TOO SHORT")]
    [InlineData("BTV exit: 1759 M, green", null)]
    [InlineData("BTV exit: M9, 2087 M, green", null)]
    [InlineData("BTV EXIT AT: 1759 M FROM THRESHOLD, cyan", null)]   // the LANDING tab's field, not the row
    [InlineData("Landing runway: 30L, 4320 M, WET-5, green", null)]
    public void What_the_exit_row_shows_beside_the_distance_is_read(string line, string? shows)
    {
        Assert.Equal(shows, ExitRowRemark(line));
        Assert.Equal(line.StartsWith("BTV exit: ", StringComparison.Ordinal), IsExitRow(line));
    }

    /// <summary>The ND's own capture with its exit row as the aircraft drew it in flight with its stop line past the exit (OMDB
    /// 30L, 2026-12-22, the first officer's ND, read off the unit's raw draw): the distance amber and " TOO SHORT", amber, drawn
    /// 150 px on from the row's label.</summary>
    internal static A350DrawCapture WithTooShort(A350DrawCapture nd)
    {
        var label = nd.Texts.Single(t => t.Text.Trim() == "EXIT" && Math.Abs(t.Y - 89) <= 8);
        var amber = A350Rgba.Of("amber");
        return nd with
        {
            Texts = nd.Texts.Select(t => Math.Abs(t.Y - label.Y) <= 2 && t.Text.Trim().All(char.IsDigit) && t.Text.Trim().Length > 0 ? t with { Colour = amber } : t)
                .Append(label with { Text = " TOO SHORT", X = label.X + 150, LocalX = label.LocalX + 150, Colour = amber }).ToList(),
        };
    }

    [Fact]
    public void An_exit_row_with_too_short_reads_with_it()
    {
        var shown = A350NdPage.Read(WithTooShort(Cap("v2_nd_cpt_plan_zoom_landing_tab_10_exit_1759")), PlanMode, ZoomRange).Select(l => l.Spoken).ToList();
        string row = Assert.Single(shown, IsExitRow);
        Assert.Equal("BTV exit: 1759 M, TOO SHORT, amber", row);
        Assert.Equal("TOO SHORT", ExitRowRemark(row));
        // The row as the fixture has it (TJSJ, parked): nothing beside the distance.
        Assert.Null(ExitRowRemark(Assert.Single(A350NdPage.Read(Cap("v2_nd_cpt_plan_zoom_landing_tab_10_exit_1759"), PlanMode, ZoomRange).Select(l => l.Spoken), IsExitRow)));
    }

    // The read-back with it, in the row's own words and no colour; with nothing beside the distance both sentences are as before
    // (The_pilots_mode_and_range_are_put_back, After_the_entry_with_no_btv_the_window_says_not_armed_and_to_press_again).
    [Fact]
    public void The_read_back_says_what_the_exit_row_shows()
    {
        var k9 = new Exit("K9", 1839);
        Assert.Equal("BTV armed, exit K9, 1839 meters. The ND shows TOO SHORT. ND back to Arc, 40 NM. The MFD shows its F-PLN.",
            ArmedSentence(k9, 3, 7, "TOO SHORT"));
        Assert.Equal("BTV armed, exit K9, 1839 meters. The ND shows TOO SHORT. The MFD shows its F-PLN.",
            ArmedSentence(k9, PlanMode, ZoomRange, "TOO SHORT"));
        Assert.Equal("BTV armed, exit K9, 1839 meters. ND back to Arc, 40 NM. The MFD shows its F-PLN.", ArmedSentence(k9, 3, 7, null));
        Assert.Equal("Exit K9 not armed: the FMA shows BRK MED, not BTV. The ND shows TOO SHORT. Press Arm exit again. ND back to Arc, 40 NM. The MFD shows its F-PLN.",
            NotArmedSentence(k9, "BRK MED", 3, 7, "TOO SHORT"));
        Assert.Equal("Exit K9 not armed: the FMA shows BRK RTO, not BTV. The ND shows TOO SHORT. BTV arms only in flight. The MFD shows its F-PLN.",
            NotArmedSentence(k9, "BRK RTO", PlanMode, ZoomRange, "TOO SHORT"));
        Assert.Equal("Exit K9 not armed: the FMA shows BRK MED, not BTV. Press Arm exit again. ND back to Arc, 40 NM. The MFD shows its F-PLN.",
            NotArmedSentence(k9, "BRK MED", 3, 7, null));
    }

    private static MfdLine L(string kind, string spoken) => new(kind, spoken, 1, 1);

    // The function panel as the ND window reads it: the tabs as 2.0.0 draws them (A350NdPageTests), the LANDING tab's runway row in the
    // form recorded at KJFK 13L (2026-11-21), its field as recorded at VCBI (2026-11-03: "none M FROM THRESHOLD", grey with no landing
    // runway, cyan with one; "2430 M" with an exit).
    private static readonly IReadOnlyList<MfdLine> OnMapData = new[]
    {
        L("tab", "MAP DATA tab, selected"), L("tab", "LANDING tab"), L("tab", "ARPT SEL tab"), L("tab", "STATUS tab"),
    };

    private static IReadOnlyList<MfdLine> OnLanding(string runwayRow, string field) => new[]
    {
        L("tab", "MAP DATA tab"), L("tab", "LANDING tab, selected"), L("tab", "ARPT SEL tab"), L("tab", "STATUS tab"),
        L("text", runwayRow), L("field", field),
    };

    private const string NoExit = "BTV EXIT AT: none M FROM THRESHOLD, cyan";

    private static Func<Task<IReadOnlyList<MfdLine>>> Reads(params IReadOnlyList<MfdLine>[] reads)
    {
        int next = 0;
        return () => Task.FromResult(reads[Math.Min(next++, reads.Length - 1)]);
    }

    // The owner's approach to KMIA 09, 2026-12-21 21:19:47: the function panel stood open on MAP DATA, the window clicked the LANDING
    // tab and judged the one read it took a quarter second later, before the tab was drawn; it closed the panel, looked for the
    // runway's name on the map and said "Runway 09 is not on the airport map." The tab is read until it holds the runway, a moment
    // at most.
    [Fact]
    public async Task The_landing_tab_is_judged_only_once_it_is_drawn()
    {
        var holds = OnLanding("RWY: 09 3962 M, green; ROW LDG DIST: 1490 M, green", NoExit);
        int waits = 0;
        Assert.True(await LandingTabHoldsWithinAsync(Reads(OnMapData, OnMapData, holds), "09", _ => { waits++; return Task.CompletedTask; }));
        Assert.Equal(2, waits);
    }

    [Fact]
    public async Task A_landing_tab_that_never_holds_the_runway_is_given_up_after_the_wait()
    {
        // No landing runway (VCBI before SET LDG RWY): the row reads none and the field is grey.
        var none = OnLanding("RWY: none, green; ROW LDG DIST: none, green", "BTV EXIT AT: none M FROM THRESHOLD, grey");
        var waited = new List<int>();
        Assert.False(await LandingTabHoldsWithinAsync(Reads(OnMapData, none), "09", ms => { waited.Add(ms); return Task.CompletedTask; }));
        Assert.Equal(LandingTabDrawMs, waited.Sum());
        // Another runway's tab is not this runway's either.
        Assert.False(await LandingTabHoldsWithinAsync(Reads(OnLanding("RWY: 27 3962 M, green", NoExit)), "09", _ => Task.CompletedTask));
    }

    // The owner's approach to KMIA 09, 2026-12-21 21:20:21: 1629 was typed, the MFD answered ENTRY OUT OF RANGE (the aircraft's BTV
    // box has no range check: the keys never reached the ND), A/BRK was pressed all the same and armed BRK MED. The field is read
    // before A/BRK is pressed: an entry it did not take leaves it as it stood.
    [Theory]
    [InlineData(NoExit, "BTV EXIT AT: 1629 M, cyan", 1629, ExitEntry.Taken)]
    [InlineData(NoExit, "BTV EXIT AT: 1629 M FROM THRESHOLD, cyan", 1629, ExitEntry.Taken)]
    [InlineData(NoExit, NoExit, 1629, ExitEntry.NotTaken)]
    [InlineData(NoExit, "BTV EXIT AT: none M FROM THRESHOLD, white", 1629, ExitEntry.NotTaken)]   // its colour alone is no entry
    [InlineData("BTV EXIT AT: 2430 M, cyan", "BTV EXIT AT: 2430 M, cyan", 1629, ExitEntry.NotTaken)]   // the exit from before still stands
    [InlineData("BTV EXIT AT: 2430 M, cyan", "BTV EXIT AT: 2430 M, cyan", 2430, ExitEntry.Taken)]      // the same exit, typed again
    [InlineData(NoExit, "BTV EXIT AT: 16290 M, cyan", 1629, ExitEntry.Unknown)]                         // changed, not to this distance
    [InlineData(NoExit, null, 1629, ExitEntry.Unknown)]                                                 // the field was not read
    [InlineData(null, NoExit, 1629, ExitEntry.Unknown)]
    public void The_exit_field_says_whether_it_took_the_entry(string? before, string? after, int metres, ExitEntry expected) =>
        Assert.Equal(expected, EntryOf(before, after, metres));

    [Fact]
    public async Task The_exit_field_is_read_until_it_shows_the_entry()
    {
        var fields = new Queue<string?>(new[] { NoExit, NoExit, "BTV EXIT AT: 1629 M, cyan" });
        int waits = 0;
        Assert.Equal(ExitEntry.Taken, await EntryWithinAsync(NoExit, () => Task.FromResult(fields.Dequeue()), 1629, _ => { waits++; return Task.CompletedTask; }));
        Assert.Equal(2, waits);
        // Never shown: what the last read says, once the wait is over.
        var waited = new List<int>();
        Assert.Equal(ExitEntry.NotTaken, await EntryWithinAsync(NoExit, () => Task.FromResult<string?>(NoExit), 1629, ms => { waited.Add(ms); return Task.CompletedTask; }));
        Assert.Equal(EntryShownMs, waited.Sum());
        Assert.Equal(ExitEntry.Unknown, await EntryWithinAsync(NoExit, () => Task.FromResult<string?>(null), 1629, _ => Task.CompletedTask));
    }

    [Fact]
    public void The_exit_field_is_told_from_the_panels_other_lines()
    {
        Assert.True(IsExitField(L("field", NoExit)));
        Assert.False(IsExitField(L("text", NoExit)));
        Assert.False(IsExitField(L("field", "LDG PERF CODE: WET-5, cyan")));
    }

    // An entry the ND did not take twice: A/BRK is not pressed (pressed with no exit it arms BRK MED), and the window says so. With
    // BTV armed before, A/BRK was pressed off for the new exit, and that is said instead.
    [Fact]
    public void An_exit_the_nd_did_not_take_is_said_with_what_the_autobrake_is_now()
    {
        Assert.Equal("Exit U not set: the ND did not take 1629 meters. A/BRK not pressed. The MFD shows its F-PLN.",
            ExitNotTakenSentence(new TypeExit(1629, "U")));
        Assert.Equal("Exit U not set: the ND did not take 1629 meters. The autobrake is off now. The MFD shows its F-PLN.",
            ExitNotTakenSentence(new TypeExit(1629, "U", AutobrakeOff: true)));
        var culture = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
            Assert.Equal("Exit Q10 not set: the ND did not take 2895 meters. A/BRK not pressed. The MFD shows its F-PLN.",
                ExitNotTakenSentence(new TypeExit(2895, "Q10")));
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = culture; }
    }

    // Any other refusal of the entry after A/BRK went off for it says so too: the pilot had BTV armed a moment ago.
    [Fact]
    public void A_refused_entry_says_when_a_brk_went_off_for_it()
    {
        Assert.Equal("The ND cannot be reached.", EntryRefusal(new TypeExit(1629, "U"), "The ND cannot be reached."));
        Assert.Equal("The ND cannot be reached. The autobrake is off now.",
            EntryRefusal(new TypeExit(1629, "U", AutobrakeOff: true), "The ND cannot be reached."));
    }

    [Fact]
    public void The_pilots_mode_and_range_are_put_back()
    {
        Assert.Equal(new SetEfis(2, 7), ArmSteps("04", new Exit("A", 3120), 2, 7, null)[^1]);
        // Already on PLAN at the zoom: nothing to set or put back.
        Assert.DoesNotContain(ArmSteps("04", new Exit("A", 3120), PlanMode, ZoomRange, null), s => s is SetEfis);
        Assert.Equal("BTV armed, exit B, 2430 meters. ND back to Arc, 20 NM. The MFD shows its F-PLN.", ArmedSentence(new Exit("B", 2430), 3, 6));
        Assert.Equal("BTV armed, exit B, 2430 meters. The MFD shows its F-PLN.", ArmedSentence(new Exit("B", 2430), PlanMode, ZoomRange));
    }

    // Plan 28's first flight (2026-11-24 23:37): the aircraft refused the typed exit, and the window said "Exit L11 set, but the FMA
    // shows BRK MED, not BTV." ("set" untrue); the same arming a minute later worked. R23: it claims nothing about the distance and
    // names the step that worked.
    [Fact]
    public void After_the_entry_with_no_btv_the_window_says_not_armed_and_to_press_again()
    {
        Assert.Equal("BTV armed, exit L11, 1727 meters. ND back to Arc, 40 NM. The MFD shows its F-PLN.", ArmedSentence(new Exit("L11", 1727), 3, 7));
        Assert.Equal("Exit L11 not armed: the FMA shows BRK MED, not BTV. Press Arm exit again. ND back to Arc, 40 NM. The MFD shows its F-PLN.",
            NotArmedSentence(new Exit("L11", 1727), "BRK MED", 3, 7));
        Assert.Equal("Exit L11 not armed: the FMA shows no autobrake, not BTV. Press Arm exit again. The MFD shows its F-PLN.",
            NotArmedSentence(new Exit("L11", 1727), null, PlanMode, ZoomRange));
    }

    // TJSJ, 2026-12-22 (parked, four runs): on the ground A/BRK arms the rejected take-off autobrake, never BTV, so another press
    // of Arm exit ends the same way each time, about half a minute a run. The owner the same day ("Yes, change it"): with BRK RTO
    // on the FMA the window says "BTV arms only in flight." in the place of "Press Arm exit again."; any other word keeps the advice.
    [Fact]
    public void With_brk_rto_on_the_fma_the_window_says_btv_arms_only_in_flight()
    {
        Assert.Equal("Exit U not armed: the FMA shows BRK RTO, not BTV. BTV arms only in flight. ND back to Arc, 40 NM. The MFD shows its F-PLN.",
            NotArmedSentence(new Exit("U", 1759), "BRK RTO", 3, 7));
        Assert.Equal("Exit U not armed: the FMA shows BRK RTO, not BTV. BTV arms only in flight. The MFD shows its F-PLN.",
            NotArmedSentence(new Exit("U", 1759), "BRK RTO", PlanMode, ZoomRange));
        Assert.DoesNotContain("only in flight", NotArmedSentence(new Exit("U", 1759), "BRK MED", 3, 7));
        Assert.DoesNotContain("only in flight", NotArmedSentence(new Exit("U", 1759), null, 3, 7));
    }

    // The exit field cleared in flight (CLR, ENTER) but not on the stand, and the manual names no way: armed, A/BRK pressed once
    // takes BTV off, the one sure clear; not armed, only the field.
    [Fact]
    public void Clear_btv_clears_it()
    {
        Assert.Equal(new Step[] { new SetEfis(PlanMode, ZoomRange), new OpenLandingTab(), new ClearExit(), new CloseFunctions(), new SetEfis(3, 6) },
            ClearSteps(3, 6, autobrake: null));
        Assert.Equal(new Step[] { new SetEfis(PlanMode, ZoomRange), new OpenLandingTab(), new ClearExit(), new CloseFunctions(), new PressAutobrake(1), new SetEfis(3, 6) },
            ClearSteps(3, 6, autobrake: "BTV"));
        Assert.DoesNotContain(ClearSteps(3, 6, autobrake: "BRK MED"), s => s is PressAutobrake);
    }

    // The landing runway's check may open the function panel: it is closed again before the ND is put back.
    [Fact]
    public void Arming_a_runway_sets_it_alone() =>
        Assert.Equal(new Step[] { new SetEfis(PlanMode, ZoomRange), new SetLandingRunway("22"), new CloseFunctions(), new SetEfis(3, 6) }, RunwaySteps("22", 3, 6));

    // A runway chosen from the aircraft's own list is the flight plan's arrival airport's (the owner, 2026-12-22: "Yes, fill it"),
    // and the ND in Plan shows the departure's map until the aircraft is well away from it (computeDefaultPlanAirport): the step
    // names the list's airport, so a runway of the same name is never set on another airport's map. An exit's arming names none.
    [Fact]
    public void Arming_a_runway_from_the_aircrafts_list_names_its_airport()
    {
        Assert.Equal(new Step[] { new SetEfis(PlanMode, ZoomRange), new SetLandingRunway("09", "KMIA"), new CloseFunctions(), new SetEfis(3, 6) },
            RunwaySteps("09", 3, 6, "KMIA"));
        Assert.Contains(new SetLandingRunway("09"), ArmSteps("09", new Exit("T4", 1800), 3, 6, null));
    }

    // The map's own line, as the ND window reads it: the airport's name, its ident, its three-letter code.
    [Theory]
    [InlineData("Airport: LUIS MUNOZ MARIN INTL TJSJ SJU", "TJSJ", true)]
    [InlineData("Airport: LUIS MUNOZ MARIN INTL TJSJ SJU", "KMIA", false)]
    [InlineData("Airport: FINKENWERDER EDHI XFW", "EDHI", true)]
    [InlineData("Airport: FINKENWERDER EDHI XFW", "EDH", false)]
    public void The_maps_airport_line_says_whether_it_shows_an_airport(string line, string airport, bool shows) =>
        Assert.Equal(shows, MapShows(line, airport));

    [Fact]
    public void Another_airports_map_is_said_with_the_way_that_works() =>
        Assert.Equal("The airport map does not show KMIA, so runway 09 cannot be set there: choose runway 09 in the MFD's arrival.",
            OtherAirportSentence("09", "KMIA"));

    // KJFK 13L (2026-11-21): the FMS arrival had given the LANDING tab its runway and BTV EXIT AT was open, so SET LDG RWY on the map,
    // whose 13L name lies under taxiways C1 and U1, is not needed. Before a landing runway (VCBI, 2026-11-03) the tab reads none, grey.
    // Both as 2.0.0 draws them (TJSJ, 2026-12-22): runway 10 set with SET LDG RWY, and none with the airport not in the F-PLN.
    [Fact]
    public void The_landing_tab_says_whether_it_holds_the_runway()
    {
        var set = A350NdPage.Read(Cap("v2_nd_cpt_plan_zoom_landing_tab_10"), PlanMode, ZoomRange);
        Assert.Equal("10", LandingTabRunway(set));
        Assert.True(LandingTabHolds(set, "10"));
        Assert.False(LandingTabHolds(set, "28"));
        var none = A350NdPage.Read(Cap("v2_nd_cpt_plan_zoom_landing_tab_none"), PlanMode, ZoomRange);
        Assert.Null(LandingTabRunway(none));
        Assert.False(LandingTabHolds(none, "10"));
    }

    // The field as 2.0.0 draws it (TJSJ 10, 2026-12-22): "M FROM THRESHOLD" stays after an entry, where 1.2.8 drew "2430 M" alone.
    // With the MFD's note pad open the typed distance never reached the field: it stood as before [A350-52].
    [Fact]
    public void The_measured_exit_field_says_whether_it_took_the_entry()
    {
        static string Field(string fixture) => A350NdPage.Read(Cap(fixture), PlanMode, ZoomRange).Single(IsExitField).Spoken;
        string none = Field("v2_nd_cpt_plan_zoom_landing_tab_10"), set = Field("v2_nd_cpt_plan_zoom_landing_tab_10_exit_1759");
        Assert.Equal(NoExit, none);
        Assert.Equal("BTV EXIT AT: 1759 M FROM THRESHOLD, cyan", set);
        Assert.Equal(ExitEntry.Taken, EntryOf(none, set, 1759));
        Assert.Equal(ExitEntry.NotTaken, EntryOf(none, none, 1759));
        Assert.Equal(ExitEntry.NotTaken, EntryOf(set, set, 1823));   // the note pad open: 1759 still stood
        Assert.Equal("BTV EXIT AT: none M FROM THRESHOLD, grey", Field("v2_nd_cpt_plan_zoom_landing_tab_none"));
    }

    [Fact]
    public void A_runway_name_under_a_taxiways_is_said_with_what_to_do() =>
        Assert.Equal("Runway 13L's name on the airport map lies under a taxiway's, so SET LDG RWY cannot be reached there: choose runway 13L in the MFD's arrival.",
            HiddenRunwaySentence("13L"));

    // What the aircraft shows once armed: the FMA's autobrake word, and the ND's BTV block.
    [Theory]
    [InlineData("  FMA autothrust: SPEED, green; BTV, cyan", "BTV")]
    [InlineData("  FMA autothrust: SPEED, green; BRK MED, cyan", "BRK MED")]
    [InlineData("  FMA autothrust: THR IDLE, green; BTV, green", "BTV")]
    [InlineData("  FMA autothrust: BRK RTO, cyan", "BRK RTO")]   // on the ground: the word the not-armed sentence tells the ground by
    [InlineData("  FMA autothrust: SPEED, green", null)]
    public void The_autobrake_is_read_from_the_fma(string fma, string? word) =>
        Assert.Equal(word, AutobrakeOf(new[] { "  Speed: 250 knots", fma }));

    // TJSJ, 2.0.0 (2026-12-22, parked): the exit typed there, read back off the ND's BTV block, whose row the aircraft draws over
    // its prompt (A350NdPageTests.An_exit_row_drawn_over_its_prompt_reads_alone); none with the landing runway alone.
    [Fact]
    public void The_exit_typed_on_the_ground_is_read_from_the_nd()
    {
        Assert.Equal(1759, ExitSetOf(Cap("v2_nd_cpt_plan_zoom_landing_tab_10_exit_1759")));
        Assert.Null(ExitSetOf(Cap("v2_nd_cpt_plan_zoom_landing_tab_10")));
    }

    // In flight, OTHH 34L with 2637 m set (2026-12-24); on its airport map in the approach none is set.
    [Fact]
    public void The_exit_set_is_read_from_the_nd()
    {
        Assert.Equal(2637, ExitSetOf(Cap("v2_nd_box_landing_tab")));
        Assert.Null(ExitSetOf(Cap("v2_nd_cpt_plan_zoom_landing_tab_none")));
    }

    [Fact]
    public void No_exit_set_reads_none()
    {
        Assert.Null(ExitSetOf(Cap("v2_nd_cpt_plan_zoom_airport")));
        Assert.Null(ExitSetOf(Cap("v2_nd_cpt_arc_20")));
    }

    // Review 2026-11-04 (forms W4): the ND window read the exits once, so on approach the list still held the departure's exits, and Arm
    // exit set the old runway and typed the old distance. Arm exit reads them again first, and arms the exit only as it stands now.
    [Fact]
    public void An_exit_still_on_the_landing_runway_is_armed_at_its_distance_now()
    {
        var fresh = new ExitsRead("22", new[] { new Exit("A1", 1200), new Exit("B2", 2410) });
        var (exit, refusal) = Recheck(new Exit("B2", 2430), "22", fresh);
        Assert.Null(refusal);
        Assert.Equal(new Exit("B2", 2410), exit);
    }

    [Fact]
    public void Another_landing_runway_or_a_missing_exit_is_refused()
    {
        var other = Recheck(new Exit("B2", 2430), "22", new ExitsRead("04", new[] { new Exit("B2", 900) }));
        Assert.Null(other.Exit);
        Assert.Equal("The landing runway is now 04, not 22: choose an exit again, then Arm exit.", other.Refusal);
        var gone = Recheck(new Exit("B2", 2430), "22", new ExitsRead("22", new[] { new Exit("A1", 1200) }));
        Assert.Null(gone.Exit);
        Assert.Equal("Exit B2 is no longer on runway 22: choose an exit again, then Arm exit.", gone.Refusal);
        var none = Recheck(new Exit("B2", 2430), "22", new ExitsRead(null, Array.Empty<Exit>()));
        Assert.Equal("The airport map shows no exits for the landing runway.", none.Refusal);
    }

    // The owner's approach to KBOS 22L, 2026-11-22 [A350-23]. The map's own list is each taxiway NAME drawn within 60 m of the
    // runway's line, at the name's place: it read N3 10 m, R 400, Y 950, F 1290, H 1380, C 1460, P 1600, M1 2310. The aircraft's
    // own exit lines of that runway are the list instead: those it lets be selected, ahead of the landing
    // threshold, each at the whole metres its own selection gives BTV.
    [Fact]
    public void The_exits_are_the_aircrafts_own_exit_lines()
    {
        var own = new A350LandingExits("KBOS", "22L", new[]
        {
            new A350ExitLine("P", 1513.2, 4.2, 0.7, Selectable: true, Ahead: true),
            new A350ExitLine("F", 1052.0, 3.8, 0.1, Selectable: true, Ahead: true),
            new A350ExitLine("R", 403.3, 3.4, -179.8, Selectable: false, Ahead: true),     // the other direction's: refused
            new A350ExitLine("X", 500.0, 3.0, 10, Selectable: true, Ahead: false),         // behind the landing threshold
            new A350ExitLine("M1", 2275.5, 3.9, 0.3, Selectable: true, Ahead: true),
        });
        var read = FromAircraft(own)!;
        Assert.Equal("Runway 22L exits: F 1052 meters, P 1513, M1 2276.", ExitsSentence(read));
        Assert.Null(FromAircraft(null));
        Assert.Null(FromAircraft(own with { Lines = own.Lines.Where(l => !l.Selectable || !l.Ahead).ToList() }));   // none to pick: the map's names
    }

    // 2.0.0 measured on the ground at EDHI with EDDB 06R as the destination runway (2026-12-19): the aircraft offered M4 1218.4 m, M6 1704.1,
    // M7 2147.8, M8 3462.5, M9 3632.5 and END 3718.3, and not M2 and M1 (behind the landing threshold) nor M3 and M5 (their lines run
    // against the landing direction), and the app said "Runway 06R exits: M4 1218 meters, M6 1704, M7 2148, M8 3463, M9 3632, END 3718."
    // The measurement kept one decimal, so M8 is a hair over 3462.5 and M9 a hair under 3632.5 (the app says 3463 and 3632). The
    // metres of the four refused lines were not recorded: theirs here only place them, never read.
    [Fact]
    public void The_measured_btv_exit_reads()
    {
        var own = new A350LandingExits("EDDB", "06R", new[]
        {
            new A350ExitLine("M9", 3632.46, 3.0, 20, Selectable: true, Ahead: true),
            new A350ExitLine("M2", 400.0, 3.0, 20, Selectable: true, Ahead: false),       // behind the landing threshold
            new A350ExitLine("M4", 1218.4, 3.0, 20, Selectable: true, Ahead: true),
            new A350ExitLine("M3", 900.0, 3.0, 160, Selectable: false, Ahead: true),      // runs against the landing direction
            new A350ExitLine("END", 3718.3, 0.0, 0, Selectable: true, Ahead: true),
            new A350ExitLine("M6", 1704.1, 3.0, 20, Selectable: true, Ahead: true),
            new A350ExitLine("M1", 200.0, 3.0, 20, Selectable: true, Ahead: false),       // behind the landing threshold
            new A350ExitLine("M7", 2147.8, 3.0, 20, Selectable: true, Ahead: true),
            new A350ExitLine("M5", 1500.0, 3.0, 160, Selectable: false, Ahead: true),     // runs against the landing direction
            new A350ExitLine("M8", 3462.52, 3.0, 20, Selectable: true, Ahead: true),
        });
        Assert.Equal(new[] { "M4", "M6", "M7", "M8", "M9", "END" }, own.Offered.Select(l => l.Name));

        var culture = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            foreach (var name in new[] { "en-US", "de-DE", "sv-SE" })
            {
                System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo(name);
                var read = FromAircraft(own)!;
                Assert.Equal("06R", read.Runway);
                Assert.Equal(new[] { ("M4", 1218), ("M6", 1704), ("M7", 2148), ("M8", 3463), ("M9", 3632), ("END", 3718) },
                    read.Exits.Select(e => (e.Name, e.Metres)));
                Assert.Equal("Runway 06R exits: M4 1218 meters, M6 1704, M7 2148, M8 3463, M9 3632, END 3718.", ExitsSentence(read));
            }
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = culture;
        }
    }

    [Fact]
    public void Of_two_exits_of_one_name_the_one_chosen_is_armed()
    {
        var fresh = new ExitsRead("04", new[] { new Exit("B", 300), new Exit("B", 910) });
        Assert.Equal(new Exit("B", 910), Recheck(new Exit("B", 910), "04", fresh).Exit);
        Assert.Equal(new Exit("B", 300), Recheck(new Exit("B", 300), "04", fresh).Exit);
    }

    // Reading the exits turns the side's EFIS knobs: said before they move, and nothing when the ND is on the zoomed Plan already.
    [Fact]
    public void Moving_the_nd_to_read_the_exits_is_said_first()
    {
        Assert.Equal("Reading the exits: the ND goes to Plan, zoomed, then back to Arc, 20 NM.", ReadingSentence(3, 6));
        Assert.Equal("Reading the exits.", ReadingSentence(PlanMode, ZoomRange));
    }
}
