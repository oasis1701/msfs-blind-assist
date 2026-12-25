using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>
/// Plan 08, Task 4: the lines the FUEL&amp;LOAD page (FMS_FUEL_LOAD_PAGE) composes to, from screens built here with synthetic
/// values: the texts the page draws before its elements (the weights, the DEST/ALTN
/// table, EXTRA), inside its twelve text boxes, the FUEL PLANNING key's and the MODE drop-down's own texts, as the reader
/// gives them, composed by <see cref="A350MfdPage.Read"/> (the lines the gate compares, colors included; the pilot hears
/// them through <see cref="A350MfdPage.Shown"/>, which these tests do not pin). The states: ground (no alternate), in flight (the UTC heading),
/// blanked (too little block fuel), an empty plan, an alternate entered, kilograms, a temporary plan, a field selected with
/// nothing typed and a text typed in a field with a unit and in one without.
/// </summary>
public class A350MfdFuelLoadPageTests
{
    private static readonly A350Rgba White = new(1, 1, 1, 1), Grey = new(0.5f, 0.5f, 0.5f, 1), Cyan = new(0, 1, 1, 1),
        Green = new(0, 1, 0, 1), Amber = new(1, 0.6f, 0, 1), Black = new(0, 0, 0, 1), TitleFill = new(0.702f, 0.765f, 0.769f, 1),
        TmpyFill = new(0.937f, 0.863f, 0.337f, 1);

    private const MfdElementState On = MfdElementState.Shown | MfdElementState.Enabled;
    private const int Page = MfdScreenText.PageOwn;

    /// <summary>The page's 16 elements in draw order (the page's element list): every element shown and enabled (+21 = 1,
    /// +109 = 0) but the hidden JTSN GW box.</summary>
    private static MfdScreenElement[] Elements() => new[]
    {
        new MfdScreenElement("textbox", "BaseUITextBox", 213, 211, 163, 40, On, 0, 0),
        new MfdScreenElement("textbox", "BaseUITextBox", 502, 211, 112, 40, On, 0, 0),
        new MfdScreenElement("textbox", "BaseUITextBox", 213, 272, 163, 40, On, 0, 0),
        new MfdScreenElement("button", "DualTextButton", 530, 262, 163, 59, On, 0, 0),
        new MfdScreenElement("textbox", "BaseUITextBox", 144, 362, 163, 40, On, 0, 0),
        new MfdScreenElement("textbox", "BaseUITextBox", 144, 480, 163, 40, On, 0, 0),
        new MfdScreenElement("textbox", "BaseUITextBox", 320, 480, 117, 40, On, 0, 0),
        new MfdScreenElement("textbox", "BaseUITextBox", 144, 539, 163, 40, On, 0, 0),
        new MfdScreenElement("textbox", "BaseUITextBox", 144, 596, 163, 40, On, 0, 0),
        new MfdScreenElement("textbox", "BaseUITextBox", 320, 596, 117, 40, On, 0, 0),
        new MfdScreenElement("textbox", "BaseUITextBox", 586, 362, 79, 40, On, 0, 0),
        new MfdScreenElement("button", "BaseUIButton", 25, 904, 128, 40, On, 0, 0),
        new MfdScreenElement("textbox", "BaseUITextBox", 586, 470, 79, 40, On, 0, 0),
        new MfdScreenElement("textbox", "BaseUITextBox", 589, 523, 182, 40, MfdElementState.None, 0, 0),
        new MfdScreenElement("textbox", "BaseUITextBox", 569, 757, 163, 40, On, 0, 0),
        new MfdScreenElement("menu", "MainHeaderDropdownMenu", 586, 416, 194, 40, On, 0, 0),
    };

    /// <summary>A text: its words, point and color, and its background (a selected field's value on a box with no unit).</summary>
    private sealed record T(string Words, float X, float Y, A350Rgba Colour, A350Rgba? Fill = null);

