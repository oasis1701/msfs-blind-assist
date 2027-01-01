using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>
/// Plan 08, Task 5: the lines the INIT page (FMS_Init) composes to, from a screen model built here with synthetic values
/// (none from a capture): the texts the reader gives inside and beside the page's eleven text boxes and at
/// its MODE drop-down, composed by <see cref="A350MfdPage.Read"/> (the lines the gate compares, colors included; the pilot
/// hears them through <see cref="A350MfdPage.Shown"/>, which these tests do not pin). The states: ground (a plan entered), an empty plan, an
/// entered value drawn big, a temporary plan (the title's TMPY, the ALTN and ALTN RTE boxes hidden), an alternate entered,
/// and a field being edited (a text typed in FLT NBR and in CRZ FL; selected with nothing typed, on a box with no unit and on
/// a box whose unit is right of the value).
/// </summary>
public class A350MfdInitPageTests
{
    private static readonly A350Rgba White = new(1, 1, 1, 1), Grey = new(0.5f, 0.5f, 0.5f, 1), Cyan = new(0, 1, 1, 1),
        Amber = new(1, 0.6f, 0, 1), Black = new(0, 0, 0, 1), TitleFill = new(0.702f, 0.765f, 0.769f, 1),
        TmpyFill = new(0.937f, 0.863f, 0.337f, 1);

    private const MfdElementState On = MfdElementState.Shown | MfdElementState.Enabled;

    /// <summary>The page's 25 elements in draw order (the page's element list), with the states the element layer gives
    /// them: every key and the drop-down shown and enabled, every text box shown and enabled (+21 = 1, +109 = 0).</summary>
    private static MfdScreenElement[] Elements() => new[]
    {
        new MfdScreenElement("button", "DualTextButton", 609, 151, 172, 56, On, 0, 0),
        new MfdScreenElement("button", "DualTextButton", 609, 510, 172, 56, On, 0, 0),
        new MfdScreenElement("button", "DualTextButton", 609, 870, 172, 56, On, 0, 0),
        new MfdScreenElement("button", "BaseUIButton", 391, 289, 199, 40, On, 0, 0),
        new MfdScreenElement("button", "BaseUIButton", 391, 338, 199, 40, On, 0, 0),
        new MfdScreenElement("button", "BaseUIButton", 391, 570, 98, 38, On, 0, 0),
        new MfdScreenElement("button", "BaseUIButton", 165, 665, 154, 41, On, 0, 0),
        new MfdScreenElement("button", "BaseUIButton", 165, 721, 154, 41, On, 0, 0),
        new MfdScreenElement("button", "BaseUIButton", 165, 777, 154, 41, On, 0, 0),
        new MfdScreenElement("button", "BaseUIButton", 165, 834, 154, 41, On, 0, 0),
        new MfdScreenElement("button", "BaseUIButton", 165, 889, 154, 41, On, 0, 0),
        new MfdScreenElement("button", "BaseUIButton", 391, 721, 198, 41, On, 0, 0),
        new MfdScreenElement("textbox", "BaseUITextBox", 168, 161, 217, 40, On, 0, 0),
        new MfdScreenElement("button", "BaseUIButton", 391, 160, 199, 40, On, 0, 0),
        new MfdScreenElement("textbox", "BaseUITextBox", 168, 227, 97, 40, On, 0, 0),
        new MfdScreenElement("textbox", "BaseUITextBox", 313, 227, 97, 40, On, 0, 0),
        new MfdScreenElement("textbox", "BaseUITextBox", 491, 227, 97, 40, On, 0, 0),
        new MfdScreenElement("textbox", "BaseUITextBox", 168, 289, 217, 40, On, 0, 0),
        new MfdScreenElement("textbox", "BaseUITextBox", 168, 338, 217, 40, On, 0, 0),
        new MfdScreenElement("textbox", "BaseUITextBox", 166, 410, 120, 40, On, 0, 0),
        new MfdScreenElement("textbox", "BaseUITextBox", 166, 570, 120, 40, On, 0, 0),
        new MfdScreenElement("textbox", "BaseUITextBox", 517, 410, 116, 40, On, 0, 0),
        new MfdScreenElement("textbox", "BaseUITextBox", 517, 463, 146, 40, On, 0, 0),
        new MfdScreenElement("textbox", "BaseUITextBox", 166, 518, 79, 40, On, 0, 0),
        new MfdScreenElement("menu", "MainHeaderDropdownMenu", 167, 464, 194, 41, On, 0, 0),
    };

    /// <summary>One field's texts after its label: (words, x, y, color), each owned by the box.</summary>
    private sealed record Field(params (string Words, float X, float Y, A350Rgba Colour)[] Texts);

