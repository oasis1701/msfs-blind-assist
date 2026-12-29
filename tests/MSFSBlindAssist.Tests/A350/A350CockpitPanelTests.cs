using MSFSBlindAssist.Aircraft.A350;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>The Cockpit section (iniBuilds' MISC area): the cockpit door and hatches, sun shades, oxygen masks,
/// sidesticks and tillers, seats, tables, tablets, the printer and the pen, with positions named by what they do. One panel
/// per cockpit panel, both pilots' rows on it ([A350-44], the owner, 2026-12-21); only the oxygen masks are split by seat.</summary>
public class A350CockpitPanelTests
{
    private static readonly A350Placement Placement = A350PanelLayout.Place(A350ControlMap.Load());
    private const A350RowAction Set = A350RowAction.Set;
    private const A350RowAction Press = A350RowAction.Press;

    private static IEnumerable<(string Name, A350RowAction Action, string Positions)> Rows(string panel) =>
        Placement.RowsByPanel[panel].Select(r => (r.Name, r.Action,
            string.Join(", ", r.Positions.OrderBy(p => p.Key).Select(p =>
                $"{p.Key.ToString(System.Globalization.CultureInfo.InvariantCulture)}={p.Value}"))));

    // The seats, tables and footrests (A350_Interior_SST's clickspots, so not in the map), live 2026-10-30: a seat switch rests at 1;
    // BKFWD 2 moves the seat forward, 0 back; UPDOWN 0 up, 2 down; each ANIMATION is the seat's place, 0 to 100.
    [Fact]
    public void The_seats_are_nudges_and_levers()
    {
        Assert.Equal(new[]
        {
            ("Captain seat forward (nudge)", Press, ""), ("Captain seat back (nudge)", Press, ""), ("Captain seat up (nudge)", Press, ""),
            ("Captain seat down (nudge)", Press, ""), ("Captain shoulder harness", Set, "0=Free, 1=Locked"),
            ("Captain left armrest", Set, "0=Stowed, 1=Deployed"), ("Captain right armrest", Set, "0=Stowed, 1=Deployed"),
        }, Rows("Captain Seat"));
        Assert.Equal(new[] { ("Jumpseat", Set, "0=Stowed, 1=Deployed"), ("Observer left armrest", Set, "0=Stowed, 1=Deployed") }, Rows("Observer Seat"));
        var steps = A350Levers.PressStepsFor(Placement.RowsByPanel["First Officer Seat"].Single(r => r.Name == "First officer seat down (nudge)").Control!);
        Assert.Equal("2 (>L:INI_SEAT_FO_UPDOWN_SWITCH)", ((A350CalcStep)steps![0]).Rpn);
        Assert.Equal("1 (>L:INI_SEAT_FO_UPDOWN_SWITCH)", ((A350CalcStep)steps[2]).Rpn);
    }

    [Fact]
    public void The_tables_are_the_sliding_table_keyboard_cover_and_footrest()
    {
        // Both pilots' on the one "Tables" panel, the captain's three first ([A350-44]).
        Assert.Equal(new[]
        {
            ("Captain sliding table", Set, "0=Stowed, 1=Deployed"), ("Captain keyboard cover", Set, "0=Closed, 1=Open"), ("Captain footrest", Set, "0=Stowed, 1=Deployed"),
            ("First officer sliding table", Set, "0=Stowed, 1=Deployed"), ("First officer keyboard cover", Set, "0=Closed, 1=Open"),
            ("First officer footrest", Set, "0=Stowed, 1=Deployed"),
        }, Rows("Tables"));
        var table = Placement.RowsByPanel["Tables"].Single(r => r.Name == "First officer sliding table").Control!;
        Assert.Equal("L:INI_FO_TRAY_COVER_TGT", table.StateVar);
        // Stowing the table closes its cover too, as its own click does.
        Assert.Equal("0 (>L:INI_FO_TRAY_COVER_TGT) 0 (>L:INI_FO_TRAY)", A350Levers.WriteFor(table, 0));
        Assert.Equal("1 (>L:INI_FO_TRAY_COVER_TGT)", A350Levers.WriteFor(table, 1));
    }

    [Fact]
    public void The_seats_place_is_a_status_line()
    {
        var line = A350StatusLines.All.Single(l => l.Key == "A350_STAT_SEAT_CPT_FORE_AFT");
        Assert.Equal("INI_SEAT_CPT_BKFWD_ANIMATION", line.Var);
        Assert.Equal("68 percent", line.Format(68.2));
        Assert.Contains(A350StatusLines.All, l => l.Key == "A350_STAT_SEAT_FO_HEIGHT" && l.Var == "INI_SEAT_FO_UPDOWN_ANIMATION");
    }

    [Fact]
    public void The_cockpit_panels()
    {
        // [A350-44] (the owner, 2026-12-21): the panels as the First Officer's flows first touch them (the door, the sun shades, the
        // masks), then those no flow touches; one panel per cockpit panel, so no panel a side but each pilot's own mask and seat
        // (until then each side's rows had a panel of their own, owner 2026-10-27). The HUD units went to the glareshield's "HUD"
        // panel, the dome light override to the pedestal's "Cockpit Lighting"; "Misc" is "Printer and Pen".
        Assert.Equal(new[]
        {
            "Doors and Hatches", "Sun Shades", "Captain Oxygen Mask", "First Officer Oxygen Mask", "Observer Oxygen Masks",
            "Sidesticks and Tillers", "Captain Seat", "First Officer Seat", "Observer Seat", "Tables", "EFB", "Printer and Pen",
        }, Placement.Structure["Cockpit"]);
    }

    [Fact]
    public void The_tablets_are_shown_or_hidden_and_charged_by_their_cable()
    {
        // 2.0.0: the event sets INI_EFB_HIDE_CLICKSPOT_<side> (0 shown, 1 hidden) and INI_INT_USB_<side> (0 disconnected).
        // Both tablets on the one "EFB" panel, the captain's two rows first ([A350-44]).
        Assert.Equal(new[]
        {
            ("Captain EFB visibility", Set, "0=Shown, 1=Hidden"),
            ("Captain EFB charging cable", Set, "0=Disconnected, 1=Connected"),
            ("First officer EFB visibility", Set, "0=Shown, 1=Hidden"),
            ("First officer EFB charging cable", Set, "0=Disconnected, 1=Connected"),
        }, Rows("EFB"));
    }

    [Fact]
    public void Doors_and_hatches()
    {
        // Locking closes the door (its set code); the outer handle moves the same door, so it is not a second row.
        Assert.Equal(new[]
        {
            ("Cockpit door lock", Set, "0=Unlocked, 1=Locked"),
            ("Cockpit door", Set, "0=Closed, 1=Open"),
            ("Avionics bay hatch", Set, "0=Closed, 1=Open"),
        }, Rows("Doors and Hatches"));
    }

    [Fact]
    public void Sun_shades()
    {
        // One "Sun Shades" panel ([A350-44]): the center shade both share first, then the captain's three, then the first
        // officer's. Each pilot's main shade is a slider (no position words), the others stow and deploy.
        Assert.Equal(new[]
        {
            ("Center sun shade", Set, "0=Stowed, 1=Deployed"),
            ("Captain sun shade", Set, ""),
            ("Captain side sun shade", Set, "0=Stowed, 1=Deployed"),
            ("Captain rear sun shade", Set, "0=Stowed, 1=Deployed"),
            ("First officer sun shade", Set, ""),
            ("First officer side sun shade", Set, "0=Stowed, 1=Deployed"),
            ("First officer rear sun shade", Set, "0=Stowed, 1=Deployed"),
        }, Rows("Sun Shades"));
    }

    // The one panel still split by seat ([A350-44]): each mask is worked from its own seat.
    [Theory]
    [InlineData("Captain Oxygen Mask", "Captain")]
    [InlineData("First Officer Oxygen Mask", "First officer")]
    [InlineData("Observer Oxygen Masks", "Third occupant")]
    [InlineData("Observer Oxygen Masks", "Fourth occupant")]
    public void Oxygen_masks_by_seat(string panel, string seat)
    {
        var rows = Rows(panel).ToList();
        // 1.2.8: the emergency pressure selector turns (NORMAL, EMERGENCY) and its push is a press to test.
        Assert.Equal(new[]
        {
            ($"{seat} oxygen mask stowage", Set, "0=Closed, 1=Open"),   // its tooltip names the click
            ($"{seat} oxygen mask test", Press, ""),
            ($"{seat} oxygen emergency pressure test", Press, ""),
            ($"{seat} oxygen emergency pressure", Set, "0=Normal, 1=Emergency"),
        }, rows.Where(r => r.Name.StartsWith(seat + " ", StringComparison.Ordinal)));
        // The N/100% selector has no row ([A350-45], the owner, 2026-12-21): nothing in the sim reads what it writes.
        Assert.DoesNotContain(rows, r => r.Name.Contains("N/100%", StringComparison.Ordinal));
        Assert.Equal(panel == "Observer Oxygen Masks" ? 8 : 4, rows.Count);   // the two observers' masks share the panel
    }

    [Theory]
    [InlineData("Captain")]
    [InlineData("First officer")]
    public void Hud_units_are_the_hud_options(string side)
    {
        // The handle deploys the combiner: named so, not "Captain HUD", the glareshield's HUD key panel (review 2026-10-29).
        // The units stand with their side's keys on the glareshield's one "HUD" panel ([A350-44]; the Cockpit section's
        // "HUD Unit" panels until 2026-12-21): A350GlareshieldPanelTests pins the whole panel.
        Assert.Equal(new[]
        {
            ($"{side} HUD cover", Set, "0=Off, 1=On"),
            ($"{side} HUD combiner", Set, "0=Stowed, 1=Deployed"),
            ($"{side} HUD visor", Set, "0=Shown, 1=Hidden"),   // 2.0.0: INI_HUD_VISOR_<side>_HIDDEN
        }, Rows("HUD").Where(r => r.Name.StartsWith(side + " ", StringComparison.Ordinal)).TakeLast(3));
        Assert.DoesNotContain(Placement.Structure["Cockpit"], p => p.Contains("HUD", StringComparison.Ordinal));
        Assert.Equal("INI_IS_HUD", A350Options.For("AIRLINER_HUD_HANDLE_LEFT")!.Var);
    }

    [Fact]
    public void Sidesticks_and_tillers()
    {
        // Both tillers' disconnects flip one variable (INI_TILLER_DISC). One panel, the captain's two rows first ([A350-44]).
        Assert.Equal(new[]
        {
            ("Captain sidestick takeover", Press, ""),
            ("Captain tiller", Set, "0=Connected, 1=Disconnected"),
            ("First officer sidestick takeover", Press, ""),
            ("First officer tiller", Set, "0=Connected, 1=Disconnected"),
        }, Rows("Sidesticks and Tillers"));
    }

    [Fact]
    public void Printer_and_pen()
    {
        // The eight clickspots on the torn paper all hide it (INI_PRINTER_SIDE_PAPER_VIS 0): one row. The pedestal's printer key
        // (the paper's tear off) stands with them ([A350-44]; "Misc" until 2026-12-21, which also held the dome light override,
        // now on the pedestal's "Cockpit Lighting").
        Assert.Equal(new[]
        {
            ("Printer paper tear off", Press, ""),
            ("Torn paper put away", Press, ""),
            ("Pen", Set, "0=Off, 1=On"),
        }, Rows("Printer and Pen"));
    }
}