    /// <summary>A screen of the page. <paramref name="body"/>: the texts before every element, in draw order;
    /// <paramref name="fields"/>: each box's texts after its label (box order: ZFW, ZFWCG, BLOCK, TAXI, RTE RSV, its %, ALTN,
    /// FINAL, the FINAL time, PAX NBR, CI, MIN FUEL AT DEST); then the keys, the drop-down with its label and item, the
    /// title (with TMPY while <paramref name="tmpy"/>).</summary>
    private static MfdScreen Screen(IEnumerable<T> body, T[][] fields, bool star = true, bool tmpy = false)
    {
        var texts = body.Select(t => new MfdScreenText(t.Words, t.X, t.Y, t.Colour, Page, t.Fill)).ToList();
        var labels = new (int Owner, string Label, float X, float Y)[]
        {
            (0, "ZFW", 201, 240.5f), (1, "ZFWCG", 490, 240.5f), (2, "BLOCK", 201, 301.5f), (4, "TAXI", 132, 391.5f),
            (5, "RTE RSV", 132, 509.5f), (6, "", 308, 509.5f), (7, "ALTN", 132, 568.5f), (8, "FINAL", 132, 625.5f),
            (9, "", 308, 625.5f), (10, "PAX NBR", 574, 391.5f), (12, "CI", 574, 499.5f), (14, "", 557, 786.5f),
        };
        for (int i = 0; i < labels.Length; i++)
        {
            var (owner, label, x, y) = labels[i];
            if (owner == 4)
            {
                texts.Add(new MfdScreenText("FUEL ", 611.5f, 288.75f, Grey, 3, null));
                texts.Add(new MfdScreenText("PLANNING ", 611.5f, 314.5f, Grey, 3, null));
                if (star) texts.Add(new MfdScreenText("*", 685, 300, Grey, 3, null));
            }
            if (owner == 12) texts.Add(new MfdScreenText("RETURN", 89, 933, White, 11, null));
            texts.Add(new MfdScreenText(label, x, y, White, owner, null));
            foreach (var t in fields[i]) texts.Add(new MfdScreenText(t.Words, t.X, t.Y, t.Colour, owner, t.Fill));
        }
        texts.Add(new MfdScreenText("MODE", 577, 445.5f, White, 15, null));
        texts.Add(new MfdScreenText("ECON", 672, 447, Cyan, 15, null));
        texts.Add(new MfdScreenText("ACTIVE/FUEL&LOAD", 34, 137, Black, 15, TitleFill));
        if (tmpy) texts.Add(new MfdScreenText("TMPY", 701, 137, Black, 15, TmpyFill));
        return new MfdScreen(0, "FMS_FUEL_LOAD_PAGE", true, texts, Elements());
    }

    private static T[] F(params T[] t) => t;

    /// <summary>The ALTN row's time, the ALTN line and the ALTN fuel field: an alternate's values, or (null) none entered.</summary>
    private sealed record Alternate(string Ident, string Hours, string Minutes, string Efob, string Fuel);

    /// <summary>The texts before every element with a plan and weights entered, synthetic values. <paramref name="u"/>: the
    /// page's weight unit; <paramref name="utc"/>: the UTC state (the heading UTC; the DEST time and the ALTN line's time are
    /// arrival clocks with no source, so not read: the DEST time's colon alone stays).</summary>
    private static List<T> EnteredBody(string u = "LBS", bool utc = false, Alternate? altn = null)
    {
        var body = new List<T>
        {
            new T("GW", 113, 180, White), new T("401.7", 249, 180, Green), new T(u, 254, 180, Grey),
            new T("CG", 390, 180, White), new T("27.9", 485, 180, Green), new T("%", 490, 180, Grey),
            new T("FOB", 613, 180, White), new T("33.1", 727, 180, Green), new T(u, 732, 180, Grey),
            new T("TRIP", 135, 450, White), new T("12.4", 250, 456, Green), new T("01", 369.5f, 456, Green),
            new T(":", 378.5f, 456, Grey), new T("05", 387.5f, 456, Green), new T(u, 255, 456, Grey),
            new T("TOW", 570, 607, White), new T("LW", 570, 656, White),
            new T("398.6", 714, 613, Green), new T(u, 719, 613, Grey), new T("386.2", 714, 662, Green), new T(u, 719, 662, Grey),
            new T(utc ? "UTC" : "TIME", 251, 731, White), new T("EFOB", 374, 731, White), new T("MIN FUEL AT DEST", 537, 731, White),
        };
        body.AddRange(altn is null
            ? new[] { new T("--", 369.5f, 571, Green), new T(":", 378.5f, 571, Grey), new T("--", 387.5f, 571, Green) }
            : new[] { new T(altn.Hours, 369.5f, 572, Green), new T(":", 378.5f, 572, Grey), new T(altn.Minutes, 387.5f, 572, Green) });
        body.AddRange(new[] { new T("DEST", 104, 785, White), new T("LFPG", 138, 791, Green), new T("ALTN", 104, 828, White),
            new T(altn?.Ident ?? "NONE", 138, 834, Green) });
        body.AddRange(utc
            ? new[] { new T(":", 284, 791, Grey) }
            : new[] { new T("01", 275, 791, Green), new T(":", 284, 791, Grey), new T("05", 293, 791, Green) });
        body.AddRange(new[] { new T("18.3", 448, 791, Green), new T(u, 453, 791, Grey) });
        if (altn is null)
        {
            if (!utc) body.AddRange(new[] { new T("--", 273, 834, Green), new T(":", 282, 834, Grey), new T("--", 291, 834, Green) });
            body.Add(new T("---.-", 448, 834, Green));
        }
        else
        {
            if (!utc) body.AddRange(new[] { new T(altn.Hours, 275, 834, Green), new T(":", 284, 834, Grey), new T(altn.Minutes, 293, 834, Green) });
            body.AddRange(new[] { new T(altn.Efob, 448, 834, Green), new T(u, 453, 834, Grey) });
        }
        body.AddRange(new[] { new T("EXTRA", 681, 871, White), new T("9.4", 604, 917, Green), new T(u, 609, 917, Grey),
            new T("00", 699, 917, Green), new T(":", 708, 917, Grey), new T("49", 717, 917, Green) });
        return body;
    }