    /// <summary>A screen of the page: the keys' own texts (white, CPNY F-PLN REQUEST and the menu's item as the plan
    /// makes them), each box's label and then its unit and value as <paramref name="fields"/> give them (box order: FLT NBR,
    /// FROM, TO, ALTN, CPNY RTE, ALTN RTE, CRZ FL, TRIP WIND, CRZ TEMP, TROPO, CI), MODE before the menu's item, then the
    /// title (with TMPY while <paramref name="tmpy"/>). In a temporary plan the ALTN and ALTN RTE boxes and the ALTN RTE SEL
    /// key are hidden (their +21 = 0): none of their texts is given. A black field text is a value selected with nothing
    /// typed, on a cyan background but on CRZ TEMP and TROPO (their unit right of the value), as the reader gives it.</summary>
    private static MfdScreen Screen(bool plan, Field[] fields, bool tmpy = false)
    {
        var keyColour = plan ? Grey : White;
        var texts = new List<MfdScreenText>
        {
            new("CPNY F-PLN", 695, 176.25f, keyColour, 0, null),
            new("REQUEST", 695, 202, keyColour, 0, null),
            new("CPNY WIND", 695, 535.25f, plan ? White : Grey, 1, null),
            new("REQUEST", 695, 561, plan ? White : Grey, 1, null),
            new("CPNY T.O", 695, 895.25f, White, 2, null),
            new("REQUEST", 695, 921, White, 2, null),
            new("RTE SEL", 490.5f, 317.5f, White, 3, null),
        };
        if (!tmpy) texts.Add(new("ALTN RTE SEL", 490.5f, 366.5f, White, 4, null));
        texts.AddRange(new MfdScreenText[]
        {
            new("WIND", 440, 597.5f, White, 5, null),
            new("IRS", 242, 694, White, 6, null),
            new("DEPARTURE", 242, 750, plan ? White : Grey, 7, null),
            new("NAVAIDS", 242, 806, White, 8, null),
            new("FUEL&LOAD", 242, 863, White, 9, null),
            new("T.O. PERF", 242, 918, White, 10, null),
            new("RTE SUMMARY", 490, 750, White, 11, null),
        });
        var labels = new (int Owner, string Label, float X, float Y)[]
        {
            (12, "FLT NBR", 156, 190.5f), (14, "FROM", 156, 256.5f), (15, "TO", 301, 256.5f), (16, "ALTN", 479, 256.5f),
            (17, "CPNY RTE", 156, 318.5f), (18, "ALTN RTE", 156, 367.5f), (19, "CRZ FL", 154, 439.5f), (20, "TRIP WIND", 154, 599.5f),
            (21, "CRZ TEMP", 505, 439.5f), (22, "TROPO", 505, 492.5f), (23, "CI", 154, 547.5f),
        };
        for (int i = 0; i < labels.Length; i++)
        {
            var (owner, label, x, y) = labels[i];
            if (tmpy && owner is 16 or 18) continue;
            texts.Add(new(label, x, y, White, owner, null));
            foreach (var t in fields[i].Texts)
                texts.Add(new(t.Words, t.X, t.Y, t.Colour, owner, t.Colour == Black && owner is not (21 or 22) ? Cyan : null));
            if (owner == 12) texts.Add(new("ACFT STATUS", 490.5f, 188.5f, White, 13, null));
        }
        texts.Add(new("MODE", 158, 494, White, 24, null));
        texts.Add(new("ECON", 252.5f, 495.5f, plan ? Cyan : Grey, 24, null));
        texts.Add(new("ACTIVE/INIT", 34, 137, Black, 24, TitleFill));
        if (tmpy) texts.Add(new("TMPY", 701, 137, Black, 24, TmpyFill));
        return new MfdScreen(0, "FMS_Init", true, texts, Elements());
    }

    private static Field F(params (string, float, float, A350Rgba)[] t) => new(t);

    /// <summary>A plan entered, every value cyan, with synthetic values. <paramref name="altn"/> and
    /// <paramref name="altnRte"/>: what ALTN and ALTN RTE draw (null: ALTN draws nothing, as the reader gives it).</summary>
    private static Field[] Entered(string? altn = "NONE", string altnRte = "NONE", Field? fltNbr = null, Field? crzFl = null,
        Field? cpny = null, Field? crzTemp = null, Field? tropo = null) => new[]
    {
        fltNbr ?? F(("XYZ789", 276, 194.5f, Cyan)),
        F(("LIRF", 216, 260.5f, Cyan)),
        F(("LEMD", 361, 260.5f, Cyan)),
        altn is null ? F() : F((altn, 539, 260.5f, Cyan)),
        cpny ?? F(("LIRFLEMD1", 276, 322.5f, Cyan)),
        F((altnRte, 276, 371.5f, Cyan)),
        crzFl ?? F(("FL", 173, 439, Grey), ("310", 204, 441.5f, Cyan)),
        F(("TL", 173, 599, Grey), ("015", 204, 601.5f, Cyan)),
        crzTemp ?? F(("dC", 626, 439, Grey), ("-48", 598, 439, Cyan)),
        tropo ?? F(("FT", 656, 492, Grey), ("35000", 628, 492, Cyan)),
        F(("45", 205, 551.5f, Cyan)),
    };

