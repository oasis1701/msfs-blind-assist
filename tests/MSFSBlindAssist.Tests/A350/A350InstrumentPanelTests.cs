using MSFSBlindAssist.Aircraft.A350;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>
/// Each instrument-panel subpanel's rows as live-tested on the A350-900 (2026-10-26, through MSFSBA's
/// own path): names, what a row does, and the positions it offers.
/// </summary>
public class A350InstrumentPanelTests
{
    private static readonly A350Placement Placement = A350PanelLayout.Place(A350ControlMap.Load());

    private static IEnumerable<(string Name, A350RowAction Action, string Positions)> Rows(string panel) =>
        Placement.RowsByPanel[panel].Select(r => (r.Name, r.Action,
            string.Join(", ", r.Positions.OrderBy(p => p.Key).Select(p => $"{p.Key}={p.Value}"))));

    private static IEnumerable<string> Lights(string panel) =>
        A350PanelLamps.Resolve(A350ControlMap.Load(), Placement, new[] { "Instrument" }).Where(l => l.Panel == panel).Select(l => l.Name);

    private const string OffOn = "0=Off, 1=On";

    /// <summary>The gear lever refuses UP on the ground (the aircraft's own interlock: "L/G lever did not move"); anti-skid
    /// off and on; the brake fans run (INI_Brake_Fans_ANIM turns). Named as the A380's Gear panel names them.</summary>
    [Fact]
    public void Gear()
    {
        Assert.Equal(new[]
        {
            ("Gear lever", A350RowAction.Set, "0=Up, 1=Down"),
            ("Anti-skid", A350RowAction.Set, OffOn),
            ("Brake fans", A350RowAction.Set, OffOn),
        }, Rows("Gear"));
        Assert.Equal(new[] { "Brakes hot light", "Gear lever red arrow light" }, Lights("Gear"));
    }

    /// <summary>A/BRK arms (INI_AUTOBRAKE_ARMED, level 4 = RTO on the ground) and disarms, its light following. The
    /// runway condition is an index the aircraft keeps to itself (0 DRY to 5 ICE), changed only while the
    /// knob's menu is open (pull; 2.0.0 draws it on the E/WD); a click up moves toward DRY and stops there, a click down
    /// toward ICE. The knob's three rows stand as the knob is worked (the owner, 2026-12-20): pull, the condition, push.
    /// The condition row's positions are the six codes a pick can carry; what its combo holds comes from the menu at run
    /// time (<see cref="A350RunwayConditionKnob"/>): nothing while the menu is closed, and never a "Not known" item.</summary>
    [Fact]
    public void Autobrake()
    {
        Assert.Equal(new[]
        {
            ("Runway condition knob pull", A350RowAction.Press, ""),
            ("Runway condition", A350RowAction.Custom,
                "1=1, ice, poor, 2=2, standing water or slush, medium to poor, 3=3, snow or slippery when wet, medium, "
                + "4=4, compacted snow, good to medium, 5=5, wet, good, 6=6, dry"),
            ("Runway condition knob push", A350RowAction.Press, ""),
            ("Runway condition or braking action", A350RowAction.Set, "0=Runway condition, 1=Braking action"),
            ("A/BRK", A350RowAction.Press, ""),
        }, Rows("Autobrake"));
        Assert.Equal(new[] { "A/BRK light" }, Lights("Autobrake"));
    }

    // The three rows are the knob's own controls, under the keys the knob's code names them by.
    [Fact]
    public void The_runway_condition_knobs_rows_are_the_knobs_own_controls()
    {
        var rows = Placement.RowsByPanel["Autobrake"].ToDictionary(r => r.Key);
        Assert.Equal("AIRLINER_LDG_RWY_COND_BRK_ACTION_SELECTOR_PULL", rows[A350RunwayCondition.PullKey].Control!.Id);
        Assert.Equal("AIRLINER_LDG_RWY_COND_BRK_ACTION_SELECTOR", rows[A350RunwayCondition.Key].Control!.Id);
        Assert.Equal("AIRLINER_LDG_RWY_COND_BRK_ACTION_SELECTOR_PUSH", rows[A350RunwayCondition.PushKey].Control!.Id);
    }

