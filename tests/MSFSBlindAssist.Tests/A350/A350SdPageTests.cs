using System.Globalization;
using System.Text.RegularExpressions;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

// Each system page read with every value named. 2.0.0 draws most labels itself, folded into their values' lines
// ("BAT 1 voltage: 27 V, green"); where it draws none the page's table names a value by its place. Fixtures: the center upper
// unit captured whole on 2.0.0 at EDHI (plan v2-05 Task 1), every page in three states:
// apu (APU running, engines off), switched (apu with a control of each system changed), engines (both at idle). The page is
// drawn by the unit's left display (class EWD) under the engine display, and read from that display's own capture.
public class A350SdPageTests
{
    /// <summary>The system page's rows of a v2 capture (<c>v2_sd_{fixture}.json</c>): its left display's own capture.</summary>
    internal static IReadOnlyList<IReadOnlyList<DrawnCell>> Rows(string fixture) =>
        A350SdPage.PageRows(A350Fixtures.OwnOf($"v2_sd_{fixture}.json", "EWD")!);

    private static IReadOnlyList<string> Page(string fixture, int page) => A350SdPage.Read(Rows(fixture), page);

    /// <summary>A v2 capture file's page read as the SD window reads its texts (<see cref="A350SdText.Build(A350DrawCapture?, double, A350SymbolHold?)"/>):
    /// the texts a read symbol's line says (an actuator's letter, a computer's number: rule A350-38) left out of the text lines.</summary>
    private static (int Page, IReadOnlyList<string> Lines) AsTheWindowReads(string file)
    {
        var own = A350Fixtures.OwnOf(file, "EWD")!;
        var rows = A350SdPage.PageRows(own);
        int page = A350SdPage.PageOf(rows) ?? 0;
        var said = A350SdSymbols.Read(A350SdPage.TitleOfPage(page) ?? "", own).SelectMany(s => s.Covers).ToList();
        return (page, A350SdPage.Read(rows, page, said));
    }

    /// <summary>The center upper unit's draw as the windows read it (<see cref="A350Ewd.Pair"/>), from a v2 capture's two displays as
    /// the display service's readings give them.</summary>
    internal static A350DrawCapture Unit(string fixture) => Unit(fixture, null);

    /// <summary><see cref="Unit(string)"/> with the left display's own capture changed first (<paramref name="ewd"/>: a test's turned bar).</summary>
    internal static A350DrawCapture Unit(string fixture, Func<A350DrawCapture, A350DrawCapture>? ewd)
    {
        var split = A350UnitSplit.Split(A350Fixtures.Capture($"v2_sd_{fixture}.json"));
        A350ScreenReading Reading(A350Screen screen, string displayClass, A350Half half)
        {
            var own = split.First(s => s.Display.Class == displayClass).Own;
            if (displayClass == "EWD" && ewd != null) own = ewd(own);
            var unit = A350UnitTables.HomeOf(screen);
            return new(screen, new A350ShownDisplay(screen, unit, half, own, 0, 0, 1), A350UnitState.On, A350UnitSplit.DrewNothing(own), null);
        }
        return A350Ewd.Pair(new[]
        {
            Reading(A350Screen.EngineWarning, "EWD", A350Half.Left), Reading(A350Screen.SystemDisplay, "SD", A350Half.Right),
        })!;
    }

    /// <summary>A figure as drawn ("40", "-10", "0.0", "98.").</summary>
    private const string FigurePattern = @"[-+]?\d+(\.\d*)?";

    /// <summary>A figure with at most a unit after it, spaced ("40 PSI") or attached ("40%"; attached, only a unit no page uses as an
    /// item's name: never "A" or "V", so GEN 1A's "1A" is no figure).</summary>
    private static readonly Regex Figure = new($@"^{FigurePattern}( \S+|%|°C|PSI|FT|FT/MIN|QT|KG|LBS|KG/H|LBS/H|KG/MIN|LBS/MIN|HZ)?$");

    /// <summary>A range drawn as one text ("20 TO 20", "18 TO 21 °C").</summary>
    private static readonly Regex Range = new($@"^{FigurePattern} TO {FigurePattern}( \S+)?$");

    /// <summary>A figure token inside a labelled value, with its unit attached or not (the units <see cref="Figure"/> takes attached).</summary>
    private static readonly Regex FigureToken = new($@"^{FigurePattern}(%|°C|PSI|FT|FT/MIN|QT|KG|LBS|KG/H|LBS/H|KG/MIN|LBS/MIN|HZ)?$");

    /// <summary>The units a labelled value says after its figure.</summary>
    private static readonly HashSet<string> Units = new(StringComparer.Ordinal)
    {
        "%", "°C", "V", "A", "PSI", "FT", "FT/MIN", "QT", "KG", "LBS", "KG/H", "LBS/H", "KG/MIN", "LBS/MIN", "HZ",
    };

    /// <summary>Values that are a list of item numbers, not a measure: a pack's controllers ("1, green; 2, amber"; 1.2.8's "1 2").</summary>
    private static readonly HashSet<string> ListValued = new(StringComparer.Ordinal) { "Pack 1 controllers", "Pack 2 controllers" };

    /// <summary>The first number a line says with no name, or null. A line is its colour runs ("text, colour; text, colour"); a run
    /// is named once a run at or before it says "Label: ". Bare: a run before any label whose text is a figure, with or without its unit,
    /// spaced or attached ("HP, white; 40, green" is bare at 40, "40%, green" at "40%"), or a range ("20 TO 20, green"); and after a label,
    /// a second figure that no word joins to the first ("N2: 57.9 %, green; 58.2, green" is bare at 58.2; "20, green; TO, white; 21 °C,
    /// green" is one range), unless the label's value is a list of item numbers (<see cref="ListValued"/>).</summary>
    internal static string? BareNumber(string line)
    {
        string? label = null;
        bool figureBefore = false;
        foreach (var run in line.Split("; "))
        {
            int comma = run.LastIndexOf(", ", StringComparison.Ordinal);
            var text = comma < 0 ? run : run[..comma];
            if (label == null)
            {
                int colon = text.IndexOf(": ", StringComparison.Ordinal);
                if (colon < 0)
                {
                    if (Figure.IsMatch(text) || Range.IsMatch(text)) return text;
                    continue;
                }
                label = text[..colon];
                text = text[(colon + 2)..];
            }
            foreach (var token in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (FigureToken.IsMatch(token))
                {
                    if (figureBefore && !ListValued.Contains(label)) return token;
                    figureBefore = true;
                }
                else if (!Units.Contains(token)) figureBefore = false;   // a word joins ("TO") or names; a unit belongs to its figure
            }
        }
        return null;
    }

