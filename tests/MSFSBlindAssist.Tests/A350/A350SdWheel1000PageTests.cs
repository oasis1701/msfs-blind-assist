using System.Globalization;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

// The WHEEL system page of the A350-1000 (2026-12-20): twelve brakes in three rows of four, each numbered by the white figure the page
// draws under it, with MORE each tire's pressure 50 px under its brake's temperature; on each bogie two hydraulic supplies of the
// brakes, the yellow system's box between the first and second rows and the green system's between the second and third, or the
// accumulator's name in a box's place while its system has no pressure. All three variants share one page: it draws this layout
// while its INI_IS_1000 is 1, and the reader takes the layout whose brake numbers the draw holds, never the aircraft's title.
// Fixtures: v2_sd_wheel_1000_hot and _hot_more, the owner's A350-1000 parked at KDEN after landing (engines off, no pressure, the
// brakes 310 to 325 degrees, the E/WD's BRAKES HOT), the second with the ECAM panel's MORE key pressed; _engines and _engines_more,
// the page at pressure, the engines running after a landing (the second with MORE); _green_only, with the green system alone at
// pressure.
[Collection("A350SdSymbolsState")]
public class A350SdWheel1000PageTests
{
    private static IReadOnlyList<string> Wheel(string fixture) => A350SdEngPageTests.Body(fixture, 12);

    [Theory]
    [InlineData("wheel_1000_hot")]
    [InlineData("wheel_1000_hot_more")]
    [InlineData("wheel_1000_engines")]
    [InlineData("wheel_1000_engines_more")]
    [InlineData("wheel_1000_green_only")]
    public void Every_value_is_named(string fixture) => A350SdEngPageTests.ReadsEveryValueNamed(fixture, 12, "Wheel page");

    [Theory]
    [InlineData("wheel_1000_hot")]
    [InlineData("wheel_1000_hot_more")]
    [InlineData("wheel_1000_engines")]
    [InlineData("wheel_1000_engines_more")]
    [InlineData("wheel_1000_green_only")]
    public void No_line_is_a_lone_letter_and_no_brake_is_refused(string fixture)
    {
        var lines = Wheel(fixture);
        Assert.DoesNotContain(lines, l => l.Length > 1 && l[1] == ',');
        Assert.DoesNotContain("Y ACCU, green", lines);
        Assert.DoesNotContain("G ACCU, green", lines);
        Assert.DoesNotContain(A350SdPage.UnknownWheelLayout, lines);
        Assert.Equal(12, lines.Count(l => l.StartsWith("Brake ", StringComparison.Ordinal) && l.Contains(" temperature: ", StringComparison.Ordinal)));
    }

    private static readonly string[] Top = { "MORE, grey" };

    private static readonly string[] TopWithMore = { "MORE, white" };

    /// <summary>The supplies with no hydraulic pressure: every letter amber, each bogie's brakes on both accumulators.</summary>
    private static readonly string[] NoPressure =
    {
        "Nose gear hydraulic supply: Y amber", "Nose wheel steering hydraulic supply: Y amber",
        "Left main gear hydraulic supply: G amber", "Right main gear hydraulic supply: G amber",
        "Left brakes hydraulic supply: Y ACCU green, G ACCU green", "Right brakes hydraulic supply: Y ACCU green, G ACCU green",
    };

    // The owner's A350-1000 parked after landing, the brakes hot: every temperature amber, the arc over brake 12, the hottest.
    [Fact]
    public void Parked_after_landing_with_hot_brakes_reads_whole()
    {
        Assert.Equal(Top.Concat(new[]
        {
            "Y SYS BRK, white", "NORM ALTN EMER, green",
            "Brake 1 temperature: 310 °C, amber", "Brake 2 temperature: 310 °C, amber", "Brake 3 temperature: 315 °C, amber",
            "Brake 4 temperature: 320 °C, amber",
            "G SYS BRK, white",
            "Brake 5 temperature: 315 °C, amber", "Brake 6 temperature: 310 °C, amber", "Brake 7 temperature: 315 °C, amber",
            "Brake 8 temperature: 315 °C, amber", "NORM ALTN EMER, green",
            "Brake 9 temperature: 310 °C, amber", "Brake 10 temperature: 310 °C, amber", "Brake 11 temperature: 320 °C, amber",
            "Brake 12 temperature: 325 °C, amber",
            "Left spoilers: retracted, amber", "Right spoilers: retracted, amber", "Nose gear: down, green; doors closed, green",
            "Left main gear: down, green; door closed, green", "Right main gear: down, green; door closed, green", "Brake pressure: 0 PSI, green",
            "Yellow accumulator: 3500 PSI, green", "Green accumulator: 3500 PSI, green",
            "Brake 12: hottest, amber",
        }).Concat(NoPressure), Wheel("wheel_1000_hot"));
    }

