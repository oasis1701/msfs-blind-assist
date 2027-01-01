using MSFSBlindAssist.Aircraft.Citation680;
using System.Windows.Forms;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>The touchscreen window's row model and key map, against rows the live agent produced 2026-09-10.</summary>
public class C680GtcRowsTests
{
    private static readonly string[] SpeedBugs =
    {
        "Page: Speed Bugs", "Takeoff", "Landing", "Pilot COM1 Volume | COM1 Freq Push:1-2 Hold:", "[Audio & Radios]", "[Intercom] (disabled)",
        "[All On]", "[All Off] (disabled)", "[V1]", "[110 KT]", "[Back]", "[Home]",
        "Knob: dual-knob|COM1 Freq, push: COM 1 or 2, hold: swap", "Knob: center-knob|Pilot COM1 Volume"
    };

    [Fact]
    public void ParsesTitleTextButtonsAndKnobs()
    {
        var rows = C680GtcRows.Parse(SpeedBugs);
        Assert.Equal(C680GtcRows.Kind.Title, rows[0].Kind);
        Assert.Equal("Speed Bugs", rows[0].Label);
        Assert.Equal("Speed Bugs", C680GtcRows.TitleOf(rows));
        Assert.Equal(C680GtcRows.Kind.Text, rows[1].Kind);
        var allOff = rows.Single(r => r.Label == "All Off");
        Assert.Equal(C680GtcRows.Kind.Button, allOff.Kind);
        Assert.False(allOff.Enabled);
        Assert.Equal(3, allOff.ButtonIndex);   // fourth [ ] row → index 3 in the agent's button list
        var knobs = C680GtcRows.Knobs(rows);
        Assert.Equal(new[] { "dual-knob", "center-knob" }, knobs.Select(k => k.KnobKind).ToArray());
        Assert.Equal("COM1 Freq, push: COM 1 or 2, hold: swap", knobs[0].Label);   // the colons are the label's, kept whole
        Assert.DoesNotContain(C680GtcRows.Listed(rows), r => r.Kind == C680GtcRows.Kind.Knob);   // walked, never listed
    }

    [Fact]
    public void KeyboardPageIsRecognisedByItsLetters()
    {
        var kb = C680GtcRows.Parse(new[] { "Page: Add Origin", "[A]", "[B]", "[C]", "[Backspace]", "[Enter]" });
        Assert.True(C680GtcRows.IsKeyboardPage(kb));
        var pad = C680GtcRows.Parse(new[] { "Page: COM1 Standby", "[0]", "[1]", "[9]", "[Enter]" });
        Assert.True(C680GtcRows.IsKeyboardPage(pad));
        Assert.False(C680GtcRows.IsKeyboardPage(C680GtcRows.Parse(SpeedBugs)));
    }

    [Fact]
    public void AKeyboardPageListsOnlyTheKeysTypingDoesNotPress()
    {
        // The Waypoint Identifier Lookup as the agent read it, 2026-12-03 (MSFS 2020).
        var page = C680GtcRows.Parse(new[]
        {
            "Page: Waypoint Identifier Lookup", "blank | Waypoint Identifier Lookup", "[A]", "[B]", "[Find]", "[123...]", "[Backspace]",
            "[C]", "[N]", "[1]", "[2]", "[0]", "[SPC] (disabled)", "Bottom bar:", "[Back]", "[Enter]", "Knob: dual-knob|Data Entry, push Enter"
        });
        var listed = C680GtcRows.Listed(page);
        Assert.Equal(new[] { "Waypoint Identifier Lookup", "blank | Waypoint Identifier Lookup", "Find", "123...", "Bottom bar:", "Back", "Enter" },
            listed.Select(r => r.Label).ToArray());
        Assert.Equal(2, listed.Single(r => r.Label == "Find").ButtonIndex);   // A 0, B 1, Find 2: the agent's index survives the filter

        // The Transponder keypad is octal: 0–7 only (2026-12-03).
        var transponder = C680GtcRows.Parse(new[] { "Page: Transponder", "7000", "[BKSP]", "[0]", "[1]", "[2]", "[3]", "[4]", "[5]", "[6]", "[7]", "[IDENT]", "[VFR]", "[Enter]" });
        Assert.True(C680GtcRows.IsKeyboardPage(transponder));
        Assert.Equal(new[] { "IDENT", "VFR", "Enter" }, C680GtcRows.Listed(transponder).Where(r => r.Kind == C680GtcRows.Kind.Button).Select(r => r.Label).ToArray());

        var home = C680GtcRows.Parse(new[] { "Page: Waypoint Info", "[Airport]", "[VOR]", "[A]" });   // not a keyboard: nothing hidden
        Assert.Equal(4, C680GtcRows.Listed(home).Count);
    }