    // The check itself: a number anywhere in a line with no label is caught, a labelled one is not. Plan v2-05 Task 6 strengthened it: a
    // figure with its unit attached, a second figure after a labelled one, and a range drawn as one text are caught too.
    [Theory]
    [InlineData("40, green", "40")]
    [InlineData("HP, white; 40, green", "40")]
    [InlineData("98., green", "98.")]
    [InlineData("TR, white; 29 V, green", "29 V")]
    [InlineData("-10, amber", "-10")]
    [InlineData("40%, green", "40%")]
    [InlineData("IGN, white; 26PSI, green", "26PSI")]
    [InlineData("20 TO 20, green", "20 TO 20")]
    [InlineData("18 TO 21 °C, green", "18 TO 21 °C")]
    [InlineData("20, green; TO, white; 20, green", "20")]
    [InlineData("Engine 1 N2: 57.9 %, green; 58.2, green", "58.2")]
    [InlineData("Engine 1 N2: 57.9 58.2 %, green", "58.2")]
    [InlineData("Engine 1 start air pressure: 38 PSI, green; 34, green", "34")]
    [InlineData("Engine 1 start air pressure: 38 PSI, green; 34PSI, green", "34PSI")]
    [InlineData("Engine 1 fuel flow: 790 KG/H, green; 780KG/H, green", "780KG/H")]
    [InlineData("Delta P: 0.0 PSI, green", null)]
    [InlineData("Cabin temperature: 20, green; TO, white; 20 °C, green", null)]
    [InlineData("Cabin temperature: 20 TO 21 °C, green", null)]
    [InlineData("Pack 2 controllers: 1, green; 2, amber", null)]
    [InlineData("Pack 1 controllers: 1 2, amber", null)]
    [InlineData("Pressurization system: SYS 1, green", null)]
    [InlineData("Rudder trim: L 0.0, amber", null)]
    [InlineData("BAT 1 current: 16 A, green", null)]
    [InlineData("UTC: 16:31:57, green", null)]
    [InlineData("GEN, white; 1A, amber", null)]
    [InlineData("AC 2 B 115, amber", null)]
    [InlineData("Engine 2 igniter: A, green", null)]
    public void A_bare_number_is_caught_anywhere_in_a_line(string line, string? number) =>
        Assert.Equal(number, BareNumber(line));

    // Every page capture names its page by its title (the ECAM page's own class shows in none of them: the display's own class draws
    // the page), as the A350_SD_PAGE keys chose it.
    [Theory]
    [InlineData("eng_apu", 1, "Engine")]
    [InlineData("eng_switched", 1, "Engine")]
    [InlineData("eng_engines", 1, "Engine")]
    [InlineData("hyd_apu", 2, "Hyd")]
    [InlineData("hyd_switched", 2, "Hyd")]
    [InlineData("hyd_engines", 2, "Hyd")]
    [InlineData("eldc_apu", 3, "Elec DC")]
    [InlineData("eldc_switched", 3, "Elec DC")]
    [InlineData("eldc_engines", 3, "Elec DC")]
    [InlineData("eldc_gen1a_fault", 3, "Elec DC")]
    [InlineData("elac_apu", 4, "Elec AC")]
    [InlineData("elac_switched", 4, "Elec AC")]
    [InlineData("elac_engines", 4, "Elec AC")]
    [InlineData("elac_gen1a_fault", 4, "Elec AC")]
    [InlineData("bleed_apu", 5, "Bleed")]
    [InlineData("bleed_switched", 5, "Bleed")]
    [InlineData("bleed_engines", 5, "Bleed")]
    [InlineData("cond_apu", 6, "Cond")]
    [InlineData("cond_switched", 6, "Cond")]
    [InlineData("cond_engines", 6, "Cond")]
    [InlineData("press_apu", 7, "Press")]
    [InlineData("press_switched", 7, "Press")]
    [InlineData("press_engines", 7, "Press")]
    [InlineData("fuel_apu", 8, "Fuel")]
    [InlineData("fuel_switched", 8, "Fuel")]
    [InlineData("fuel_engines", 8, "Fuel")]
    [InlineData("apu_apu", 9, "APU")]
    [InlineData("apu_switched", 9, "APU")]
    [InlineData("apu_engines", 9, "APU")]
    [InlineData("fctl_apu", 10, "F/Ctl")]
    [InlineData("fctl_switched", 10, "F/Ctl")]
    [InlineData("fctl_engines", 10, "F/Ctl")]
    [InlineData("door_apu", 11, "Door")]
    [InlineData("door_switched", 11, "Door")]
    [InlineData("door_engines", 11, "Door")]
    [InlineData("wheel_apu", 12, "Wheel")]
    [InlineData("wheel_switched", 12, "Wheel")]
    [InlineData("wheel_engines", 12, "Wheel")]
    [InlineData("cruise_air", 13, "Cruise")]
    [InlineData("status_switched", 14, "Status")]
    [InlineData("status_gen1a", 14, "Status")]
    [InlineData("video_apu", 16, "Video")]
    [InlineData("video_switched", 16, "Video")]
    [InlineData("video_engines", 16, "Video")]
    public void Every_page_is_named(string fixture, int page, string name)
    {
        var rows = Rows(fixture);
        Assert.Equal(page, A350SdPage.PageOf(rows));
        Assert.Equal(name + " page", A350SdText.Shown(rows, page).Title);
    }