    // The same with MORE pressed: the nose wheels' pressures under the nose gear, each main wheel's under its brake.
    [Fact]
    public void More_reads_twelve_tire_pressures_and_keeps_the_brakes()
    {
        Assert.Equal(TopWithMore.Concat(new[]
        {
            "Y SYS BRK, white", "NORM ALTN EMER, green",
            "Nose left tire pressure: 207 PSI, green", "Nose right tire pressure: 207 PSI, green",
            "Brake 1 temperature: 310 °C, amber", "Brake 2 temperature: 310 °C, amber", "Brake 3 temperature: 315 °C, amber",
            "Brake 4 temperature: 320 °C, amber",
            "Tire 1 pressure: 207 PSI, green", "Tire 2 pressure: 207 PSI, green", "Tire 3 pressure: 207 PSI, green",
            "Tire 4 pressure: 207 PSI, green",
            "G SYS BRK, white",
            "Brake 5 temperature: 315 °C, amber", "Brake 6 temperature: 310 °C, amber", "Brake 7 temperature: 315 °C, amber",
            "Brake 8 temperature: 315 °C, amber", "NORM ALTN EMER, green",
            "Tire 5 pressure: 207 PSI, green", "Tire 6 pressure: 207 PSI, green", "Tire 7 pressure: 207 PSI, green",
            "Tire 8 pressure: 207 PSI, green",
            "Brake 9 temperature: 310 °C, amber", "Brake 10 temperature: 310 °C, amber", "Brake 11 temperature: 320 °C, amber",
            "Brake 12 temperature: 325 °C, amber",
            "Tire 9 pressure: 207 PSI, green", "Tire 10 pressure: 207 PSI, green", "Tire 11 pressure: 207 PSI, green",
            "Tire 12 pressure: 208 PSI, green",
            "Left spoilers: retracted, amber", "Right spoilers: retracted, amber", "Nose gear: down, green; doors closed, green",
            "Left main gear: down, green; door closed, green", "Right main gear: down, green; door closed, green", "Brake pressure: 0 PSI, green",
            "Yellow accumulator: 3500 PSI, green", "Green accumulator: 3500 PSI, green",
            "Brake 12: hottest, amber",
        }).Concat(NoPressure), Wheel("wheel_1000_hot_more"));
    }

    private static readonly string[] BrakesAtPressure =
    {
        "Brake 1 temperature: 180 °C, green", "Brake 2 temperature: 170 °C, green", "Brake 3 temperature: 180 °C, green",
        "Brake 4 temperature: 180 °C, green",
    };

    // Both systems at pressure, MORE off: the page draws no supply, and of the gauges' labels only the accumulators' (no Y SYS BRK, G
    // SYS BRK or NORM ALTN EMER in this draw); the arc over brake 6, one of the two hottest, is green.
    [Fact]
    public void At_pressure_the_page_draws_no_supply()
    {
        Assert.Equal(Top.Concat(BrakesAtPressure).Concat(new[]
        {
            "Brake 5 temperature: 185 °C, green", "Brake 6 temperature: 185 °C, green", "Brake 7 temperature: 180 °C, green",
            "Brake 8 temperature: 180 °C, green",
            "Brake 9 temperature: 170 °C, green", "Brake 10 temperature: 170 °C, green", "Brake 11 temperature: 175 °C, green",
            "Brake 12 temperature: 180 °C, green",
            "Left spoilers: retracted, green", "Right spoilers: retracted, green", "Nose gear: down, green; doors closed, green",
            "Left main gear: down, green; door closed, green", "Right main gear: down, green; door closed, green", "Brake pressure: 3400 PSI, green",
            "Yellow accumulator: 3050 PSI, green", "Green accumulator: 3050 PSI, green",
            "Brake 6: hottest, green",
        }), Wheel("wheel_1000_engines"));
    }

