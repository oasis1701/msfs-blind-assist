using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>
/// Plan 08, Task 6: how the DATA/STATUS page (FMS_Status) reads to the pilot, from screen models built here with
/// synthetic values (none from a capture), each the screen the reader gives: the texts the page draws
/// after the current tab and inside the five text boxes, composed by <see cref="A350MfdPage.Read"/>. The states: ground
/// (the ACFT STATUS tab), the FMS P/N tab (its first element with its body, and a later one), a factor box selected with
/// nothing typed and with a text typed, FUEL PENALTY the same, and the second pair of boxes.
/// </summary>
public class A350MfdStatusPageTests
{
    private static readonly A350Rgba White = new(1, 1, 1, 1), Green = new(0, 1, 0, 1), Grey = new(0.5f, 0.5f, 0.5f, 1),
        Cyan = new(0, 1, 1, 1), Amber = new(1, 0.6f, 0, 1), Black = new(0, 0, 0, 1);

    private const MfdElementState On = MfdElementState.Shown | MfdElementState.Enabled;

    /// <summary>The page's elements in draw order, with the states the element layer gives them: the switcher, the other
    /// tab, the current tab, the five boxes (a text box is always shown and enabled only while +21 = 1 and +109 = 0: the
    /// factors' boxes #1 to #4 have +109 = 1, so none is enabled; #5, FUEL PENALTY, is), the four keys, the two closed
    /// dialogs.</summary>
    private static MfdScreenElement[] Elements() => new[]
    {
        new MfdScreenElement("other", "WidgetSwitcherUI", 0, 0, 0, 0, On, 0, 0),
        new MfdScreenElement("tab", "WidgetSwitcherTab", 388.5f, 155, 393.5f, 44, On, 0, 0),
        new MfdScreenElement("tab", "WidgetSwitcherTab", 30, 155, 393.5f, 44, On | MfdElementState.Selected, 0, 0),
        new MfdScreenElement("textbox", "BaseUITextBox", 136, 339, 100, 40, MfdElementState.Shown, 0, 0),
        new MfdScreenElement("textbox", "BaseUITextBox", 354, 339, 100, 40, MfdElementState.Shown, 0, 0),
        new MfdScreenElement("textbox", "BaseUITextBox", 659, 295, 100, 40, MfdElementState.Shown, 0, 0),
        new MfdScreenElement("textbox", "BaseUITextBox", 659, 343, 100, 40, MfdElementState.Shown, 0, 0),
        new MfdScreenElement("textbox", "BaseUITextBox", 240, 488, 155, 40, On, 0, 0),
        new MfdScreenElement("button", "BaseUIButton", 522, 423, 123, 38, On, 0, 0),
        new MfdScreenElement("button", "BaseUIButton", 352, 636, 132, 54, On, 0, 0),
        new MfdScreenElement("button", "BaseUIButton", 572, 813, 173, 56, On, 0, 0),
        new MfdScreenElement("button", "BaseUIButton", 25, 904, 128, 40, On, 0, 0),
        new MfdScreenElement("popup", "PopupDialog", 292, 518, 282, 139, On, 0, 0),
        new MfdScreenElement("popup", "PopupDialog", 484, 699, 280, 129, On, 0, 0),
    };