    private static Field[] Empty() => new[]
    {
        F(("oooooooooo", 276, 194.5f, Amber)),
        F(("oooo", 216, 260.5f, Amber)),
        F(("oooo", 361, 260.5f, Amber)),
        F(("----", 539, 260.5f, Grey)),
        F(("oooooooooo", 276, 322.5f, Amber)),
        F(("----------", 276, 371.5f, Grey)),
        F(("FL", 173, 439, Grey), ("---", 204, 441.5f, Grey)),
        F(("-----", 226, 603.5f, Grey)),
        F(("dC", 626, 439, Grey), ("---", 598, 439, Grey)),
        F(("FT", 656, 492, Grey), ("35000", 628, 492, Cyan)),
        F(("---", 205, 551.5f, Grey)),
    };

    private static string[] Spoken(MfdScreen screen) => A350MfdPage.Read(screen).Select(l => l.Spoken).ToArray();

    private static readonly string[] Ground =
    {
        "ACTIVE/INIT",
        "FLT NBR: XYZ789, cyan",
        "ACFT STATUS button",
        "CPNY F-PLN REQUEST button, grey",
        "FROM: LIRF, cyan",
        "TO: LEMD, cyan",
        "ALTN: NONE, cyan",
        "CPNY RTE: LIRFLEMD1, cyan",
        "RTE SEL button",
        "ALTN RTE: NONE, cyan",
        "ALTN RTE SEL button",
        "CRZ FL: FL 310, cyan",
        "CRZ TEMP: -48 °C, cyan",
        "MODE: ECON menu, cyan",
        "TROPO: 35000 FT, cyan",
        "CI: 45, cyan",
        "CPNY WIND REQUEST button",
        "TRIP WIND: TL 015, cyan",
        "WIND button",
        "IRS button",
        "DEPARTURE button",
        "RTE SUMMARY button",
        "NAVAIDS button",
        "FUEL&LOAD button",
        "CPNY T.O REQUEST button",
        "T.O. PERF button",
    };

    // Ground, a plan entered: each value on its label's line with its unit (CRZ FL's FL before the level, TRIP WIND's TL
    // before the wind, CRZ TEMP and TROPO after the number), the drop-down with its label.
    [Fact]
    public void The_ground_state_reads_each_value_with_its_label_and_unit()
    {
        Assert.Equal(Ground, Spoken(Screen(true, Entered())));
    }

    // An empty plan: the boxes read "required" (amber), the dashes "none" (grey). A finding for the composition, pinned as
    // is: a unit drawn beside the dashes is read with them ("FL none", "none °C"); TRIP WIND's dashes carry no unit.
    [Fact]
    public void The_empty_plan_reads_required_fields_and_none()
    {
        Assert.Equal(new[]
        {
            "ACTIVE/INIT",
            "FLT NBR: required, amber",
            "ACFT STATUS button",
            "CPNY F-PLN REQUEST button",
            "FROM: required, amber",
            "TO: required, amber",
            "ALTN: none, grey",
            "CPNY RTE: required, amber",
            "RTE SEL button",
            "ALTN RTE: none, grey",
            "ALTN RTE SEL button",
            "CRZ FL: FL none, grey",
            "CRZ TEMP: none °C, grey",
            "MODE: ECON menu, grey",
            "TROPO: 35000 FT, cyan",
            "CI: none, grey",
            "CPNY WIND REQUEST button, grey",
            "TRIP WIND: none, grey",
            "WIND button",
            "IRS button",
            "DEPARTURE button, grey",
            "RTE SUMMARY button",
            "NAVAIDS button",
            "FUEL&LOAD button",
            "CPNY T.O REQUEST button",
            "T.O. PERF button",
        }, Spoken(Screen(false, Empty())));
    }