    /// <summary>The boxes with everything entered (cyan). <paramref name="f"/>: a field's unit (LBS, or T and two spaces);
    /// <paramref name="altnFuel"/>: the ALTN fuel field's value (null: its blank).</summary>
    private static T[][] EnteredFields(string f = "LBS", T[]? zfw = null, T[]? pax = null, T[]? taxi = null, T[]? rsv = null,
        T[]? pct = null, string? altnFuel = null) => new[]
    {
        zfw ?? F(new T(f, 369, 240, Grey), new T("385.0", 327, 244.5f, Cyan)),
        F(new T("%", 607, 240, Grey), new T("27.5", 593, 244.5f, Cyan)),
        F(new T(f, 369, 301, Grey), new T("38.4", 327, 305.5f, Cyan)),
        taxi ?? F(new T(f, 300, 391, Grey), new T("1.1", 258, 391, Cyan)),
        rsv ?? F(new T(f, 300, 509, Grey), new T("0.6", 258, 509, Cyan)),
        pct ?? F(new T("%", 430, 509, Grey), new T("5.0", 416, 509, Cyan)),
        F(new T(f, 300, 568, Grey), new T(altnFuel ?? "---.-", 258, 568, Cyan)),
        F(new T(f, 300, 625, Grey), new T("5.1", 258, 625, Cyan)),
        F(new T("00:31", 378, 625, Cyan)),
        pax ?? F(new T("280", 625, 395.5f, Cyan)),
        F(new T("45", 625, 503.5f, Cyan)),
        F(new T(f, 725, 786, Grey), new T("5.1", 683, 786, Cyan)),
    };

    /// <summary>Too little block fuel: TOW and LW blank with no unit while their cells still hold numbers (the page blanks
    /// both while LW is 0), DEST's EFOB at or below MIN FUEL AT DEST (amber), EXTRA negative with its time blank; GW, TRIP,
    /// FINAL and the fields as entered.</summary>
    private static List<T> BlankedBody()
    {
        var body = EnteredBody();
        // TOW and LW: the blank alone, no unit.
        body.RemoveAll(t => t.Y is 613 or 662);
        body.AddRange(new[] { new T("---.-", 714, 613, Green), new T("---.-", 714, 662, Green) });
        // DEST's EFOB at or below MIN FUEL AT DEST: amber.
        body[body.FindIndex(t => t.Words == "18.3")] = new T("-40.2", 448, 791, Amber);
        // EXTRA below 0: the value, its unit, and the time's blank at its own x.
        body.RemoveAll(t => t.Y == 917);
        body.AddRange(new[] { new T("-44.6", 604, 917, Green), new T("LBS", 609, 917, Grey),
            new T("--", 707, 917, Green), new T(":", 716, 917, Grey), new T("--", 725, 917, Green) });
        return body;
    }