    // MORE pressed at pressure: every supply's letter green in its box, each bogie's brakes on the yellow and the green system.
    [Fact]
    public void More_at_pressure_reads_every_supply_green()
    {
        Assert.Equal(TopWithMore.Concat(new[]
        {
            "Y SYS BRK, white", "NORM ALTN EMER, green",
            "Nose left tire pressure: 207 PSI, green", "Nose right tire pressure: 207 PSI, green",
        }).Concat(BrakesAtPressure).Concat(new[]
        {
            "Tire 1 pressure: 206 PSI, green", "Tire 2 pressure: 206 PSI, green", "Tire 3 pressure: 206 PSI, green",
            "Tire 4 pressure: 206 PSI, green",
            "G SYS BRK, white",
            "Brake 5 temperature: 185 °C, green", "Brake 6 temperature: 185 °C, green", "Brake 7 temperature: 180 °C, green",
            "Brake 8 temperature: 180 °C, green", "NORM ALTN EMER, green",
            "Tire 5 pressure: 206 PSI, green", "Tire 6 pressure: 207 PSI, green", "Tire 7 pressure: 207 PSI, green",
            "Tire 8 pressure: 206 PSI, green",
            "Brake 9 temperature: 170 °C, green", "Brake 10 temperature: 170 °C, green", "Brake 11 temperature: 175 °C, green",
            "Brake 12 temperature: 180 °C, green",
            "Tire 9 pressure: 207 PSI, green", "Tire 10 pressure: 206 PSI, green", "Tire 11 pressure: 206 PSI, green",
            "Tire 12 pressure: 207 PSI, green",
            "Left spoilers: retracted, green", "Right spoilers: retracted, green", "Nose gear: down, green; doors closed, green",
            "Left main gear: down, green; door closed, green", "Right main gear: down, green; door closed, green", "Brake pressure: 3400 PSI, green",
            "Yellow accumulator: 3050 PSI, green", "Green accumulator: 3050 PSI, green",
            "Brake 6: hottest, green",
            "Nose gear hydraulic supply: Y green", "Nose wheel steering hydraulic supply: Y green",
            "Left main gear hydraulic supply: G green", "Right main gear hydraulic supply: G green",
            "Left brakes hydraulic supply: Y green, G green", "Right brakes hydraulic supply: Y green, G green",
        }), Wheel("wheel_1000_engines_more"));
    }

    private static IReadOnlyList<IReadOnlyList<DrawnCell>> Rows(string fixture, Func<DrawnCell, DrawnCell?> change) =>
        A350SdPageTests.Rows(fixture).Select(r => (IReadOnlyList<DrawnCell>)r.Select(change).Where(c => c != null).Select(c => c!).ToList())
            .Where(r => r.Count > 0).ToList();