    // No value reaches the pilot as a bare number: every v2 page capture, each read as the page its title names. A gauge's scale numerals
    // (PRESS's three gauges, APU's N and EGT dials, WHEEL's accumulator and brake pressure scales) are marks, never values: the page's table
    // drops a white number inside the gauge's rectangle.
    [Fact]
    public void No_page_has_a_bare_number()
    {
        var files = Directory.GetFiles(A350Fixtures.Dir, "v2_sd_*.json").Select(f => Path.GetFileName(f)).ToList();
        // With the twelve _eng1_only pages and the five ENG start captures, the thirteen _eng2_only pages and engine 1's seven, and the
        // ELEC pages' four with ground power (_ext_avail, _ext_on), and Task 8's nine (DOOR's _1l_open_armed, _1l_fwd_cargo_open,
        // _all_open, _all_armed; F/CTL's, WHEEL's and HYD's _hyd_elec; F/CTL's and WHEEL's _deflected), and F/CTL's _airborne, and of
        // 2026-12-19 the six with MORE pressed or parked after a flight (F/CTL's _more, _engines_more, _airborne_more; WHEEL's _parked,
        // _more, _engines_more), and of 2026-12-20 the A350-1000's five WHEEL pages (_1000_hot, _1000_hot_more, _1000_engines,
        // _1000_engines_more, _1000_green_only), and of 2026-12-20 the seven in cruise (the A350-1000 at FL340: CRUISE, ENG, CAB PRESS,
        // FUEL, WHEEL, and STATUS pressed with nothing to show, over CRUISE and drawing NORMAL), and of 2026-12-21 the A350-1000's COND
        // page at the stand with the packs off (_cond_stand: the cabin by zones), and of 2026-12-24 DOOR in flight (_door_air), and of
        // 2026-12-25 the seven with failures set at the gate (_fctl_all_computers_failed, _status_inop_both_columns, _prim_reset_answered,
        // _hyd_both_failed, _hyd_wheel_on_line, _hyd_scrolled, _limitations_all_prims_failed), and the twenty of A350SdGaugesTests
        // (four WHEEL pages of the flight of 2026-12-24, the rest set at the gate on 2026-12-25), and of 2026-12-26 ENG with igniters
        // firing (_eng1relight2, a relight in the air; _eng_start2_b), STATUS with an engine shut down (_status_eng1off) and ELEC AC with
        // the RAT out (_elac_rat_out; turning in flight, _elac_rat_flight), and the ash cloud's flight: a procedure opened from ABN PROC
        // (_ashproc, _proc_deactivate), and of 2026-12-28 WHEEL's two of the A350-1000's flight to Vienna (_1000_cruise, _1000_final).
        Assert.Equal(153, files.Count);
        var bare = new List<string>();
        foreach (var file in files)
        {
            var (page, lines) = AsTheWindowReads(file!);
            foreach (var line in lines)
                if (BareNumber(line) is { } number)
                    bare.Add($"{file}, {A350SdText.PageName(page)} page: {number} (\"{line}\")");
        }
        Assert.True(bare.Count == 0, "Bare numbers:\n" + string.Join("\n", bare));
    }

    // Task 6 fix round 1 (finding 3): a figure no table names is left out of its page's line (A350SdPage, its Named step). Over every
    // v2_sd_* fixture, the figures so left out, by fixture, page, text, colour and place: none. Every figure the captures draw is named by
    // a table or read as part of the word before it ("EXT 1"), so nothing a sighted pilot sees on these pages was dropped by that step.
    // A figure listed here would be content lost: it must be named in a table or reported as owed, never dropped unnoticed.
    [Fact]
    public void No_figure_on_any_captured_page_is_left_unnamed()
    {
        var left = new List<string>();
        foreach (var file in Directory.GetFiles(A350Fixtures.Dir, "v2_sd_*.json").Select(f => Path.GetFileName(f)!).Order())
        {
            using var unnamed = A350SdPage.WatchUnnamed();
            AsTheWindowReads(file);
            left.AddRange(unnamed.Seen.Select(s => $"{file}: {s}"));
        }
        Assert.Equal(Array.Empty<string>(), left);
    }

    // Review focus: two values at one height with labels on both sides. Each value takes its own column's label, and a label serves one
    // value: COND's forward cargo value right of its CRG, the bulk one under BULK with the aft hold's CRG (no value) left of it; PRESS's
    // DELTA P and CAB ALT values on one row and the two AUTO modes each left of its own label; WHEEL's brakes with an accumulator's name
    // drawn 8 px right of brakes 1, 3, 5 and 7.
    [Fact]
    public void A_label_is_used_by_one_value_only()
    {
        var cond = Page("cond_apu", 6);
        Assert.Contains("Forward cargo temperature: 12 °C, green", cond);
        Assert.Contains("Bulk cargo temperature: 14 °C, green", cond);
        Assert.Contains("CRG, white", cond);   // the aft hold's label, no value under it: read as drawn
        Assert.Single(cond, l => l.StartsWith("Forward cargo temperature: ", StringComparison.Ordinal));
        Assert.Single(cond, l => l.StartsWith("Bulk cargo temperature: ", StringComparison.Ordinal));

        var press = Page("press_apu", 7);
        Assert.Contains("Delta P: 0.0 PSI, green", press);
        Assert.Contains("Cabin altitude: -10 FT, green", press);
        Assert.Contains("Cabin altitude mode: AUTO, green", press);
        Assert.Contains("Cabin vertical speed mode: AUTO, green", press);

        var wheel = Page("wheel_apu", 12);
        Assert.Contains("Brake 1 temperature: 15 °C, green", wheel);
        Assert.Contains("Brake 3 temperature: 15 °C, green", wheel);
        Assert.Contains("Brake 5 temperature: 20 °C, green", wheel);
        Assert.Contains("Brake 7 temperature: 20 °C, green", wheel);
        Assert.Equal(2, wheel.Count(l => l == "Y ACCU, green"));
        Assert.Equal(2, wheel.Count(l => l == "G ACCU, green"));

        // Fix round 1 (review finding 1): ELEC AC's bus bars. Each bus draws "115" over its name and "230" under it, always those
        // figures, coloured as the bus: each bar is named by the bus as drawn and its figure, never "bus: 115" twice under one name.
        var ac = Page("elac_switched", 4);
        Assert.Contains("AC EMER 1 115, green", ac);
        Assert.Contains("AC EMER 1 230, green", ac);
        Assert.Contains("AC 1 A 115, green", ac);
        Assert.Contains("AC 2 B 115, amber", ac);
        Assert.Contains("AC 2 B 230, amber", ac);
        Assert.Contains("AC 2 A 230, amber", ac);
        Assert.DoesNotContain(ac, l => l.Contains(" bus", StringComparison.Ordinal) || l.StartsWith("AC 2 B,", StringComparison.Ordinal));
        Assert.Single(ac, l => l.StartsWith("AC EMER 2 230", StringComparison.Ordinal));

        // On every page capture, a label names one value only.
        var repeated = new List<string>();
        foreach (var file in Directory.GetFiles(A350Fixtures.Dir, "v2_sd_*.json").Select(f => Path.GetFileName(f)))
        {
            var rows = A350SdPage.PageRows(A350Fixtures.OwnOf(file, "EWD")!);
            var lines = A350SdPage.Read(rows, A350SdPage.PageOf(rows) ?? 0);
            // STATUS's inoperative systems are a list under each phase, so its phases stand on many rows.
            var names = lines.Where(l => l.Contains(": ", StringComparison.Ordinal) && !l.StartsWith("ALL PHASES: ", StringComparison.Ordinal)
                    && !l.StartsWith("APPR & LDG: ", StringComparison.Ordinal)).Select(l => l[..l.IndexOf(": ", StringComparison.Ordinal)]);
            repeated.AddRange(names.GroupBy(n => n).Where(g => g.Count() > 1).Select(g => $"{file}: {g.Key} ×{g.Count()}"));
        }
        Assert.True(repeated.Count == 0, "Labels used twice:\n" + string.Join("\n", repeated));
    }