    /// <summary>Nothing entered: GW, CG and FOB blank (the page object's +235 is 0), the predictions blank, the destination
    /// and the alternate NONE, the required fields amber.</summary>
    private static List<T> EmptyBody() => new List<T>
    {
        new T("GW", 113, 180, White), new T("---.-", 249, 180, Green), new T("CG", 390, 180, White), new T("--.-", 485, 180, Green),
        new T("FOB", 613, 180, White), new T("---.-", 727, 180, Green),
        new T("TRIP", 135, 450, White), new T("---.-", 250, 456, Green), new T("--", 369.5f, 456, Green),
        new T(":", 378.5f, 456, Grey), new T("--", 387.5f, 456, Green), new T("LBS", 255, 456, Grey),
        new T("TOW", 570, 607, White), new T("LW", 570, 656, White),
        new T("---.-", 714, 613, Green), new T("---.-", 714, 662, Green),
        new T("TIME", 251, 731, White), new T("EFOB", 374, 731, White), new T("MIN FUEL AT DEST", 537, 731, White),
        new T("--", 369.5f, 571, Green), new T(":", 378.5f, 571, Grey), new T("--", 387.5f, 571, Green),
        new T("DEST", 104, 785, White), new T("NONE", 138, 791, Green), new T("ALTN", 104, 828, White), new T("NONE", 138, 834, Green),
        new T("--", 273, 791, Green), new T(":", 282, 791, Grey), new T("--", 291, 791, Green), new T("---.-", 448, 791, Green),
        new T("--", 273, 834, Green), new T(":", 282, 834, Grey), new T("--", 291, 834, Green), new T("---.-", 448, 834, Green),
        new T("EXTRA", 681, 871, White), new T("----.-", 604, 917, Green), new T("LBS", 609, 917, Grey),
        new T("--", 707, 917, Green), new T(":", 716, 917, Grey), new T("--", 725, 917, Green),
    };

    private static T[][] EmptyFields() => new[]
    {
        F(new T("LBS", 369, 240, Grey), new T("ooo.o", 327, 244.5f, Amber)),
        F(new T("%", 607, 240, Grey), new T("oo.o", 593, 244.5f, Amber)),
        F(new T("LBS", 369, 301, Grey), new T("ooo.o", 327, 305.5f, Amber)),
        F(new T("LBS", 300, 391, Grey), new T("1.1", 258, 391, Cyan)),
        F(new T("LBS", 300, 509, Grey), new T("---.-", 258, 509, Cyan)),
        F(new T("%", 430, 509, Grey), new T("5.0", 416, 509, Cyan)),
        F(new T("LBS", 300, 568, Grey), new T("---.-", 258, 568, Cyan)),
        F(new T("LBS", 300, 625, Grey), new T("---.-", 258, 625, Cyan)),
        F(new T("00:30", 378, 625, Cyan)),
        F(new T("ooo", 625, 395.5f, Amber)),
        F(new T("ooo", 625, 503.5f, Amber)),
        F(new T("LBS", 725, 786, Grey), new T("---.-", 683, 786, Cyan)),
    };

    /// <summary>A temporary plan shown, as the reader gives it from the temporary plan: its weights and predictions empty
    /// (GW 0.0, the fields required, TRIP, TOW, LW and EXTRA blank), the shared cells (CG, FOB, MIN FUEL, the DEST and
    /// alternate predictions) as the active plan's, no ALTN line (the shown plan's kind is not 0).</summary>
    private static List<T> TemporaryBody() => new List<T>
    {
        new T("GW", 113, 180, White), new T("0.0", 249, 180, Green), new T("LBS", 254, 180, Grey),
        new T("CG", 390, 180, White), new T("27.9", 485, 180, Green), new T("%", 490, 180, Grey),
        new T("FOB", 613, 180, White), new T("33.1", 727, 180, Green), new T("LBS", 732, 180, Grey),
        new T("TRIP", 135, 450, White), new T("---.-", 250, 456, Green), new T("--", 369.5f, 456, Green),
        new T(":", 378.5f, 456, Grey), new T("--", 387.5f, 456, Green), new T("LBS", 255, 456, Grey),
        new T("TOW", 570, 607, White), new T("LW", 570, 656, White),
        new T("---.-", 714, 613, Green), new T("---.-", 714, 662, Green),
        new T("TIME", 251, 731, White), new T("EFOB", 374, 731, White), new T("MIN FUEL AT DEST", 537, 731, White),
        new T("--", 369.5f, 571, Green), new T(":", 378.5f, 571, Grey), new T("--", 387.5f, 571, Green),
        new T("DEST", 104, 785, White), new T("LFPG", 138, 791, Green),
        new T("01", 275, 791, Green), new T(":", 284, 791, Grey), new T("05", 293, 791, Green),
        new T("18.3", 448, 791, Green), new T("LBS", 453, 791, Grey),
        new T("EXTRA", 681, 871, White), new T("----.-", 604, 917, Green), new T("LBS", 609, 917, Grey),
        new T("--", 707, 917, Green), new T(":", 716, 917, Grey), new T("--", 725, 917, Green),
    };