    // An entered CRZ TEMP and TROPO are drawn big (y + 33.5 while the box's +111 = 1): the lines are those of the ground
    // screen, where they are small.
    [Fact]
    public void Values_drawn_big_read_as_the_small_ones()
    {
        var lines = Spoken(Screen(true, Entered(crzTemp: F(("dC", 626, 439, Grey), ("-48", 598, 443.5f, Cyan)),
            tropo: F(("FT", 656, 492, Grey), ("35000", 628, 496.5f, Cyan)))));
        Assert.Equal(Ground, lines);
    }

    // A temporary plan: the title says TMPY; the ALTN and ALTN RTE boxes and the ALTN RTE SEL key are hidden, so none of
    // their lines is read; CPNY RTE's NONE is grey (its box +108); every other field reads as on the ground screen.
    [Fact]
    public void A_temporary_plan_reads_TMPY_and_not_the_hidden_alternate_fields()
    {
        var lines = A350MfdPage.Read(Screen(true, Entered(cpny: F(("NONE", 276, 322.5f, Grey))), tmpy: true));
        Assert.Equal("ACTIVE/INIT; TMPY, yellow", A350MfdPage.PageTitle(lines));
        var expected = Ground.Skip(1).Where(l => !l.StartsWith("ALTN", StringComparison.Ordinal))
            .Select(l => l.StartsWith("CPNY RTE: ", StringComparison.Ordinal) ? "CPNY RTE: NONE, grey" : l);
        Assert.Equal(expected, lines.Select(l => l.Spoken).Skip(1));
    }

    // An alternate entered: ALTN reads the alternate's ident on its label's line, ALTN RTE its NONE.
    [Fact]
    public void An_alternate_entered_reads_its_ident()
    {
        var lines = Spoken(Screen(true, Entered("LIML", "NONE")));
        Assert.Contains("ALTN: LIML, cyan", lines);
        Assert.Contains("ALTN RTE: NONE, cyan", lines);
        Assert.Equal(Ground.Select(l => l == "ALTN: NONE, cyan" ? "ALTN: LIML, cyan" : l), lines);
    }

    // FLT NBR being edited with a text typed (+96 = 1, +144 not empty): the typed text (cyan, at x + 5) reads on the
    // field's line, and the stored value does not.
    [Fact]
    public void Flight_number_with_a_text_typed_reads_the_typed_text_and_not_the_stored_value()
    {
        var lines = Spoken(Screen(true, Entered(fltNbr: F(("AB12", 173, 194.5f, Cyan)))));
        Assert.Contains("FLT NBR: AB12, cyan", lines);
        Assert.DoesNotContain(lines, l => l.Contains("XYZ789", StringComparison.Ordinal));
    }

    // CRZ FL being edited with a text typed: the unit stays, the stored level does not draw, and the typed text, at
    // x + 42 right of FL as the display draws it, reads after its unit.
    [Fact]
    public void Cruise_level_with_a_text_typed_reads_the_unit_then_the_typed_number()
    {
        var lines = Spoken(Screen(true, Entered(crzFl: F(("FL", 173, 439, Grey), ("370", 208, 441.5f, Cyan)))));
        Assert.Contains("CRZ FL: FL 370, cyan", lines);
        Assert.DoesNotContain(lines, l => l.Contains("310", StringComparison.Ordinal));
    }

    // FLT NBR selected for entry with nothing typed (+96 = 1, +144 empty): the stored value stays at its not-editing
    // point, black on a cyan background, and reads cyan, as the display's selected field does.
    [Fact]
    public void Flight_number_selected_with_nothing_typed_reads_its_value_cyan()
    {
        var lines = Spoken(Screen(true, Entered(fltNbr: F(("XYZ789", 276, 194.5f, Black)))));
        Assert.Equal(Ground, lines);
    }

    // CRZ TEMP selected with nothing typed: its unit is right of the value, so the value is black with no background, and
    // the line says black, as the engine's own line does on such a box. A finding for the composition, pinned. This is the
    // line A350MfdPage.Read composes, which the gate compares, not what the pilot hears: the spoken wording
    // (A350MfdPage.Shown) drops every color word but amber on a field, yellow and magenta, so "black" is not spoken. What
    // the pilot hears on this page is pinned by no test yet.
    [Fact]
    public void Cruise_temperature_selected_with_nothing_typed_reads_black()
    {
        var lines = Spoken(Screen(true, Entered(crzTemp: F(("dC", 626, 439, Grey), ("-48", 598, 439, Black)))));
        Assert.Contains("CRZ TEMP: -48 °C, black", lines);
    }

    // Under a comma-decimal culture the lines are the same (CLAUDE.md: a test for anything spoken sets one).
    [Fact]
    public void The_lines_are_the_same_under_a_comma_decimal_culture()
    {
        var culture = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
            Assert.Equal(Ground, Spoken(Screen(true, Entered())));
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = culture;
        }
    }
}