    [Fact]
    public void BackspaceSpeaksWhatItRemovedAndAPointIsNothingOnAKeypadWithoutOne()
    {
        var before = C680GtcRows.Parse(new[] { "Page: Waypoint Identifier Lookup", "EGLL | Heathrow", "[Find]" });
        var after = C680GtcRows.Parse(new[] { "Page: Waypoint Identifier Lookup", "EGL | London", "[Find]" });
        Assert.Equal("L", C680GtcRows.RemovedByBackspace(before, after));
        var last = C680GtcRows.Parse(new[] { "Page: Transponder", "7" });
        var empty = C680GtcRows.Parse(new[] { "Page: Transponder", "blank" });
        Assert.Equal("7", C680GtcRows.RemovedByBackspace(last, empty));
        Assert.Equal("", C680GtcRows.RemovedByBackspace(empty, empty));
        Assert.True(C680GtcRows.IsBackspaceKey("BKSP"));

        var com = C680GtcRows.Parse(new[] { "Page: COM1 Standby", "124.850", "[0]", "[1]", "[9]", "[BKSP]", "[XFER]" });
        Assert.Null(C680GtcRows.KeyToButtonLabel(Keys.OemPeriod, keyboardUp: true, com));   // the COM keypad places the decimal itself
        Assert.Equal(".", C680GtcRows.KeyToButtonLabel(Keys.OemPeriod, keyboardUp: true));
    }

    [Fact]
    public void PasteTypesEachCharacterOnTheTouchscreensOwnKeys()
    {
        var com = C680GtcRows.Parse(new[] { "Page: COM1 Standby", "124.850", "[0]", "[1]", "[2]", "[3]", "[BKSP]", "[XFER]" });
        Assert.Equal(new[] { "1", "2", "1", "2", "3" }, C680GtcRows.PasteLabels(" 121.23 ", com, out var refused));   // the keypad places the point
        Assert.Null(refused);
        Assert.Equal(new[] { "1", "2", "1", "2", "3" }, C680GtcRows.PasteLabels("121,23", com, out _));            // a comma decimal too
        Assert.Equal(new[] { "E", "G", "L", "L" }, C680GtcRows.PasteLabels("egll", C680GtcRows.Parse(new[] { "Page: Lookup" }), out _));
        Assert.Empty(C680GtcRows.PasteLabels("12-3", com, out refused));
        Assert.Equal('-', refused);
    }

    [Fact]
    public void FindRowSearchesForwardAndBackWrappingRound()
    {
        var lines = new[] { "Page: Active Flight Plan", "[EGLL Heathrow]", "[Altitude, none]", "[ESGG Landvetter]", "[EGLL ILS 27L]" };
        Assert.Equal(1, C680GtcRows.FindRow(lines, "egll", -1, forward: true));    // from the top, case ignored
        Assert.Equal(4, C680GtcRows.FindRow(lines, "EGLL", 1, forward: true));     // next
        Assert.Equal(1, C680GtcRows.FindRow(lines, "EGLL", 4, forward: true));     // wraps
        Assert.Equal(4, C680GtcRows.FindRow(lines, "EGLL", 1, forward: false));    // previous wraps back
        Assert.Equal(3, C680GtcRows.FindRow(lines, "ESGG", 3, forward: true));     // the only match is found again
        Assert.Equal(-1, C680GtcRows.FindRow(lines, "KJFK", 0, forward: true));
    }