    private static T[][] TemporaryFields() => new[]
    {
        F(new T("LBS", 369, 240, Grey), new T("ooo.o", 327, 244.5f, Amber)),
        F(new T("%", 607, 240, Grey), new T("oo.o", 593, 244.5f, Amber)),
        F(new T("LBS", 369, 301, Grey), new T("ooo.o", 327, 305.5f, Amber)),
        F(new T("LBS", 300, 391, Grey), new T("0.9", 258, 391, Cyan)),
        F(new T("LBS", 300, 509, Grey), new T("---.-", 258, 509, Cyan)),
        F(new T("%", 430, 509, Grey), new T("5.0", 416, 509, Cyan)),
        F(new T("LBS", 300, 568, Grey), new T("2.6", 258, 568, Cyan)),
        F(new T("LBS", 300, 625, Grey), new T("---.-", 258, 625, Cyan)),
        F(new T("00:30", 378, 625, Cyan)),
        F(new T("ooo", 625, 395.5f, Amber)),
        F(new T("45", 625, 503.5f, Cyan)),
        F(new T("LBS", 725, 786, Grey), new T("5.1", 683, 786, Cyan)),
    };

    private static string[] Spoken(MfdScreen screen) => A350MfdPage.Read(screen).Select(l => l.Spoken).ToArray();

    private static readonly string[] Ground =
    {
        "ACTIVE/FUEL&LOAD",
        "GW: 401.7 LBS; CG: 27.9 %; FOB: 33.1 LBS, green",
        "ZFW: 385.0 LBS, cyan",
        "ZFWCG: 27.5 %, cyan",
        "BLOCK: 38.4 LBS, cyan",
        "FUEL * PLANNING button, grey",
        "TAXI: 1.1 LBS, cyan",
        "PAX NBR: 280, cyan",
        "TRIP: 12.4 LBS, 01:05, green",
        "MODE: ECON menu, cyan",
        "CI: 45, cyan",
        "RTE RSV: 0.6 LBS, cyan",
        "RTE RSV: 5.0 %, cyan",
        "ALTN: none LBS, cyan",
        "ALTN: none, green",
        "TOW: 398.6 LBS, green",
        "FINAL: 5.1 LBS, cyan",
        "FINAL: 00:31, cyan",
        "LW: 386.2 LBS, green",
        "DEST LFPG: TIME 01:05, EFOB 18.3 LBS, green",
        "MIN FUEL AT DEST: 5.1 LBS, cyan",
        "ALTN NONE: TIME none, EFOB none, green",
        "EXTRA: 9.4 LBS, 00:49, green",
        "RETURN button",
    };

    // Ground, no alternate: each weight on its label's line with its unit, TRIP and EXTRA with their times, the destination's
    // and the alternate's lines with time and EFOB. Findings for the composition, pinned as they are: the ALTN row's time
    // reads on a line of its own under the label ALTN ("ALTN: none, green"), and so do RTE RSV's percent and FINAL's time
    // under their fields' labels.
    [Fact]
    public void The_ground_state_reads_each_weight_with_its_label_and_unit()
    {
        Assert.Equal(Ground, Spoken(Screen(EnteredBody(), EnteredFields())));
    }