    /// <summary>A ground screen with synthetic values: the -1000's line, the two periods, the three counts and RUNWAYS' 00,
    /// the factors <paramref name="idle"/> and <paramref name="perf"/> (green, not enabled) and the fuel penalty's text.
    /// With <paramref name="typed"/> FUEL PENALTY is being edited with that text typed: the box draws the typed text (cyan,
    /// at x + 7) and not the stored value; the unit stays.</summary>
    private static MfdScreen Ground(string first, string second, string routes, string idle, string perf, bool modify = false,
        A350Rgba? penaltyColour = null, string? typed = null, string idleState = "", A350Rgba? penaltyBackground = null)
    {
        var texts = new List<MfdScreenText>
        {
            new("FMS P/N", 585.25f, 185.5f, White, 1, null),
            new("ACFT STATUS", 226.75f, 185.5f, White, 2, null),
            new("A350-1000 / TRENT XWB-97", 384, 235, Green, 2, null),
            new("NAV DATABASE", 53, 576, White, 2, null),
            new("SJ6192002", 259, 576, Green, 2, null),
            new("ACTIVE", 120, 649, White, 2, null),
            new("SECOND", 608, 649, White, 2, null),
            new(first, 162.5f, 705, Green, 2, null),
            new(second, 668, 705, Green, 2, null),
            new("PILOT STORED ELEMENTS", 53, 792, White, 2, null),
            new("WAYPOINTS", 201, 836, White, 2, null),
            new("01", 215, 838, Green, 2, null),
            new("ROUTES", 401, 836, White, 2, null),
            new(routes, 415, 838, Green, 2, null),
            new("NAVAIDS", 201, 886, White, 2, null),
            new("02", 215, 888, Green, 2, null),
            new("RUNWAYS", 401, 886, White, 2, null),
            new("00", 415, 888, Green, 2, null),
            new("IDLE", 124, 368.5f, White, 3, null),
        };
        // IDLE's box: selected with nothing typed, the value black on cyan at its point; with a text typed ("typed:<text>"),
        // that text cyan at x + 5 and no value.
        if (idleState == "selected") texts.Add(new(idle, 186, 368, Black, 3, Cyan));
        else if (idleState.StartsWith("typed:", StringComparison.Ordinal)) texts.Add(new(idleState[6..], 141, 368, Cyan, 3, null));
        else texts.Add(new(idle, 186, 368, Green, 3, null));
        texts.AddRange(new MfdScreenText[]
        {
            new("PERF", 342, 368.5f, White, 4, null),
            new(perf, 404, 368, Green, 4, null),
        });
        if (modify)
            texts.AddRange(new MfdScreenText[]
            {
                new("IDLE", 647, 324.5f, White, 5, null),
                new(idle, 709, 324, Green, 5, null),
                new("PERF", 647, 372.5f, White, 6, null),
                new(perf, 709, 372, Green, 6, null),
            });
        texts.Add(new("FUEL PENALTY", 228, 517.5f, White, 7, null));
        texts.Add(new("%", 388, 517, Grey, 7, null));
        if (typed is null) texts.Add(new("+000.0 ", 374, 517, penaltyColour ?? Cyan, 7, penaltyBackground));
        else texts.Add(new(typed, 247, 517, Cyan, 7, null));
        texts.AddRange(new MfdScreenText[]
        {
            new("MODIFY  ", 583.5f, 450.5f, White, 8, null),
            new("SWAP  *", 418, 671.5f, White, 9, null),
            new("DELETE ALL *", 658.5f, 849.5f, White, 10, null),
        });
        if (modify) texts.Add(new MfdScreenText("RETURN", 89, 932.5f, White, 11, null));
        return new MfdScreen(1, "FMS_Status", true, texts, Elements());
    }

    private static string[] Spoken(MfdScreen screen) => A350MfdPage.Read(screen).Select(l => l.Spoken).ToArray();

    private static readonly string[] Body =
    {
        "ACFT STATUS tab, selected",
        "FMS P/N tab",
        "A350-1000 / TRENT XWB-97, green",
    };

    private static readonly string[] AfterFactors =
    {
        "MODIFY button",
        "FUEL PENALTY: +000.0 %, cyan",
        "NAV DATABASE: SJ6192002, green",
        "SWAP * button",
        "ACTIVE 12MAR-09APR, SECOND 09APR-07MAY, green",
        "PILOT STORED ELEMENTS, white",
        "WAYPOINTS: 01; ROUTES: 05, green",
        "DELETE ALL * button",
        "NAVAIDS: 02; RUNWAYS: 00, green",
    };