    [Fact]
    public void MinimumsKeypadWithBkspAndNoEnterIsAKeypad()
    {
        var mins = C680GtcRows.Parse(new[] { "Page: Minimums", "[0]", "[1]", "[9]", "[BKSP]", "[Minimums Baro]" });
        Assert.True(C680GtcRows.IsKeyboardPage(mins));
        Assert.Equal("BKSP", C680GtcRows.KeyToButtonLabel(Keys.Back, keyboardUp: true, mins));
        var kb = C680GtcRows.Parse(new[] { "Page: Add Origin", "[A]", "[B]", "[C]", "[Backspace]", "[Enter]" });
        Assert.Equal("Backspace", C680GtcRows.KeyToButtonLabel(Keys.Back, keyboardUp: true, kb));
    }

    [Fact]
    public void TheBarsAreSplitFromThePageWithoutMovingButtonIndices()
    {
        var rows = C680GtcRows.Parse(new[] { "Page: Services", "[Music] (disabled)", "[ACARS]", "Radio bar:", "[Audio & Radios]", "[COM1 124.850]", "Bottom bar:", "[Back]", "[Home]", "Knob: center-knob|b" });
        var kept = C680GtcRows.WithoutBars(rows);
        Assert.Equal(new[] { "Page: Services", "[Music] (disabled)", "[ACARS]", "Knob: center-knob|b" }, kept.Select(r => r.Raw).ToArray());
        Assert.Equal(1, kept.Single(r => r.Label == "ACARS").ButtonIndex);
        Assert.Equal(4, rows.Single(r => r.Label == "Back").ButtonIndex);

        // The Bars stop: the two bars with their markers, and nothing of the page or the knobs.
        var bars = C680GtcRows.Bars(rows);
        Assert.Equal(new[] { "Radio bar:", "[Audio & Radios]", "[COM1 124.850]", "Bottom bar:", "[Back]", "[Home]" }, bars.Select(r => r.Raw).ToArray());
        Assert.Equal(4, bars.Single(r => r.Label == "Back").ButtonIndex);
        Assert.Equal(rows.Count, kept.Count + bars.Count);   // every row is in exactly one of the two
        Assert.Empty(C680GtcRows.Bars(C680GtcRows.Parse(new[] { "Page: Remove LARGA?", "[OK]", "[Cancel]" })));
    }

    [Fact]
    public void APressThatRelabelsItsButtonSpeaksTheNewLabel()
    {
        var after = C680GtcRows.Parse(new[] { "Page: PFD Home", "[Nav Source LOC1]", "[Bearing 1 OFF]" });
        Assert.Equal("Nav Source LOC1", C680GtcRows.SpokenAfterPress(after, 1, "Nav Source FMS"));
        Assert.Equal("Bearing 1 OFF", C680GtcRows.SpokenAfterPress(after, 2, "Bearing 1 OFF"));
        Assert.Equal("Home", C680GtcRows.SpokenAfterPress(after, -1, "Home"));
        Assert.Equal("Nav Source LOC1", C680GtcRows.SpokenAfterPress(after, 1, "Nav Source FMS", rowCountBefore: 3));
    }

    [Fact]
    public void APressThatChangedTheRowCountSpeaksWhatWasPressed()
    {
        // Add Origin opened a keyboard under the same title; row 6 became Backspace (2026-12-03, MSFS 2020).
        var after = C680GtcRows.Parse(new[] { "Page: Active Flight Plan", "blank", "[A]", "[B]", "[Find]", "[123...]", "[Backspace]", "[C]" });
        Assert.Equal("Add Origin", C680GtcRows.SpokenAfterPress(after, 6, "Add Origin", rowCountBefore: 29));
    }