    // In flight (from the change alone): the heading reads UTC; the DEST time and the ALTN line's time are arrival clocks
    // whose source is not found, so neither is read (each line keeps its EFOB); TAXI, RTE RSV and its percent read none.
    [Fact]
    public void In_flight_the_arrival_times_are_not_read_and_taxi_and_the_reserve_read_none()
    {
        var lines = Spoken(Screen(EnteredBody(utc: true), EnteredFields(
            taxi: F(new T("LBS", 300, 391, Grey), new T("-.-", 258, 391, Cyan)),
            rsv: F(new T("LBS", 300, 509, Grey), new T("---.-", 258, 509, Cyan)),
            pct: F(new T("%", 430, 509, Grey), new T("--.-", 416, 509, Cyan)))));
        Assert.Contains("DEST LFPG: EFOB 18.3 LBS, green", lines);
        Assert.Contains("ALTN NONE: EFOB none, green", lines);
        Assert.Contains("TAXI: none LBS, cyan", lines);
        Assert.Contains("RTE RSV: none %, cyan", lines);
    }

    // Nothing entered: GW, CG and FOB read none (the page object's +235 is 0), the required fields "required" (amber), the
    // predictions none, the destination and the alternate NONE; the key shows no star.
    [Fact]
    public void The_empty_plan_reads_required_fields_and_none()
    {
        Assert.Equal(new[]
        {
            "ACTIVE/FUEL&LOAD",
            "GW: none; CG: none; FOB: none, green",
            "ZFW: required LBS, amber",
            "ZFWCG: required %, amber",
            "BLOCK: required LBS, amber",
            "FUEL PLANNING button, grey",
            "TAXI: 1.1 LBS, cyan",
            "PAX NBR: required, amber",
            "TRIP: none LBS, none, green",
            "MODE: ECON menu, cyan",
            "CI: required, amber",
            "RTE RSV: none LBS, cyan",
            "RTE RSV: 5.0 %, cyan",
            "ALTN: none LBS, cyan",
            "ALTN: none, green",
            "TOW: none, green",
            "FINAL: none LBS, cyan",
            "FINAL: 00:30, cyan",
            "LW: none, green",
            "DEST NONE: TIME none, EFOB none, green",
            "MIN FUEL AT DEST: none LBS, cyan",
            "ALTN NONE: TIME none, EFOB none, green",
            "EXTRA: none LBS, none, green",
            "RETURN button",
        }, Spoken(Screen(EmptyBody(), EmptyFields(), star: false)));
    }

    // Too little block fuel (the declared state blanked): TOW and LW read none, without their unit, as the page blanks them
    // while their cells still hold numbers; DEST's EFOB at or below MIN FUEL AT DEST is amber; EXTRA reads negative with no
    // time. Every other line reads as on the ground.
    [Fact]
    public void The_blanked_state_reads_tow_and_lw_none_and_the_short_efob_amber()
    {
        var expected = Ground.Select(l => l switch
        {
            "TOW: 398.6 LBS, green" => "TOW: none, green",
            "LW: 386.2 LBS, green" => "LW: none, green",
            "DEST LFPG: TIME 01:05, EFOB 18.3 LBS, green" => "DEST LFPG: TIME 01:05, EFOB -40.2 LBS (amber), green",
            "EXTRA: 9.4 LBS, 00:49, green" => "EXTRA: -44.6 LBS, none, green",
            _ => l,
        });
        Assert.Equal(expected, Spoken(Screen(BlankedBody(), EnteredFields())));
    }

    // An alternate entered: the ALTN fuel with its value, the ALTN row's time on a line under the same label, and the ALTN
    // line with its ident, time and EFOB, as the destination's line reads.
    [Fact]
    public void An_alternate_reads_on_its_labels_lines()
    {
        var lines = Spoken(Screen(EnteredBody(altn: new Alternate("LFOB", "00", "17", "13.2", "2.9")), EnteredFields(altnFuel: "2.9")));
        Assert.Contains("ALTN: 2.9 LBS, cyan", lines);
        Assert.Contains("ALTN: 00:17, green", lines);
        Assert.Contains("ALTN LFOB: TIME 00:17, EFOB 13.2 LBS, green", lines);
    }

    // Kilograms: every weight reads in tonnes, T on the page and in the fields (T and two spaces), the percents and times as
    // in pounds.
    [Fact]
    public void In_kilograms_every_weight_reads_in_tonnes()
    {
        var lines = Spoken(Screen(EnteredBody("T"), EnteredFields("T  ")));
        Assert.Equal(Ground.Select(l => l.Replace(" LBS", " T", StringComparison.Ordinal)), lines);
    }