    // Ground, the one declared state: each value on its label's line, the fuel penalty with its unit, the two validity
    // periods on one line under their labels, the four counts as two rows of two.
    [Fact]
    public void The_ground_state_reads_each_value_with_its_label()
    {
        var lines = Spoken(Ground("12MAR-09APR", "09APR-07MAY", "05", "+1.5", "-2.5"));
        Assert.Equal(Body.Concat(new[] { "IDLE: +1.5, green", "PERF: -2.5, green" }).Concat(AfterFactors), lines);
    }

    // The fuel penalty's value read amber (the box's +110) keeps its unit on its line.
    [Fact]
    public void An_amber_fuel_penalty_keeps_its_unit_and_its_label()
    {
        var lines = Spoken(Ground("12MAR-09APR", "09APR-07MAY", "05", "+0.0", "+0.0", penaltyColour: Amber));
        Assert.Contains("FUEL PENALTY: +000.0 %, amber", lines);
    }

    // FUEL PENALTY being edited with a text typed (the box's +96 = 1, its +144 not empty): the typed text reads on the
    // field's line with the unit, and the stored value does not.
    [Fact]
    public void Fuel_penalty_with_a_text_typed_reads_the_typed_text_and_not_the_stored_value()
    {
        var lines = Spoken(Ground("12MAR-09APR", "09APR-07MAY", "05", "+1.5", "-2.5", typed: "AB1"));
        Assert.Contains("FUEL PENALTY: AB1 %, cyan", lines);
        Assert.DoesNotContain(lines, l => l.Contains("+000.0", StringComparison.Ordinal));
    }

    // FUEL PENALTY selected for entry with nothing typed (+96 = 1, +144 empty): the stored value stays, black with no
    // background (its unit is right of the value), so the line reads black, as the engine's does on such a box.
    [Fact]
    public void Fuel_penalty_selected_with_nothing_typed_reads_its_value_black()
    {
        var lines = Spoken(Ground("12MAR-09APR", "09APR-07MAY", "05", "+1.5", "-2.5", penaltyColour: Black));
        Assert.Contains("FUEL PENALTY: +000.0 %, black", lines);
    }

    // IDLE selected with nothing typed (the factor's box, no unit): the value black on cyan, read as the cyan selection.
    [Fact]
    public void Idle_selected_with_nothing_typed_reads_its_value_on_the_selection()
    {
        var lines = Spoken(Ground("12MAR-09APR", "09APR-07MAY", "05", "+0.0", "+0.0", idleState: "selected"));
        Assert.Equal(Body.Concat(new[] { "IDLE: +0.0, cyan", "PERF: +0.0, green" }).Concat(AfterFactors), lines);
    }

    // IDLE with a text typed: the typed text, cyan, on IDLE's line; the stored value is not read.
    [Fact]
    public void Idle_with_a_text_typed_reads_the_typed_text()
    {
        var lines = Spoken(Ground("12MAR-09APR", "09APR-07MAY", "05", "+0.0", "+0.0", idleState: "typed:+1.5"));
        Assert.Equal(Body.Concat(new[] { "IDLE: +1.5, cyan", "PERF: +0.0, green" }).Concat(AfterFactors), lines);
    }