    [Fact]
    public void TypedKeysMapToOnScreenLabels()
    {
        Assert.Equal("K", C680GtcRows.KeyToButtonLabel(Keys.K, keyboardUp: true));
        Assert.Equal("7", C680GtcRows.KeyToButtonLabel(Keys.D7, keyboardUp: true));
        Assert.Equal("7", C680GtcRows.KeyToButtonLabel(Keys.NumPad7, keyboardUp: true));
        Assert.Equal("Backspace", C680GtcRows.KeyToButtonLabel(Keys.Back, keyboardUp: true));
        Assert.Null(C680GtcRows.KeyToButtonLabel(Keys.Enter, keyboardUp: true));   // Enter presses the selected row, even on a keyboard (2026-12-03)
        Assert.Null(C680GtcRows.KeyToButtonLabel(Keys.K, keyboardUp: false));
        Assert.Null(C680GtcRows.KeyToButtonLabel(Keys.Control | Keys.K, keyboardUp: true));   // chords are never typing
    }

    // The Active Flight Plan as the agent lists it (EGLL, ESGG, MSFS 2020, 2026-12-03): one row per
    // leg, a leg with boxes marked "(menu)".
    private static readonly string[] FlightPlan =
    {
        "Page: Active Flight Plan", "EGLL / blank | ALT | FPA/SPD", "[PROC]", "[Standby Flight Plan] (disabled)",
        "[Origin - EGLL Select Runway]", "[ESGG Landvetter] (menu)", "[EGLL Heathrow, active leg] (menu)",
        "[MANSEQ] (disabled) (menu)", "[Add Enroute Waypoint]", "Bottom bar:", "[Back]", "Knob: center-knob|b"
    };

    [Fact]
    public void ALegWithBoxesIsOneRowCarryingTheMenuToken()
    {
        var rows = C680GtcRows.Parse(FlightPlan);
        var egll = rows.Single(r => r.Label == "EGLL Heathrow, active leg");   // the label the agent looks the leg up by
        Assert.True(egll.HasMenu);
        Assert.Equal("[EGLL Heathrow, active leg] (menu)", egll.Display);   // the token the pilot hears
        Assert.Equal(4, egll.ButtonIndex);
        var manseq = rows.Single(r => r.Label == "MANSEQ");
        Assert.False(manseq.Enabled);
        Assert.True(manseq.HasMenu);
        Assert.False(rows.Single(r => r.Label == "PROC").HasMenu);
        Assert.Equal("[Standby Flight Plan] (disabled)", rows.Single(r => r.Label == "Standby Flight Plan").Display);
    }

    [Fact]
    public void LegBoxesParseForTheContextMenu()
    {
        var boxes = C680GtcRows.ParseLegBoxes("alt|Altitude: at or above 810 feet\nspd|Speed and angle: none (disabled)");
        Assert.Equal(new[] { ("alt", "Altitude: at or above 810 feet", true), ("spd", "Speed and angle: none", false) }, boxes.ToArray());
        Assert.Empty(C680GtcRows.ParseLegBoxes(""));
    }

    [Fact]
    public void PageSummaryReadsTheTitleAndTextButNotTheBars()
    {
        // Weight and Fuel, Landing tab, 2026-09-15.
        var rows = C680GtcRows.Parse(new[]
        {
            "Page: Weight and Fuel", "Est. Landing Weight | blank | LB", "minus | 0 | LB", "[Landing tab, selected]", "[Fuel Reserves 0 GAL]",
            "Radio bar:", "[COM1 124.850]", "Bottom bar:", "[Back]", "Knob: center-knob|b"
        });
        Assert.Equal("Weight and Fuel. Est. Landing Weight, blank, LB. minus, 0, LB", C680GtcRows.PageSummary(rows));
    }

    [Fact]
    public void PageSummaryOfAButtonOnlyPageCountsItsOwnButtons()
    {
        var rows = C680GtcRows.Parse(new[] { "Page: Services", "[Music] (disabled)", "[ACARS]", "Bottom bar:", "[Back]", "[Home]", "Knob: center-knob|b" });
        Assert.Equal("Services. 2 buttons", C680GtcRows.PageSummary(rows));
    }