    // The layout is the one whose brake numbers the draw holds, all of them at their places: the A350-1000's third row stands where the
    // A350-900 draws its second row of tire pressures (a figure at 82, 858 is brake 9's temperature there, tire 5's pressure here), so
    // neither is ever read through the other's places, and a draw that holds neither set of numbers is refused in words.
    [Fact]
    public void The_layout_is_told_by_the_brake_numbers_the_page_draws()
    {
        // The A350-900 with MORE: its figure at the A350-1000's brake 9 is tire 5's pressure.
        var nine = A350SdPage.Read(A350SdPageTests.Rows("wheel_more"), 12);
        Assert.Contains("Tire 5 pressure: 206 PSI, green", nine);
        Assert.DoesNotContain(nine, l => l.StartsWith("Brake 9", StringComparison.Ordinal));
        // The A350-1000 without MORE: the figure there is brake 9's temperature.
        var thousand = A350SdPage.Read(A350SdPageTests.Rows("wheel_1000_hot"), 12);
        Assert.Contains("Brake 9 temperature: 310 °C, amber", thousand);
        Assert.DoesNotContain(thousand, l => l.StartsWith("Tire ", StringComparison.Ordinal));
        // One brake number gone from its place (the white 12): no layout is this draw's, and no brake is numbered by guess.
        var lost = A350SdPage.Read(Rows("wheel_1000_hot", c => c.Text.Trim() == "12" && c.Colour == "white" ? null : c), 12);
        Assert.Contains(A350SdPage.UnknownWheelLayout, lost);
        Assert.DoesNotContain(lost, l => l.StartsWith("Brake ", StringComparison.Ordinal) && l != A350SdPage.UnknownWheelLayout);
        // A brake temperature moved off its place is refused too, as on the A350-900.
        var moved = A350SdPage.Read(Rows("wheel_1000_hot", c => c.Text.Trim() == "325" ? c with { X = c.X + 40 } : c), 12);
        Assert.Contains(A350SdPage.UnknownWheelLayout, moved);
        // A fourth row of figures under the third, with no PSI drawn between the bogies, is no tire pressure.
        var fourth = A350SdPageTests.Rows("wheel_1000_hot")
            .Append(new[] { 82f, 179f, 357f, 454f }.Select(x => new DrawnCell("30", "green", x, 908)).ToList())
            .Select(r => (IReadOnlyList<DrawnCell>)r).ToList();
        Assert.Contains(A350SdPage.UnknownWheelLayout, A350SdPage.Read(fourth, 12));
        Assert.DoesNotContain(A350SdPage.Read(fourth, 12), l => l.StartsWith("Tire ", StringComparison.Ordinal));
    }

    // The green system alone at pressure, MORE off (v2_sd_wheel_1000_green_only, with
    // INI_HYD_GREEN_PRESSURE at 5000): each bogie draws the green supply's box, its letter green, beside the yellow accumulator's
    // name, so the two are said each in its own form in one line; the main gears, on the green system, draw no box, and the green
    // gauge loses its SYS BRK caption and braking modes.
    [Fact]
    public void One_system_at_pressure_reads_its_box_beside_the_others_accumulator()
    {
        Assert.Equal(new[]
        {
            "MORE, grey", "Y SYS BRK, white", "NORM ALTN EMER, green",
            "Left spoilers: retracted, amber", "Right spoilers: retracted, amber", "Nose gear: down, green; doors closed, green",
            "Left main gear: down, green; door closed, green", "Right main gear: down, green; door closed, green",
            "Brake pressure: 0 PSI, green", "Yellow accumulator: 3500 PSI, green", "Green accumulator: 3500 PSI, green",
            "Brake 12: hottest, amber",
            "Nose gear hydraulic supply: Y amber", "Nose wheel steering hydraulic supply: Y amber",
            "Left brakes hydraulic supply: Y ACCU green, G green", "Right brakes hydraulic supply: Y ACCU green, G green",
        }, Wheel("wheel_1000_green_only").Where(l => !l.Contains(" temperature: ", StringComparison.Ordinal)));
    }