    // The combo's items are the menu's rows in the menu's order, DRY at the top: an arrow down is a click toward ICE.
    [Fact]
    public void The_runway_conditions_items_stand_as_the_menu_lists_them()
    {
        Assert.Equal(new double[] { 6, 5, 4, 3, 2, 1 }, A350RunwayCondition.MenuItems.Select(i => i.Key));
        Assert.Equal("6, dry", A350RunwayCondition.MenuItems[0].Value);
        Assert.Equal("1, ice, poor", A350RunwayCondition.MenuItems[^1].Value);
        Assert.Empty(A350RunwayCondition.NoItems);
    }

    /// <summary>The ISIS, the standby flight display (INI_ISIS1_POWERED; the manual's cockpit layout item 22): each key is
    /// a hold (its set code acts only on 2) and the ISIS consumes each command; what it then shows is the ISIS gauge's own
    /// (the emulated draw answers sim variables with defaults, so it is read with the display reader). Its baro is the
    /// sim's KOHLSMAN SETTING MB:3: a typed QNH. Named by the unit, not by a side: it is no captain's instrument.</summary>
    [Fact]
    public void Isis()
    {
        Assert.Equal(new[]
        {
            ("ISIS STD/CHANGE", A350RowAction.Press, ""), ("ISIS LS/DIR TO", A350RowAction.Press, ""),
            ("ISIS menu", A350RowAction.Press, ""), ("ISIS minus", A350RowAction.Press, ""),
            ("ISIS mode", A350RowAction.Press, ""), ("ISIS plus", A350RowAction.Press, ""),
            // Not "QNH": the EFIS's "QNH (in Capt unit)" reads the same in a flat list (gap 84).
            ("ISIS QNH", A350RowAction.Typed, ""),
            // The same knob's steps, which work its menu ([A350-62]).
            ("ISIS set/sel knob increase", A350RowAction.Increase, ""), ("ISIS set/sel knob decrease", A350RowAction.Decrease, ""),
        }, Rows("ISIS"));
        Assert.Null(A350Options.For("AIRLINER_ISIS_MENU_1"));
    }

    /// <summary>The second ISIS unit is the standby navigation display (INI_ISIS2_POWERED; item 25 of the manual's cockpit
    /// layout), fitted or not by 1.2.8's OIS EQUIPMENT option STANDBY NAV DISPLAY and by the livery on 2.0.0, which iniBuilds'
    /// variable calls the first officer's ISIS (INI_OPTION_FO_ISIS): the A350 runs one ISIS unit as the SFD and the other as the SND. Its own panel, its keys by
    /// their unit.</summary>
    [Fact]
    public void Standby_navigation_display()
    {
        Assert.Equal(new[]
        {
            ("SND STD/CHANGE", A350RowAction.Press, ""), ("SND LS/DIR TO", A350RowAction.Press, ""),
            ("SND menu", A350RowAction.Press, ""), ("SND minus", A350RowAction.Press, ""),
            ("SND mode", A350RowAction.Press, ""), ("SND plus", A350RowAction.Press, ""),
            ("SND set/sel knob increase", A350RowAction.Increase, ""),
            ("SND set/sel knob decrease", A350RowAction.Decrease, ""),
        }, Rows("SND"));
        var option = A350Options.For("AIRLINER_ISIS_MENU_2")!;
        Assert.Equal(("INI_OPTION_FO_ISIS", "Standby navigation display"), (option.Var, option.Name));
        Assert.Equal(A350Options.StandbyNavigationDisplayNotFitted, option.NotFitted);
    }