    [Fact]
    public void KnobChordsWalkTurnPushAndHold()
    {
        Assert.Equal("prev", C680GtcRows.KeyToKnobCommand(Keys.Control | Keys.Left));
        Assert.Equal("next", C680GtcRows.KeyToKnobCommand(Keys.Control | Keys.Right));
        Assert.Equal("inc", C680GtcRows.KeyToKnobCommand(Keys.Control | Keys.Up));
        Assert.Equal("dec", C680GtcRows.KeyToKnobCommand(Keys.Control | Keys.Down));
        Assert.Equal("inc2", C680GtcRows.KeyToKnobCommand(Keys.Control | Keys.Shift | Keys.Up));
        Assert.Equal("dec2", C680GtcRows.KeyToKnobCommand(Keys.Control | Keys.Shift | Keys.Down));
        Assert.Equal("push", C680GtcRows.KeyToKnobCommand(Keys.Control | Keys.Enter));
        Assert.Equal("hold", C680GtcRows.KeyToKnobCommand(Keys.Control | Keys.Shift | Keys.Enter));
        Assert.Equal("left", C680GtcRows.KeyToKnobCommand(Keys.Alt | Keys.Left));
        Assert.Null(C680GtcRows.KeyToKnobCommand(Keys.Right));
        Assert.Null(C680GtcRows.KeyToKnobCommand(Keys.Control | Keys.Shift | Keys.Left));
    }

    // 2026-12-11 13:26:50: an Enter posted to the window arrived as Ctrl+Enter from a stale Ctrl in the UI thread's key
    // state, pushed the COM knob and spoke "COM2 Freq, push 1–2, hold swap". A modifier counts only while held.
    [Fact]
    public void AStaleModifierNeverMakesAKnobChord()
    {
        var enter = C680GtcRows.WithHeldModifiers(Keys.Control | Keys.Enter, ctrlHeld: false, shiftHeld: false, altHeld: false);
        Assert.Equal(Keys.Enter, enter);
        Assert.Null(C680GtcRows.KeyToKnobCommand(enter));
        Assert.Equal("push", C680GtcRows.KeyToKnobCommand(C680GtcRows.WithHeldModifiers(Keys.Control | Keys.Enter, true, false, false)));
        Assert.Equal("push", C680GtcRows.KeyToKnobCommand(C680GtcRows.WithHeldModifiers(Keys.Control | Keys.Shift | Keys.Enter, true, false, false)));
        Assert.Equal("hold", C680GtcRows.KeyToKnobCommand(C680GtcRows.WithHeldModifiers(Keys.Control | Keys.Shift | Keys.Enter, true, true, false)));
        Assert.Equal(Keys.Left, C680GtcRows.WithHeldModifiers(Keys.Alt | Keys.Left, true, true, false));
    }

    [Fact]
    public void ATurnSpeaksTheRowItChanged()
    {
        // PFD Home, RightKnob_Small_INC: STBY 124.850 → 124.855 (2026-12-03, MSFS 2020).
        var before = C680GtcRows.Parse(new[] { "Page: PFD Home", "Radio bar:", "[COM1 121.500]", "[STBY 124.850]", "[COM2 121.500]", "[STBY 124.850]", "Knob: dual-knob|COM1 Freq" });
        var after = C680GtcRows.Parse(new[] { "Page: PFD Home", "Radio bar:", "[COM1 121.500]", "[STBY 124.855]", "[COM2 121.500]", "[STBY 124.850]", "Knob: dual-knob|COM1 Freq" });
        Assert.Equal("STBY 124.855", C680GtcRows.ChangedAfterTurn(before, after));
        Assert.Equal("", C680GtcRows.ChangedAfterTurn(before, before));   // a volume knob on a page that shows no volume
    }

    private static C680GtcRows.GtcRow Row(string raw) => C680GtcRows.Parse(new[] { raw })[0];

    [Fact]
    public void ACursorRowThatChangesSoonAfterAPressIsSpoken()
    {
        // Live 2026-12-03: Request read back "In Progress | Cancel", and the row turned
        // "Ready for Import | Import" within 1.5 s; a time window after the press silenced it.
        var pressed = Row("[In Progress | Cancel]");
        var ready = Row("[Ready for Import | Import]");
        Assert.Equal("Ready for Import, Import", C680GtcRows.CursorRowChange(pressed, ready, justSpoken: "In Progress, Cancel"));
    }