    // A bogie's two supplies are read each on its own, whatever the other draws: the reader never needs both (the all or none of
    // every other group, rule A350-38). States built in memory, which the aircraft may never draw.
    [Fact]
    public void A_bogies_two_supplies_are_said_each_on_its_own()
    {
        var own = A350Fixtures.OwnOf("v2_sd_wheel_1000_hot.json", "EWD")!;
        var yellowGone = own with { Texts = own.Texts!.Where(t => !(t.Text.Trim() is "Y ACCU" && t.ColourName == "green")).ToList() };
        var said = A350SdSymbols.Read("WHEEL", yellowGone).Select(A350SdSymbols.Speak).ToList();
        Assert.Contains("Left brakes hydraulic supply: G ACCU green", said);
        Assert.Contains("Right brakes hydraulic supply: G ACCU green", said);
        // With neither box nor name drawn the bogie says nothing.
        var none = own with { Texts = own.Texts!.Where(t => !(t.Text.Trim() is "Y ACCU" or "G ACCU" && t.ColourName == "green")).ToList() };
        Assert.DoesNotContain(A350SdSymbols.Read("WHEEL", none).Select(A350SdSymbols.Speak), l => l.Contains("brakes hydraulic supply", StringComparison.Ordinal));
        // The other way round, at pressure with MORE: the left bogie's green box gone from the draw leaves its yellow one said, and the
        // group is not left unread for a box that is not drawn (the all or none of every other group, rule A350-38).
        var pressure = A350Fixtures.OwnOf("v2_sd_wheel_1000_engines_more.json", "EWD")!;
        var greenGone = pressure with
        {
            Shapes = pressure.Shapes!.Where(s => !(s.Kind == "fill" && Math.Abs(s.X0 - 106) <= 2 && Math.Abs(s.Y0 - 806) <= 2)).ToList(),
            Texts = pressure.Texts!.Where(t => !(t.Text.Trim() is "G" or "g" && Math.Abs(t.X - 116) <= 2 && Math.Abs(t.Y - 826) <= 2)).ToList(),
        };
        using var unread = A350SdSymbols.WatchUnread();
        var lines = A350SdSymbols.Read("WHEEL", greenGone).Select(A350SdSymbols.Speak).ToList();
        Assert.Contains("Left brakes hydraulic supply: Y green", lines);
        Assert.Contains("Right brakes hydraulic supply: Y green, G green", lines);
        Assert.Empty(unread.Seen);
    }

    // A WHEEL draw that holds neither variant's brake numbers reads the gears, their supplies and the gauges, which both variants draw at the same places,
    // and no brake's supply or arc: those stand at places only a known variant gives.
    [Fact]
    public void A_draw_of_neither_variant_reads_no_brake_symbol()
    {
        var own = A350Fixtures.OwnOf("v2_sd_wheel_1000_hot.json", "EWD")!;
        var lost = own with { Texts = own.Texts!.Where(t => !(t.Text.Trim() == "12" && t.ColourName == "white")).ToList() };
        Assert.Equal(A350SdWheelPageTests.Gauges("retracted, amber", "0 PSI", "3500 PSI").Concat(new[]
        {
            "Nose gear hydraulic supply: Y amber", "Nose wheel steering hydraulic supply: Y amber",
            "Left main gear hydraulic supply: G amber", "Right main gear hydraulic supply: G amber",
        }), A350SdSymbols.Read("WHEEL", lost).Select(A350SdSymbols.Speak));
        // The capture as drawn, its twelve numbers whole: the eight gauges, the arc, the four gears' supplies and the two bogies' brakes.
        Assert.Equal(15, A350SdSymbols.Read("WHEEL", own).Count);
        // The same of an A350-900's draw with one of its eight numbers gone: no pair of brakes' supply is read.
        var nine = A350Fixtures.OwnOf("v2_sd_wheel_apu.json", "EWD")!;
        Assert.Contains("Brakes 1 and 2 hydraulic supply: Y ACCU green", A350SdSymbols.Read("WHEEL", nine).Select(A350SdSymbols.Speak));
        var nineLost = nine with { Texts = nine.Texts!.Where(t => !(t.Text.Trim() == "8" && t.ColourName == "white")).ToList() };
        Assert.Equal(A350SdWheelPageTests.Gauges("retracted, amber", "3400 PSI", "3500 PSI").Concat(new[]
        {
            "Nose gear hydraulic supply: Y amber", "Nose wheel steering hydraulic supply: Y amber",
            "Left main gear hydraulic supply: G amber", "Right main gear hydraulic supply: G amber",
        }), A350SdSymbols.Read("WHEEL", nineLost).Select(A350SdSymbols.Speak));
    }

    // No WHEEL value is drawn with a decimal (the gauges' 1.8 and 3.5 are scale marks): the lines are the same whatever the culture.
    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void The_page_reads_the_same_in_a_comma_culture(string culture)
    {
        var more = Wheel("wheel_1000_hot_more");
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            Assert.Equal(more, Wheel("wheel_1000_hot_more"));
            Assert.Contains("Tire 12 pressure: 208 PSI, green", Wheel("wheel_1000_hot_more"));
            Assert.Contains("Brake 12: hottest, amber", Wheel("wheel_1000_hot"));
        }
        finally { CultureInfo.CurrentCulture = saved; }
    }
}