    /// <summary>Every position of both selectors.</summary>
    [Fact]
    public void Source_switching()
    {
        Assert.Equal(new[]
        {
            ("FMS source", A350RowAction.Set, "0=Both on 2, 1=Norm, 2=Both on 1"),
            ("Air data source", A350RowAction.Set, "0=Captain on backup, 1=Auto, 2=First officer on backup"),
        }, Rows("Source Switching"));
    }

    /// <summary>Each display unit's power key, named by the unit its own code powers (2.0.0: INI_DU_OUTER_L_PWR,
    /// INI_DU_INNER_L_PWR, INI_DU_CENTER_LOWER_PWR, INI_DU_CENTER_UPPER_PWR, INI_DU_INNER_R_PWR, INI_DU_OUTER_R_PWR). All six
    /// on the one "Display Power" panel ([A350-44], the owner, 2026-12-21; each side's two had a panel of their own from
    /// 2026-10-27 until then): the center's two both pilots share, then the captain's, then the first officer's. Each is a
    /// momentary key in 2.0.0 (a press writes 1; the unit's own state is a variable the key does not carry), so each row presses.</summary>
    [Fact]
    public void Display_power()
    {
        Assert.Equal(new[]
        {
            ("Center lower display", A350RowAction.Press, ""), ("Center upper display", A350RowAction.Press, ""),
            ("Captain outer display", A350RowAction.Press, ""), ("Captain inner display", A350RowAction.Press, ""),
            ("First officer outer display", A350RowAction.Press, ""), ("First officer inner display", A350RowAction.Press, ""),
        }, Rows("Display Power"));
    }

    /// <summary>The pedal light and every knob; OIS VIEW OFFSIDE shows the other side's OIS, one side at a time (the other
    /// side's button reads INOP). The OIS switch, which springs back to NEUTRAL and which only the cockpit sound reads, has no
    /// row ([A350-45], the owner, 2026-12-21). A side panel is one pilot's own cockpit panel, so each keeps its own app panel
    /// ([A350-44]).</summary>
    [Theory]
    [InlineData("Captain Side Panel", "Captain")]
    [InlineData("First Officer Side Panel", "First officer")]
    public void Side_panels(string panel, string side)
    {
        // Each side's name carries its side, as the glareshield's twins do: Ctrl+M lists both sides in one list.
        Assert.Equal(new[]
        {
            ($"{side} pedal light", A350RowAction.Set, OffOn),
            ($"{side} OIS view offside", A350RowAction.Press, ""),
            ($"{side} console light", A350RowAction.Set, ""),
            ($"{side} map light", A350RowAction.Set, ""),
        }, Rows(panel));
        Assert.Equal(new[] { $"{side} OIS view offside INOP light", $"{side} OIS view offside on light" }, Lights(panel));
    }

    /// <summary>The two Individual Panels (each pilot's lateral vent and defog, foot vent and heater) are gone: none of their
    /// six controls has a row ([A350-45], the owner, 2026-12-21: nothing in the sim follows them), and a panel with no row is
    /// no panel. <c>A350PanelLayoutTests</c> pins every control without a row and the instrument panel's order.</summary>
    [Fact]
    public void The_individual_panels_are_gone()
    {
        Assert.DoesNotContain(Placement.Structure["Instrument"], p => p.Contains("Individual", StringComparison.Ordinal));
        Assert.DoesNotContain(Placement.RowsByPanel.Keys, p => p.Contains("Individual Panel", StringComparison.Ordinal));
        var vents = A350ControlMap.Load().Controls.Where(c => c.Id.StartsWith("AIRLINER_INDIV_", StringComparison.Ordinal)).ToList();
        Assert.Equal(6, vents.Count);
        Assert.All(vents, c => Assert.False(A350PanelLayout.IsPlaced(c), c.Id));
        Assert.DoesNotContain(Placement.RowsByPanel.Values.SelectMany(r => r), r => r.Control?.Id.StartsWith("AIRLINER_INDIV_", StringComparison.Ordinal) == true);
    }
}