    [Fact]
    public void ACursorRowChangeIsNotSpokenTwice()
    {
        var before = Row("[Nav Source FMS]");
        var after = Row("[Nav Source LOC1]");
        Assert.Equal("", C680GtcRows.CursorRowChange(before, after, justSpoken: "Nav Source LOC1"));   // the press read it back
        Assert.Equal("", C680GtcRows.CursorRowChange(after, after));   // no change
        Assert.Equal("", C680GtcRows.CursorRowChange(null, after));
    }

    [Fact]
    public void APopupThatOpensOrClosesByItselfUnderTheSameTitleIsSpoken()
    {
        var page = C680GtcRows.Parse(new[] { "Page: Waypoint Options", "Layer: 0", "[Remove]" });
        var popup = C680GtcRows.Parse(new[] { "Page: Waypoint Options", "Layer: 5", "Remove LARGA?", "[OK]", "[Cancel]" });
        Assert.Equal("Remove LARGA?", C680GtcRows.LayerChangeSpeech("0", "Waypoint Options", popup, C680GtcRows.Listed(popup)));
        Assert.Equal("Waypoint Options", C680GtcRows.LayerChangeSpeech("5", "Waypoint Options", page, C680GtcRows.Listed(page)));   // closed again
        Assert.Equal("", C680GtcRows.LayerChangeSpeech("0", "Waypoint Options", page, C680GtcRows.Listed(page)));   // nothing moved
        Assert.Equal("", C680GtcRows.LayerChangeSpeech("0", "Active Flight Plan", popup, C680GtcRows.Listed(popup)));   // a new page: its title is spoken already
    }

    [Fact]
    public void AnEntryFieldReadsWithCommasAfterBackspace()
    {
        Assert.Equal("EGK, BRAZIL", C680GtcRows.CursorRowChange(Row("EGKA | Shoreham"), Row("EGK | BRAZIL")));
        Assert.Equal("", C680GtcRows.CursorRowChange(Row("EGKA | Shoreham"), Row("EGKA | Shoreham")));   // the lookup filled the same match back in
        Assert.Equal("Import, disabled", C680GtcRows.RowSpeech(Row("[Import] (disabled)")));
    }

    // Avionics Settings as the live agent read it 2026-12-14 (MYNN): the Units tab adds two text rows above the tabs.
    private static readonly string[] AlertsTab =
    {
        "Page: Avionics Settings", "Layer: 0", "14–Dec–2026 | 22:07:36 | UTC", "[System tab]", "[Units tab]", "[Alerts tab, selected]",
        "[MFD Fields tab]", "[Audio tab]", "[Arrival Alert, off] (disabled)", "Bottom bar:", "[Back]", "[Home]",
    };
    private static readonly string[] UnitsTab =
    {
        "Page: Avionics Settings", "Layer: 0", "14–Dec–2026 | 22:07:34 | UTC", "Magnetic Variance | 0°E", "Cockpit/Cabin Temperature | Fahrenheit ( ° ) | F",
        "[System tab]", "[Units tab, selected]", "[Alerts tab]", "[MFD Fields tab]", "[Audio tab]", "[Nav Angle, Magnetic( ° )]",
        "Bottom bar:", "[Back]", "[Home]",
    };

    [Fact]
    public void ThePressedTabKeepsTheCursorWhereverItsPageMovesIt()
    {
        var before = C680GtcRows.Listed(C680GtcRows.Parse(AlertsTab));
        var after = C680GtcRows.Listed(C680GtcRows.Parse(UnitsTab));
        int pressed = before.ToList().FindIndex(r => r.Label == "Units tab");
        int now = C680GtcRows.PressedRowAfter(before, pressed, after);
        Assert.Equal("Units tab, selected", after[now].Label);
        Assert.NotEqual(pressed, now);   // the old row number now names another row
    }

    [Fact]
    public void ABarButtonOrAButtonGoneFromThePageDoesNotHoldTheCursor()
    {
        var before = C680GtcRows.Listed(C680GtcRows.Parse(AlertsTab));
        var after = C680GtcRows.Listed(C680GtcRows.Parse(UnitsTab));
        Assert.Equal(-1, C680GtcRows.PressedRowAfter(before, before.ToList().FindIndex(r => r.Label == "Home"), after));   // a bar's button
        var home = C680GtcRows.Listed(C680GtcRows.Parse(new[] { "Page: MFD Home", "[Map Settings]", "[Traffic]", "Bottom bar:", "[MSG]" }));
        Assert.Equal(-1, C680GtcRows.PressedRowAfter(before, before.ToList().FindIndex(r => r.Label == "Units tab"), home));
    }