    // A temporary plan shown: the page reads the temporary plan (weights required, GW 0.0, the predictions none), the shared
    // cells as the active plan's, no ALTN line; the title says TMPY.
    [Fact]
    public void A_temporary_plan_reads_its_own_values_and_the_shared_ones()
    {
        var lines = A350MfdPage.Read(Screen(TemporaryBody(), TemporaryFields(), star: false, tmpy: true));
        Assert.Equal("ACTIVE/FUEL&LOAD; TMPY, yellow", A350MfdPage.PageTitle(lines));
        Assert.Equal(new[]
        {
            "GW: 0.0 LBS; CG: 27.9 %; FOB: 33.1 LBS, green",
            "ZFW: required LBS, amber",
            "ZFWCG: required %, amber",
            "BLOCK: required LBS, amber",
            "FUEL PLANNING button, grey",
            "TAXI: 0.9 LBS, cyan",
            "PAX NBR: required, amber",
            "TRIP: none LBS, none, green",
            "MODE: ECON menu, cyan",
            "CI: 45, cyan",
            "RTE RSV: none LBS, cyan",
            "RTE RSV: 5.0 %, cyan",
            "ALTN: 2.6 LBS, cyan",
            "ALTN: none, green",
            "TOW: none, green",
            "FINAL: none LBS, cyan",
            "FINAL: 00:30, cyan",
            "LW: none, green",
            "DEST LFPG: TIME 01:05, EFOB 18.3 LBS, green",
            "MIN FUEL AT DEST: 5.1 LBS, cyan",
            "EXTRA: none LBS, none, green",
            "RETURN button",
        }, lines.Select(l => l.Spoken).Skip(1));
    }

    // ZFW selected with nothing typed (+96 = 1, +144 empty), a box whose unit is right of the value: the value black with no
    // background, at its not-editing point. Its line reads "black", as the engine's own line does (the display's fill starts
    // 3 px right of the text). This pins the line the composition gives (A350MfdPage.Read), which the gate compares, not
    // what the pilot hears: the spoken wording (A350MfdPage.Shown) drops every color word but amber on a field, yellow and
    // magenta, so "black" is not spoken. What the pilot hears on this page is pinned by no test yet.
    [Fact]
    public void Zfw_selected_with_nothing_typed_reads_black()
    {
        var lines = Spoken(Screen(EnteredBody(), EnteredFields(zfw: F(new T("LBS", 369, 240, Grey), new T("385.0", 327, 244.5f, Black)))));
        Assert.Contains("ZFW: 385.0 LBS, black", lines);
    }

    // PAX NBR selected with nothing typed, a box with no unit: the value black on a cyan background reads as cyan.
    [Fact]
    public void Pax_selected_with_nothing_typed_reads_its_value_cyan()
    {
        var lines = Spoken(Screen(EnteredBody(), EnteredFields(pax: F(new T("280", 625, 395.5f, Black, Cyan)))));
        Assert.Contains("PAX NBR: 280, cyan", lines);
    }

    // A text typed: in ZFW at x + 7 (the unit right of the value) it reads before the unit, as the display shows it; in PAX
    // NBR at x + 5. The stored value is not read.
    [Fact]
    public void A_text_typed_reads_on_its_fields_line_and_the_stored_value_does_not()
    {
        var zfw = Spoken(Screen(EnteredBody(), EnteredFields(zfw: F(new T("LBS", 369, 240, Grey), new T("42", 220, 244.5f, Cyan)))));
        Assert.Contains("ZFW: 42 LBS, cyan", zfw);
        Assert.DoesNotContain(zfw, l => l.Contains("385.0", StringComparison.Ordinal));
        var pax = Spoken(Screen(EnteredBody(), EnteredFields(pax: F(new T("29", 591, 395.5f, Cyan)))));
        Assert.Contains("PAX NBR: 29, cyan", pax);
        Assert.DoesNotContain(pax, l => l.Contains("280", StringComparison.Ordinal));
    }

    // Under a comma-decimal culture the lines are the same (CLAUDE.md: a test for anything spoken sets one).
    [Fact]
    public void The_lines_are_the_same_under_a_comma_decimal_culture()
    {
        var culture = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
            Assert.Equal(Ground, Spoken(Screen(EnteredBody(), EnteredFields())));
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = culture;
        }
    }
}