    /// <summary>The FMS P/N tab current, as the reader gives it: the switcher, ACFT STATUS (the other tab), FMS P/N (the
    /// current tab) with its counter and, on its first element, the three module lines with their part numbers; its
    /// contents: the ELEMENT drop-down with its label and entry, the two arrows (no text), the PRINT / ALL P/N key; the two
    /// closed dialogs.</summary>
    private static MfdScreen FmsPn(string counter, string entry, bool body)
    {
        var texts = new List<MfdScreenText>
        {
            new("ACFT STATUS", 226.75f, 185.5f, White, 1, null),
            new("FMS P/N", 585.25f, 185.5f, White, 2, null),
            new(counter, 648, 325, White, 2, null),
        };
        if (body)
            texts.AddRange(new MfdScreenText[]
            {
                new("FMC-A", 158, 460, White, 2, null), new("PN0000000000001", 203, 463, Green, 2, null),
                new("FMC-B", 158, 563, White, 2, null), new("PN0000000000002", 203, 566, Green, 2, null),
                new("FMC-C", 158, 648, White, 2, null), new("PN0000000000003", 203, 651, Green, 2, null),
            });
        texts.AddRange(new MfdScreenText[]
        {
            new("ELEMENT", 169, 325.5f, White, 3, null),
            new(entry, 184, 327, Cyan, 3, null),
            new("PRINT", 701, 859.75f, White, 6, null),
            new("ALL P/N", 701, 885.5f, White, 6, null),
        });
        return new MfdScreen(0, "FMS_Status", true, texts, new[]
        {
            new MfdScreenElement("other", "WidgetSwitcherUI", 0, 0, 0, 0, On, 0, 0),
            new MfdScreenElement("tab", "WidgetSwitcherTab", 30, 155, 393.5f, 44, On, 0, 0),
            new MfdScreenElement("tab", "WidgetSwitcherTab", 388.5f, 155, 393.5f, 44, On | MfdElementState.Selected, 0, 0),
            new MfdScreenElement("menu", "MainHeaderDropdownMenu", 178, 296, 406, 40, On, 0, 0),
            new MfdScreenElement("button", "BaseTexturedButton", 602, 345, 63, 58, On, 0, 0),
            new MfdScreenElement("button", "BaseTexturedButton", 669, 345, 63, 58, On, 0, 0),
            new MfdScreenElement("button", "DualTextButton", 632, 834, 138, 57, On, 0, 0),
            new MfdScreenElement("popup", "PopupDialog", 292, 518, 282, 139, On, 0, 0),
            new MfdScreenElement("popup", "PopupDialog", 484, 699, 280, 129, On, 0, 0),
        });
    }

    // The FMS P/N tab on its first element: the counter, the drop-down with its label, the three module lines each with
    // its part number on one line, the PRINT key.
    [Fact]
    public void The_fms_pn_tab_reads_its_counter_its_element_and_the_part_numbers()
    {
        var lines = Spoken(FmsPn("1/6", "FMS SOFTWARE", body: true));
        Assert.Equal(new[]
        {
            "ACFT STATUS tab", "FMS P/N tab, selected", "ELEMENT: FMS SOFTWARE menu, cyan", "ELEMENT: 1/6, white",
            "FMC-A: PN0000000000001, green", "FMC-B: PN0000000000002, green", "FMC-C: PN0000000000003, green",
            "PRINT ALL P/N button",
        }, lines);
    }

    // A later element: the counter and the drop-down; no part number (the display shows none).
    [Fact]
    public void The_fms_pn_tab_on_a_later_element_reads_its_counter_and_no_part_number()
    {
        var lines = Spoken(FmsPn("3/6", "PERF DATABASE", body: false));
        // The counter reads with ELEMENT, the label on its row (plan v2-03: no value ships without its label).
        Assert.Equal(new[] { "ACFT STATUS tab", "FMS P/N tab, selected", "ELEMENT: PERF DATABASE menu, cyan", "ELEMENT: 3/6, white", "PRINT ALL P/N button" },
            lines);
    }

    // The MODIFY state (from the poke alone): the second pair of boxes repeats IDLE and PERF with the same values, so the
    // pilot hears each label twice with nothing telling the two fields apart. A finding for the composition, pinned as is.
    [Fact]
    public void The_modify_state_reads_the_second_pair_of_boxes_under_the_same_labels()
    {
        var lines = Spoken(Ground("12MAR-09APR", "09APR-07MAY", "05", "+1.5", "-2.5", modify: true));
        Assert.Equal(Body.Concat(new[] { "IDLE: +1.5, green", "IDLE: +1.5, green", "PERF: -2.5, green", "PERF: -2.5, green" })
            .Concat(AfterFactors).Append("RETURN button"), lines);
    }
}