    [Theory]
    [InlineData("COM1 Freq, push: COM 1 or 2, hold: swap", "STBY 124.300", "COM1 Freq, STBY 124.300, push: COM 1 or 2, hold: swap")]
    [InlineData("NAV1 Freq, hold: swap", "STBY 113.90", "NAV1 Freq, STBY 113.90, hold: swap")]
    [InlineData("Pilot COM1 Volume", "volume 60%", "Pilot COM1 Volume, volume 60%")]
    [InlineData("Pane, Range, push: Pan", "Range: 50 NM", "Pane, Range, Range: 50 NM, push: Pan")]
    [InlineData("COM1 Freq, push: COM 1 or 2, hold: swap", "", "COM1 Freq, push: COM 1 or 2, hold: swap")]
    [InlineData("Data Entry, push: Enter, hold: swap", "  ", "Data Entry, push: Enter, hold: swap")]
    public void A_picked_knob_says_its_value_after_its_name(string label, string value, string spoken)
        => Assert.Equal(spoken, C680GtcRows.KnobWithValue(label, value));

    [Theory]
    [InlineData("inc", true)]
    [InlineData("dec", true)]
    [InlineData("inc2", true)]
    [InlineData("dec2", true)]
    [InlineData("up", true)]
    [InlineData("left", true)]
    [InlineData("prev", false)]
    [InlineData("next", false)]
    [InlineData("push", false)]
    [InlineData("hold", false)]
    public void Only_turns_and_the_joystick_repeat(string command, bool turn)
        => Assert.Equal(turn, C680GtcRows.IsTurn(command));

    [Fact]
    public void A_key_that_repeats_while_a_turn_runs_is_the_one_next_turn()
    {
        var turns = new C680GtcRows.KnobTurns();
        Assert.True(turns.Begin("dec"));            // the first key runs
        for (int repeat = 0; repeat < 30; repeat++)
            Assert.False(turns.Begin("dec"));       // thirty repeats while it reads the page: none runs beside it
        Assert.Equal("dec", turns.Next(changed: true));   // one follows
        Assert.Null(turns.Next(changed: true));     // and nothing after it: the thirty were one turn
        Assert.True(turns.Begin("dec"));            // the run ended, so the next key starts a new one
    }

    [Fact]
    public void Letting_the_key_go_stops_the_knob_within_the_turn_in_flight()
    {
        var turns = new C680GtcRows.KnobTurns();
        Assert.True(turns.Begin("dec"));
        Assert.False(turns.Begin("dec"));
        turns.Release();
        Assert.Null(turns.Next(changed: true));
        Assert.True(turns.Begin("inc"));
    }

    [Fact]
    public void A_turn_that_changed_nothing_ends_a_held_run()
    {
        var turns = new C680GtcRows.KnobTurns();
        Assert.True(turns.Begin("dec"));
        Assert.False(turns.Begin("dec"));
        Assert.Null(turns.Next(changed: false));    // the knob is at its stop: the held key turns no further
        Assert.True(turns.Begin("dec"));
    }

    [Fact]
    public void The_last_key_held_is_the_turn_that_follows()
    {
        var turns = new C680GtcRows.KnobTurns();
        Assert.True(turns.Begin("dec"));
        Assert.False(turns.Begin("dec"));
        Assert.False(turns.Begin("inc"));
        Assert.Equal("inc", turns.Next(changed: true));
    }

    [Fact]
    public void An_ended_run_keeps_no_turn()
    {
        var turns = new C680GtcRows.KnobTurns();
        Assert.True(turns.Begin("dec"));
        Assert.False(turns.Begin("dec"));
        turns.End();
        Assert.True(turns.Begin("dec"));
        Assert.Null(turns.Next(changed: true));
    }
}