    // A value drawn with a decimal reads with a point whatever the PC's culture.
    [Fact]
    public void A_page_with_decimals_reads_the_same_in_a_comma_culture()
    {
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            var eng = Page("eng_engines", 1);
            Assert.Contains("Engine 1 N2: 57.9 %, green", eng);
            Assert.Contains("Engine 2 oil quantity: 17.3 QT, green", eng);
            Assert.Contains("Engine 1 vibration N1: 0.1, green", eng);
            Assert.Contains("Delta P: 0.0 PSI, green", Page("press_engines", 7));
            Assert.Contains("Pitch trim: 5.7 UP, green", Page("fctl_engines", 10));
        }
        finally { CultureInfo.CurrentCulture = culture; }
    }

    /// <summary>A v2 capture's unit draw (<see cref="Unit(string)"/>) with its page title, on the engine and warning display, drawn as
    /// <paramref name="title"/>.</summary>
    internal static A350DrawCapture Retitled(string fixture, string title)
    {
        var unit = Unit(fixture);
        int ewd = unit.Displays!.Single(d => d.Class == A350Ewd.EngineWarningClass).Ptr;
        return unit with
        {
            Texts = unit.Texts.Select(t => t.Display == ewd && t.X < 120 && Math.Abs(t.Y - 307) <= 8 && t.Text.Trim().Length > 0 ? t with { Text = title } : t).ToList(),
        };
    }

    /// <summary>A v2 capture's unit draw showing the C/B page as 2.0.0 draws it (measured at OMDB, 2026-12-24): its title "CB" drawn
    /// twice, and one amber "CB" in the middle of the empty page.</summary>
    private static A350DrawCapture CircuitBreakers()
    {
        var unit = Unit("eng_engines");
        int ewd = unit.Displays!.Single(d => d.Class == A350Ewd.EngineWarningClass).Ptr;
        var page = A350DrawLayout.SystemPage;
        DrawnText Text(string text, float x, float y, A350Rgba colour) => new(text, x, y, x, y, 0, colour) { Display = ewd };
        return unit with
        {
            Texts = unit.Texts.Where(t => t.Display != ewd || !page.Contains(t.X, t.Y)).Concat(new[]
            {
                Text("CB", 31, 307, White), Text("CB", 404, 512, Amber), Text("CB", 31, 307, White),
            }).ToList(),
        };
    }

    private static readonly A350Rgba White = new(1, 1, 1, 1), Amber = new(1, 0.6f, 0, 1), Cyan = new(0.4f, 0.859f, 1, 1);

    /// <summary>A unit draw with the ALL key's page menu over its permanent data, in the display's own coordinates as 2.0.0 draws it
    /// (measured at OMDB, 2026-12-24): fourteen white labels in two rows, the current page's in a cyan box (<paramref name="current"/>;
    /// null: no box).</summary>
    internal static A350DrawCapture WithPageMenu(A350DrawCapture unit, string? current)
    {
        int ewd = unit.Displays!.Single(d => d.Class == A350Ewd.EngineWarningClass).Ptr;
        var labels = new (string Text, float X, float Y)[]
        {
            ("ENG", 54, 951), ("DOOR", 143, 951), ("WHEEL", 229, 951), ("FUEL", 331, 951), ("EL/AC", 418, 951), ("EL/DC", 511, 951),
            ("HYD", 621, 951), ("F/CTL", 701, 951), ("APU", 54, 982), ("BLEED", 136, 982), ("COND", 237, 982), ("PRESS", 327, 982),
            ("VIDEO", 418, 982), ("C/B", 525, 982),
        };
        var shapes = new List<DrawnShape>
        {
            new("fill", 32, 926, 785, 989, 0, new(0.235f, 0.29f, 0.329f, 1)) { Display = ewd },
            new("stroke", 30, 924, 787, 991, 0, new(0.776f, 0.851f, 0.859f, 1)) { Display = ewd },
        };
        if (labels.FirstOrDefault(l => l.Text == current) is { Text: not null } on)
            shapes.Add(new("stroke", on.X - 24, on.Y - 27, on.X + 74, on.Y + 8, 0, Cyan) { Display = ewd });
        return unit with
        {
            Texts = unit.Texts.Concat(labels.Select(l => new DrawnText(l.Text, l.X, l.Y, l.X, l.Y, 0, White) { Display = ewd })).ToList(),
            Shapes = (unit.Shapes ?? Array.Empty<DrawnShape>()).Concat(shapes).ToList(),
        };
    }

    // The C/B page (INI_ECAM_ACTIVE_PAGE 15), which the ECP's ALL key steps to after VIDEO (live at OMDB, 2026-12-24): iniBuilds draws
    // its title and one amber "CB", read as drawn; the window's page comes from the draw, so a lagging variable changes nothing.
    [Theory]
    [InlineData(15, "C/B page")]
    [InlineData(16, "C/B page")]
    [InlineData(14, "Status page, showing the C/B page")]
    public void The_cb_page_reads_its_one_text(double variable, string head)
    {
        var unit = CircuitBreakers();
        var rows = A350Ewd.Read(unit).SystemDisplay;
        Assert.Equal(15, A350SdPage.PageOf(rows));
        Assert.Equal("C/B", A350SdText.PageName(15));
        Assert.Equal(new[] { head, "CB, amber", "Permanent data:" },
            A350SdText.Build(unit, A350SdText.PageToRead(rows, variable)!.Value).Split("\r\n").Take(3));
    }

    private const string MenuPages = "Page menu: ENG, DOOR, WHEEL, FUEL, EL/AC, EL/DC, HYD, F/CTL, APU, BLEED, COND, PRESS, VIDEO, C/B";

    // For a few seconds after ALL the SD draws a menu of its pages over the permanent data (live at OMDB, 2026-12-24): one line of its
    // own with the page it stands on, and the permanent data only what the menu leaves in sight (it covers the first row whole, and the
    // second and UTC up to C/B's end; the fuel on board and the CG's figure stand clear of it).
    [Theory]
    [InlineData("F/CTL", MenuPages + "; on F/CTL")]
    [InlineData("C/B", MenuPages + "; on C/B")]
    [InlineData(null, MenuPages)]
    public void The_page_menu_is_a_line_of_its_own_and_the_permanent_data_stay_clean(string? current, string menu)
    {
        var plain = Unit("fctl_engines");
        var before = A350SdText.Build(plain, 10).Split("\r\n");
        var lines = A350SdText.Build(WithPageMenu(plain, current), 10).Split("\r\n");
        int permanent = Array.IndexOf(before, "Permanent data:");
        Assert.Equal(before.Take(permanent), lines.Take(permanent));
        Assert.Equal(new[] { menu, "Permanent data:" }, lines.Skip(permanent).Take(2));
        Assert.Equal(before.Skip(permanent + 1).Where(l => l.StartsWith("Gross weight CG", StringComparison.Ordinal)
            || l.StartsWith("Fuel on board", StringComparison.Ordinal)), lines.Skip(permanent + 2));
        Assert.Equal(permanent + 4, lines.Length);
    }

    // The gross weight read-out (output W) asks the figure, not the line: the draw still holds it under the menu, so it keeps its answer.
    [Fact]
    public void The_gross_weight_is_answered_while_the_page_menu_is_up()
    {
        static string Said(A350DrawCapture unit) => A350Hotkeys.GrossWeight(A350SdPage.ReadPermanentData(
            A350Ewd.OwnPermanentData(A350UnitSplit.Split(unit).First(p => p.Display.Class == A350Ewd.EngineWarningClass).Own)), pounds: false);
        var plain = Unit("fctl_engines");
        Assert.StartsWith("Gross weight 1", Said(plain));
        Assert.Equal(Said(plain), Said(WithPageMenu(plain, "F/CTL")));
    }

    // Fix round 1 (review finding 2): a draw whose title names no page the reader has a table for (a page never seen; CRUISE until
    // 2026-12-20, C/B until 2026-12-24) is refused in words, named by its title as drawn, whatever the page variable says: never read
    // through STATUS's empty table (every value a bare number) nor through the lagging variable's page.
    [Theory]
    [InlineData("SEATS", 14, "Status page, showing the SEATS page")]
    [InlineData("SEATS", 1, "SEATS page")]
    [InlineData("SEATS", 8, "SEATS page")]
    [InlineData("OVHD{PNL", 14, "Status page, showing the OVHD PNL page")]
    [InlineData("OVHD{PNL", 3, "OVHD PNL page")]
    public void A_page_with_an_unknown_title_is_refused_whatever_the_variable(string title, double variable, string head)
    {
        var lines = A350SdText.Build(Retitled("eng_engines", title), variable).Split("\r\n");
        Assert.Equal(head, lines[0]);
        Assert.Equal(A350MfdPage.NotReadableYet, lines[1]);
        Assert.Equal("Permanent data:", lines[2]);
        Assert.Null(A350SdPage.PageOf(A350Ewd.Read(Retitled("eng_engines", title)).SystemDisplay));
    }

    // Fix round 1 (review finding 4): an item's number stands in for its name only when the number is what is drawn; anything else in
    // its place (an amber XX, no data) reads with the name as its label, never as "Pack 1, amber", a pack fault.
    [Fact]
    public void A_name_stands_for_its_number_only()
    {
        Assert.Contains("Pack 1, green", Page("bleed_apu", 5));
        var rows = Rows("bleed_apu").Select(r => (IReadOnlyList<DrawnCell>)r.Select(c =>
            c.Text == "1" && Math.Abs(c.X - 297) <= 3 && Math.Abs(c.Y - 407) <= 3 ? c with { Text = "XX", Colour = "amber" } : c).ToList()).ToList();
        var lines = A350SdPage.Read(rows, 5);
        Assert.Contains("Pack 1: XX, amber", lines);
        Assert.DoesNotContain("Pack 1, amber", lines);
    }

    // Fix round 1 (review finding 5): COND's amber H (hot air 1 off) over a temperature reads with that temperature's name, as drawn.
    [Fact]
    public void Each_cond_h_reads_with_the_temperature_under_it()
    {
        var lines = Page("cond_switched", 6);
        Assert.Contains("Cockpit: H, amber", lines);
        Assert.Equal(Enumerable.Range(1, 7).Select(n => $"Cabin zone {n}: H, amber"),
            lines.Where(l => Regex.IsMatch(l, @"^Cabin zone \d: H")));
        Assert.Contains("Forward cargo: H, amber", lines);
        Assert.DoesNotContain("H, amber", lines);
    }

    // A page number with no table (0, 17) is refused in words, never read as bare numbers. CRUISE (13) had none until its 2.0.0 capture
    // (v2_sd_cruise_air, 2026-12-20), C/B (15) until 2026-12-24.
    [Fact]
    public void A_page_with_no_table_is_refused_in_words()
    {
        Assert.Equal(new[] { A350MfdPage.NotReadableYet }, A350SdPage.Read(Rows("eng_engines"), 0));
        Assert.Equal(new[] { A350MfdPage.NotReadableYet }, A350SdPage.Read(Array.Empty<IReadOnlyList<DrawnCell>>(), 17));
    }

    [Fact]
    public void The_permanent_data_line_names_each_value()
    {
        // "FLT" is drawn as text left of the flight time: the caption its field already names.
        Assert.Equal(new[]
        {
            "TAT: +3 °C, green", "Flight time: 00:00, green", "Gross weight: 151600 KG, green",
            "SAT: +3 °C, green", "Gross weight CG: 26.4 %, green", "UTC: 04:02:42, green", "Fuel on board: 11600 KG, green",
        }, A350SdPage.ReadPermanentData(A350Ewd.Read(A350DarkTests.UnitOf("v2_ewd_alerts_3.json")).PermanentData));
    }

    // The SD's CRUISE page, INI_ECAM_ACTIVE_PAGE 13 (it has no ECP key): 1.2.8 live at FL400 (2026-10-28); 2.0.0 the owner's
    // A350-1000 at FL340 (v2_sd_cruise_air, 2026-12-20, drawn by itself in cruise). FF and FU per engine, (FOB + FU) - BLOCK, the
    // landing elevation, the cabin modes, delta P (drawn "7" "." "0", read as one figure), cabin altitude and V/S, and COND's
    // temperatures (the cabin's range read as COND reads it, its TO white); the section titles as drawn; no bare figure.
    [Fact]
    public void The_cruise_page_names_every_value()
    {
        Assert.Equal("Cruise", A350SdText.PageName(13));
        Assert.Equal(new[]
        {
            "FUEL, white",
            "Engine 1 fuel flow: 3760 KG/H, green", "Engine 2 fuel flow: 3760 KG/H, green",
            "Engine 1 fuel used: 3550 KG, green", "Engine 2 fuel used: 3550 KG, green",
            "FOB plus fuel used minus block: 0 KG, green",
            "CAB PRESS, white",
            "Landing elevation: 200 FT, green",
            "Cabin altitude mode: AUTO, green", "Cabin vertical speed mode: AUTO, green",
            "Delta P: 7.0 PSI, green", "Cabin altitude: 6820 FT, green", "Cabin vertical speed: 0 FT/MIN, green",
            "COND, white",
            "Cabin temperature: 20 TO 21 °C, green", "Cockpit temperature: 20 °C, green",
            "Forward cargo temperature: 11 °C, green", "Aft cargo temperature: 14 °C, green",
        }, Page("cruise_air", 13));
    }

    // A figure drawn as its whole part, a lone dot and its tenths joins only when all three stand together in one colour: the dot moved
    // away, or the tenths in another colour, leaves the old reading (the dot dropped, the digits apart), never a figure made up.
    [Fact]
    public void A_figure_drawn_in_three_parts_joins_only_when_they_stand_together()
    {
        IReadOnlyList<IReadOnlyList<DrawnCell>> Moved(Func<DrawnCell, DrawnCell> change) =>
            Rows("cruise_air").Select(r => (IReadOnlyList<DrawnCell>)r.Select(change).ToList()).ToList();
        bool IsTenths(DrawnCell c) => c.Text == "0" && Math.Abs(c.X - 114) <= 1 && Math.Abs(c.Y - 659) <= 1;
        Assert.Contains("Delta P: 7.0 PSI, green", A350SdPage.Read(Rows("cruise_air"), 13));
        var amber = A350SdPage.Read(Moved(c => IsTenths(c) ? c with { Colour = "amber" } : c), 13);
        Assert.DoesNotContain(amber, l => l.StartsWith("Delta P: 7.0", StringComparison.Ordinal));
        var dotAway = A350SdPage.Read(Moved(c => c.Text == "." && Math.Abs(c.Y - 659) <= 1 ? c with { X = c.X - 30 } : c), 13);
        Assert.DoesNotContain(dotAway, l => l.StartsWith("Delta P: 7.0", StringComparison.Ordinal));
    }

    // Comma culture: the joined figure keeps its dot (it is the drawn text, never parsed or formatted).
    [Fact]
    public void The_cruise_pages_delta_p_keeps_its_dot_in_a_comma_culture()
    {
        var saved = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
            Assert.Contains("Delta P: 7.0 PSI, green", Page("cruise_air", 13));
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = saved; }
    }

    // Live, refuelling on the stand once the ADIRS had aligned (2026-10-28, 1.2.8): the ISA deviation drawn under SAT, its "ISA"
    // caption drawn as text at the left edge, was read as two lines ("ISA, white" then "+13, green"). 2.0.0, paused at the top of
    // descent (flight 2, 2026-12-18): the same line.
    [Fact]
    public void The_isa_deviation_reads_as_one_named_value()
    {
        var lines = A350SdPage.ReadPermanentData(A350Ewd.Read(A350DarkTests.UnitOf("v2_unit_center_upper_tod.json")).PermanentData);
        Assert.Contains("ISA: -4 °C, green", lines);
        Assert.DoesNotContain("ISA, white", lines);
        Assert.DoesNotContain("-4, green", lines);
        Assert.True(lines.ToList().IndexOf("ISA: -4 °C, green") > lines.ToList().IndexOf("SAT: -34 °C, green"), "under SAT");
    }

    // Battery 1 switched off: "OFF" drawn in place of its values, under its label (amber then).
    [Fact]
    public void Dc_page_names_a_battery_that_is_off()
    {
        var p = Page("eldc_switched", 3);
        Assert.Contains("BAT 1: OFF, white", p);
        Assert.Contains("BAT 1, amber", p);
        Assert.DoesNotContain("OFF, white", p);
        Assert.DoesNotContain(p, l => l.StartsWith("BAT 1 voltage", StringComparison.Ordinal));
    }

    // GEN 1A failed and switched off: "OFF" drawn in place of its load and voltage.
    [Fact]
    public void Ac_page_names_a_generator_that_is_off()
    {
        var p = Page("elac_gen1a_fault", 4);
        Assert.Contains("Generator 1A: OFF, white", p);
        Assert.DoesNotContain("OFF, white", p);
        Assert.Contains("Generator 1B load: 82 %, green", p);
    }

    [Fact]
    public void Ac_page_names_external_power()
    {
        var p = Page("elac_ext_on", 4);
        Assert.Contains("EXT 1 voltage: 114 V, green", p);
        Assert.Contains("EXT 1 frequency: 400 HZ, green", p);
        Assert.Contains("EXT 2 voltage: 116 V, green", p);
        Assert.Contains("EXT 2 frequency: 401 HZ, green", p);
    }

    [Fact]
    public void Door_page_reads_the_doors_then_the_oxygen_column()
    {
        var p = Page("door_apu", 11).ToList();
        // Each door's number is drawn in its symbol, coloured as the door: its state is the symbol's, so the number alone is a
        // caption, not a value.
        Assert.DoesNotContain(p, l => Regex.IsMatch(l, @"^Door \d[LR]: \d, "));
        Assert.Equal(new[] { "CAPT, white", "Captain oxygen pressure: 1884 PSI, green", "F/O, white",
            "First officer oxygen pressure: 1862 PSI, green", "Rain repellent level: NORM, green" },
            p.SkipWhile(l => l != "CAPT, white"));
    }

    [Fact]
    public void Engine_page_names_both_engines_values_with_units()
    {
        var p = Page("eng_apu", 1);
        Assert.Contains("Engine 1 fuel flow: XX KG/H, amber", p);
        Assert.Contains("Engine 2 N2: XX %, amber", p);
        Assert.Contains("Engine 1 oil quantity: XX QT, amber", p);
        Assert.Contains("Engine 2 oil temperature: XX °C, amber", p);
        Assert.Contains("Engine 1 oil pressure: XX PSI, amber", p);
        Assert.Contains("Engine 2 vibration N3: XX, amber", p);
        Assert.DoesNotContain(p, l => l.StartsWith("KG/H", StringComparison.Ordinal));   // the unit is read with the values
        Assert.DoesNotContain(p, l => l.StartsWith("FF", StringComparison.Ordinal) || l.StartsWith("OIL", StringComparison.Ordinal));
    }

    // Both engines at idle (moved from A350EngineDisplayTests, 1.2.8's ctr_eng2_running).
    [Fact]
    public void The_eng_page_reads_both_engines_numbers()
    {
        var p = Page("eng_engines", 1);
        Assert.Contains("Engine 1 fuel flow: 790 KG/H, green", p);
        Assert.Contains("Engine 2 fuel flow: 780 KG/H, green", p);
        Assert.Contains("Engine 2 N2: 58.2 %, green", p);
        Assert.Contains("Engine 2 N3: 64.6 %, green", p);
        Assert.Contains("Engine 2 oil quantity: 17.3 QT, green", p);
        Assert.Contains("Engine 1 oil temperature: 114 °C, green", p);
        Assert.Contains("Engine 2 oil pressure: 123 PSI, green", p);
        Assert.Contains("Engine 2 vibration N2: 0.2, green", p);
    }

    [Fact]
    public void Hyd_page_names_system_pressures()
    {
        var p = Page("hyd_apu", 2);
        Assert.Contains("Green system pressure: 0 PSI, amber", p);
        Assert.Contains("Yellow system pressure: 0 PSI, amber", p);
        Assert.Contains("GREEN, amber", p);
        Assert.Contains("ELEC, white", p);
        Assert.Contains("Engine 1, amber", p);   // the engine's number, its colour the engine's state
        Assert.Contains("Green system pressure: 5000 PSI, green", Page("hyd_engines", 2));
    }

    [Fact]
    public void Dc_page_names_each_battery_and_tr()
    {
        var p = Page("eldc_apu", 3);
        Assert.Contains("BAT 1, white", p);
        Assert.Contains("BAT EMER 1, white", p);
        Assert.Contains("BAT 1 voltage: 27 V, green", p);
        Assert.Contains("BAT EMER 1 current: 16 A, green", p);
        Assert.Contains("BAT 2 current: 8 A, green", p);
        Assert.Contains("TR EMER 2 voltage: 29 V, green", p);
        Assert.Contains("TR 2 current: 32 A, green", p);
        Assert.Contains("DC 1, green", p);
        Assert.Contains("DC EMER 1, green", p);
        Assert.Contains("TR 2 voltage: 0 V, amber", Page("eldc_switched", 3));
    }

    [Fact]
    public void Ac_page_names_buses_and_generators()
    {
        var p = Page("elac_apu", 4);
        Assert.Contains("AC EMER 1 115, green", p);   // fix round 1: a bus bar is named by its bus and figure
        Assert.Contains("AC 2 A 230, green", p);
        Assert.Contains("Generator 1B load: 0 %, green", p);
        Assert.Contains("Generator 2A voltage: 0 V, amber", p);
        Assert.Contains("APU generator load: 84 %, green", p);
        Assert.Contains("APU generator voltage: 232 V, green", p);
        Assert.Contains("APU generator frequency: 401 HZ, green", p);
        Assert.Contains("GALLEY SHED, white", Page("elac_switched", 4));
        Assert.Contains("AC 1 A 115, green", Page("elac_engines", 4));
        // Fix round 1 named the bare "1" beside SLATS "Slats: 1"; it is slat system 1's box (2026-12-19, rule A350-38).
        Assert.Contains("Slats systems: 1 green, X amber", A350SdEngPageTests.Body("fctl_switched", 10));
    }

    [Fact]
    public void Bleed_page_names_packs_and_engine_bleeds()
    {
        var p = Page("bleed_apu", 5);
        Assert.Contains("Pack 1 outlet temperature: 12 °C, green", p);
        Assert.Contains("Pack 2 compressor outlet temperature: 199 °C, green", p);
        Assert.Contains("Engine 1 bleed pressure: 44 PSI, green", p);
        Assert.Contains("Engine 2 bleed temperature: 0 °C, green", p);
        Assert.Contains("Pack 1, green", p);
        var switched = Page("bleed_switched", 5);
        Assert.Contains("Pack 1, amber", switched);
        Assert.Contains("Pack 2 controllers: 1, green; 2, amber", switched);
    }

    [Fact]
    public void Cond_page_names_zones()
    {
        var p = Page("cond_apu", 6);
        Assert.Contains("Cockpit temperature: 20 °C, green", p);
        Assert.Contains("Cabin temperature: 20 TO 20 °C, green", p);
        Assert.Contains("Forward cargo temperature: 12 °C, green", p);
        Assert.Contains("Bulk cargo temperature: 14 °C, green", p);
        Assert.Contains("Avionics: VENT, green", p);
        Assert.Contains("MORE, grey", p);
        // Hot air 1 off: the cabin's zones each read on their own, numbered from the front.
        var zones = Page("cond_switched", 6);
        Assert.Contains("Cockpit temperature: 18 °C, green", zones);
        Assert.Equal(Enumerable.Range(1, 7).Select(n => $"Cabin zone {n} temperature: 18 °C, green"),
            zones.Where(l => Regex.IsMatch(l, @"^Cabin zone \d temperature: ")));
        Assert.Contains("Avionics: VENT, amber", zones);
    }

    [Fact]
    public void Cab_press_page_names_its_gauges()
    {
        var p = Page("press_apu", 7);
        Assert.Contains("Landing elevation: 0 FT, green", p);
        Assert.Contains("Delta P: 0.0 PSI, green", p);
        Assert.Contains("Cabin altitude: -10 FT, green", p);
        Assert.Contains("Cabin vertical speed: 0 FT/MIN, green", p);
        Assert.Contains("Pressurization system: SYS 1, green", p);
        Assert.Contains("Pack 1, green", p);
        Assert.Contains("Cabin altitude mode: AUTO, green", Page("press_engines", 7));
    }

    [Fact]
    public void Fuel_page_names_quantities_in_the_drawn_unit()
    {
        var p = Page("fuel_apu", 8);
        Assert.Contains("FOB plus fuel used minus block: XX KG, amber", p);
        Assert.Contains("Engine 1 fuel used: 0 KG, green", p);
        Assert.Contains("Center tank: 100 KG, green", p);
        Assert.Contains("Right tank temperature: 3 °C, green", p);
        Assert.Contains("All engines fuel flow: XX KG/MIN, amber", p);
        var engines = Page("fuel_engines", 8);
        Assert.Contains("Total fuel used: 300 KG, green", engines);
        Assert.Contains("All engines fuel flow: 30 KG/MIN, green", engines);
        Assert.Contains("Engine 2, white", engines);
    }

    [Fact]
    public void Apu_page_names_its_values()
    {
        Assert.Equal(new[] { "APU bleed pressure: 0 PSI, green", "APU fuel used: 0 KG, green", "APU N: 0 %, green", "APU EGT: 0 °C, green" },
            Page("apu_engines", 9));
        Assert.Equal(new[]
        {
            "AVAIL, green", "APU generator load: 84 %, green", "APU generator voltage: 232 V, green",
            "APU generator frequency: 401 HZ, green", "APU bleed pressure: 44 PSI, green", "APU fuel used: 20 KG, green",
            "APU N: 102 %, green", "APU EGT: 505 °C, green",
        }, Page("apu_apu", 9));
    }

    [Fact]
    public void Fctl_page_names_trims()
    {
        var p = Page("fctl_apu", 10);
        Assert.Contains("Rudder trim: 0.0, cyan", p);
        Assert.Contains("Pitch trim: 1.0 UP, green", p);
        Assert.DoesNotContain(p, l => l.StartsWith("TRIM", StringComparison.Ordinal) || l.StartsWith("d,", StringComparison.Ordinal));
    }

    [Fact(Skip = "needs a 2.0.0 capture: F/CTL with no spoiler data")]
    public void Fctl_page_names_spoilers_without_data()
    {
        var p = Page("fctl_no_data", 10);
        Assert.Contains("Left spoiler 7: X, amber", p);
        Assert.Contains("Right spoiler 2: X, amber", p);
    }

    // All six flight control computers failed on the stand (OTHH, 2026-12-25): the trim's figure is an amber XX drawn left of the figure's
    // place, read as a bare "XX" before.
    [Fact]
    public void Fctl_page_names_the_pitch_trim_without_a_figure()
    {
        var p = Page("fctl_all_computers_failed", 10);
        Assert.Contains("Pitch trim: XX, amber", p);
        Assert.Contains("BKUP CTL ACTIVE, green", p);
        Assert.DoesNotContain("XX, amber", p);
    }

    // The same failures' STATUS: eight systems under APPR & LDG's column and twelve under ALL PHASES, then the page's prompt, whose x is
    // within the right column's: it read "APPR & LDG: PRESS STS FOR NEXT STATUS PAGE, black".
    [Fact]
    public void Status_pages_prompt_is_no_inoperative_system()
    {
        var p = Page("status_inop_both_columns", 14);
        Assert.Contains("ALL PHASES: SEC 1+2+3, amber", p);
        Assert.Contains("APPR & LDG: GND SPLRs, amber", p);
        Assert.Equal("PRESS STS FOR NEXT STATUS PAGE", p[^1]);
        Assert.DoesNotContain(p, l => l.StartsWith("APPR & LDG: PRESS", StringComparison.Ordinal));
    }

    [Fact]
    public void Door_page_names_doors_slides_and_oxygen()
    {
        var p = Page("door_switched", 11);
        Assert.Contains("Door 1L slide: XX, amber", p);
        Assert.Contains("Door 4R: X, amber", p);
        Assert.Contains("Forward cargo door: X, amber", p);
        Assert.Contains("Bulk cargo door: X, amber", p);
        Assert.Contains("Avionics door: X, amber", p);
        Assert.Contains("Escape hatch: X, amber", p);
        Assert.Contains("Captain oxygen pressure: 1884 PSI, green", p);
        Assert.Contains("First officer oxygen pressure: 1862 PSI, green", p);
        Assert.Contains("Rain repellent level: NORM, green", p);
        Assert.Contains("Door 2R slide: SLIDE, white", Page("door_engines", 11));
    }

    [Fact]
    public void Wheel_page_names_brake_temperatures()
    {
        var p = Page("wheel_apu", 12);
        Assert.Contains("Brake 1 temperature: 15 °C, green", p);
        Assert.Contains("Brake 2 temperature: 10 °C, green", p);
        Assert.Contains("Brake 8 temperature: 20 °C, green", p);
        Assert.Contains("Y ACCU, white", p);
        Assert.Equal(8, p.Count(l => l.StartsWith("Brake ", StringComparison.Ordinal)));
    }

    // STATUS: under the ALL PHASES and APPR & LDG headings two columns, read column by column, each item with its column's heading.
    [Fact]
    public void Status_page_reads_each_item_with_its_column()
    {
        Assert.Equal(new[] { "STATUS, white", "INOP SYS, white", "ALL PHASES: GEN 1A, amber" }, Page("status_gen1a", 14));
    }

    // A STATUS page with no INOP SYS columns reads as drawn: LIMITATIONS, INFO and its lines, then INOP SYS.
    [Fact]
    public void Status_page_reads_info_as_drawn()
    {
        var p = Page("status_switched", 14);
        Assert.Equal(new[] { "STATUS, white", "LIMITATIONS, cyan", "INFO, white", "CABIN TEMP REGUL DEGRADED, green" }, p.Take(4));
        Assert.Contains("INOP SYS, white", p);
        Assert.True(p.ToList().IndexOf("FWD BRK LOST, green") < p.ToList().IndexOf("INOP SYS, white"));
    }

    // Review 2026-10-28: the columns ran on to the next centred white heading, so a line below them read as an item of
    // one ("APPR & LDG: PRESS STS FOR NEXT STATUS PAGE", the multi-page STATUS's footer). Only a line aligned with a
    // column's items is one of its items; anything else ends the columns and reads as drawn. The prompt itself is read with no
    // colour word, whatever colour it is drawn in (the owner, 2026-12-20, check 33); a line of another text keeps its colour.
    [Theory]
    [InlineData(150f, "cyan", "PRESS STS FOR NEXT STATUS PAGE")]
    [InlineData(250f, "white", "PRESS STS FOR NEXT STATUS PAGE")]
    [InlineData(250f, "black", "PRESS STS FOR NEXT STATUS PAGE")]
    public void A_line_not_aligned_with_the_columns_ends_them(float x, string colour, string reads)
    {
        var rows = Rows("status_gen1a").Append(new[] { new DrawnCell("PRESS STS FOR NEXT STATUS PAGE", colour, x, 560) }).ToList();
        var lines = A350SdPage.Read(rows, 14);
        Assert.Contains(reads, lines);
        Assert.DoesNotContain(lines, l => l.StartsWith("PRESS STS FOR NEXT STATUS PAGE,", StringComparison.Ordinal));
        Assert.Contains("ALL PHASES: GEN 1A, amber", lines);
        var other = Rows("status_gen1a").Append(new[] { new DrawnCell("DISPLAYED ON NEXT STATUS PAGE...", colour, x, 560) }).ToList();
        Assert.Contains($"DISPLAYED ON NEXT STATUS PAGE..., {colour}", A350SdPage.Read(other, 14));
    }

    // Live 2026-12-26 (UAE841), engine 1 shut down in flight: INFO's line, INOP SYS's two columns, the alerts for the landing.
    [Fact]
    public void Status_page_reads_info_then_both_columns()
    {
        Assert.Equal(new[]
        {
            "STATUS, white", "INFO, white", "ON DRY RWY ONLY : LDG DIST AFFECTED < 15%, green", "INOP SYS, white",
            "ALL PHASES: GEN 1A+1B, amber", "ALL PHASES: PACK 1, amber", "APPR & LDG: BTV, amber", "APPR & LDG: GA SOFT, amber",
            "ALERTS IMPACTING LDG PERF, white", "ENG 1 SHUTDOWN, white",
        }, Page("status_eng1off", 14));
    }

    [Fact]
    public void Video_page_reads_its_texts()
    {
        Assert.Equal(new[] { "CKPT, green", "CABIN, white", "COCKPIT DOOR, green" }, Page("video_apu", 16));
    }
}
