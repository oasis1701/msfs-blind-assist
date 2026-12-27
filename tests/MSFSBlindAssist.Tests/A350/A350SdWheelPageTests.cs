using System.Globalization;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

// The WHEEL system page on 2.0.0 (plan v2-05 Task 7; its hydraulic supplies and tire pressures 2026-12-19, rule A350-38), the
// A350-900's: the gauges' captions and the braking modes as drawn (their scale numerals marks), the eight brakes' temperatures in two
// rows of four, each brake numbered by the white figure the page draws under it, with MORE each tire's pressure under them; then the
// hydraulic supply of the nose gear, the nose wheel steering, each main gear and each pair of brakes, as its box draws it (the system's
// letter and its color) or, for a pair of brakes whose system has no pressure, the accumulator the page names in the box's place.
// The gear, gear doors, gauges, spoilers and wheels themselves are drawn in one state only and stay unread;
// of a brake's state the page draws only the arc over the hottest one, read since 2026-12-20 ("Brake 6: hottest, green"). The
// A350-1000's page, twelve brakes, is A350SdWheel1000PageTests'.
// Fixtures: v2_sd_wheel_apu, _switched (anti-skid off), _engines, _eng1_only, _eng2_only, _hyd_elec and _deflected (Task 8: the
// electric pumps on, then the speed brake lever full), and of 2026-12-19 _parked (the live aircraft after a flight, engines off, no
// pressure), _more (the same with the ECAM panel's MORE key pressed) and _engines_more (engines running,
// with MORE). Checked against each capture's drawn texts and shapes.
[Collection("A350SdSymbolsState")]
public class A350SdWheelPageTests
{
    private static IReadOnlyList<string> Wheel(string fixture) => A350SdEngPageTests.Body(fixture, 12);

    [Theory]
    [InlineData("wheel_apu")]
    [InlineData("wheel_switched")]
    [InlineData("wheel_engines")]
    [InlineData("wheel_eng1_only")]
    [InlineData("wheel_eng2_only")]
    [InlineData("wheel_hyd_elec")]
    [InlineData("wheel_deflected")]
    [InlineData("wheel_parked")]
    [InlineData("wheel_more")]
    [InlineData("wheel_engines_more")]
    public void Every_value_is_named(string fixture) => A350SdEngPageTests.ReadsEveryValueNamed(fixture, 12, "Wheel page");

    // What the owner heard on 2026-12-19: lines that were a lone letter ("Y, amber", "G, amber"), and four accumulator names with nothing
    // to say whose. No line of the page is one letter, and "Y ACCU" and "G ACCU" never stand alone.
    [Theory]
    [InlineData("wheel_apu")]
    [InlineData("wheel_deflected")]
    [InlineData("wheel_parked")]
    [InlineData("wheel_more")]
    [InlineData("wheel_engines_more")]
    public void No_line_is_a_lone_letter(string fixture)
    {
        var lines = Wheel(fixture);
        Assert.DoesNotContain(lines, l => l.Length > 1 && l[1] == ',');
        Assert.DoesNotContain("Y ACCU, green", lines);
        Assert.DoesNotContain("G ACCU, green", lines);
    }

    /// <summary>The page's strokes and fills as drawn (kind, box, colour), between the engine display and the permanent data; the texts'
    /// glyph runs (triangles) left out, the texts being read.</summary>
    private static IReadOnlyList<string> PageShapes(string fixture) =>
        A350Fixtures.OwnOf($"v2_sd_{fixture}.json", "EWD")!.Shapes!.Where(s => s.Kind != "triangles" && (s.Y0 + s.Y1) / 2 is > 285 and < 935)
            .Select(s => FormattableString.Invariant($"{s.Kind} {s.Image} {s.X0} {s.Y0} {s.X1} {s.Y1} {A350Rgba.NameOf(s.Colour)}")).ToList();

    /// <summary>The supplies with no hydraulic pressure: every letter amber, each pair of brakes on its accumulator.</summary>
    private static readonly string[] NoPressure =
    {
        "Nose gear hydraulic supply: Y amber", "Nose wheel steering hydraulic supply: Y amber",
        "Left main gear hydraulic supply: G amber", "Right main gear hydraulic supply: G amber",
        "Brakes 1 and 2 hydraulic supply: Y ACCU green", "Brakes 3 and 4 hydraulic supply: Y ACCU green",
        "Brakes 5 and 6 hydraulic supply: G ACCU green", "Brakes 7 and 8 hydraulic supply: G ACCU green",
    };

    /// <summary>The spoilers, the gears and the gauges as a parked aircraft draws them, the brakes let go or held.</summary>
    internal static string[] Gauges(string spoilers, string brakes, string accumulators) => new[]
    {
        $"Left spoilers: {spoilers}", $"Right spoilers: {spoilers}", "Nose gear: down, green; doors closed, green",
        "Left main gear: down, green; door closed, green", "Right main gear: down, green; door closed, green",
        $"Brake pressure: {brakes}, green", $"Yellow accumulator: {accumulators}, green", $"Green accumulator: {accumulators}, green",
    };

    // Plan v2-05 Task 8, requirement 8: the electric pumps switched on (v2_sd_wheel_hyd_elec), then the speed brake lever at full
    // (_deflected): the electric pumps gave no pressure (HYD 0 PSI), the spoilers did not move, and the page drew every shape the same, the
    // fourteen spoiler boxes too, as do the gear, the gear doors, the accumulator and brake pressure
    // gauges and the brakes (their other states: A350SdGaugesTests). Only texts changed: the braking modes' NORM turned green, the
    // brakes warmed by 5 °C.
    [Fact]
    public void The_spoilers_out_without_pressure_changed_no_shape()
    {
        Assert.Equal(PageShapes("wheel_hyd_elec"), PageShapes("wheel_deflected"));
        Assert.Equal(PageShapes("wheel_apu"), PageShapes("wheel_hyd_elec"));
        Assert.Equal(Wheel("wheel_hyd_elec"), Wheel("wheel_deflected"));
        Assert.Equal(Top.Concat(new[]
        {
            "Y SYS BRK, white", "NORM ALTN EMER, green",
            "Brake 1 temperature: 20 °C, green", "Brake 2 temperature: 10 °C, green", "Brake 3 temperature: 20 °C, green",
            "Brake 4 temperature: 20 °C, green",
            "G SYS BRK, white", "NORM ALTN EMER, green",
            "Brake 5 temperature: 25 °C, green", "Brake 6 temperature: 25 °C, green", "Brake 7 temperature: 20 °C, green",
            "Brake 8 temperature: 20 °C, green",
            "Left spoilers: retracted, amber", "Right spoilers: retracted, amber", "Nose gear: down, green; doors closed, green",
            "Left main gear: down, green; door closed, green", "Right main gear: down, green; door closed, green", "Brake pressure: 3400 PSI, green",
            "Yellow accumulator: 3500 PSI, green", "Green accumulator: 3500 PSI, green",
        }).Concat(NoPressure), Wheel("wheel_deflected"));
    }

    private static readonly string[] Top = { "MORE, grey" };

    /// <summary>The top as the texts alone read, with no symbol to say the gauge's captions.</summary>
    private static readonly string[] AsDrawn = { "X 1000 PSI, cyan", "MORE, grey", "BRAKES, white" };

    private static readonly string[] TopWithMore = { "MORE, white" };

    // On APU power, parked: the gear's and the steering's letters amber, each pair of brakes on its accumulator, its name green. Until
    // 2026-12-19 these read as drawn ("Y, amber", "Y ACCU, green"), the letters between other lines.
    [Fact]
    public void On_apu_power_reads_whole()
    {
        Assert.Equal(Top.Concat(new[]
        {
            "Y SYS BRK, white", "NORM, amber; ALTN EMER, green",
            "Brake 1 temperature: 15 °C, green", "Brake 2 temperature: 10 °C, green", "Brake 3 temperature: 15 °C, green",
            "Brake 4 temperature: 15 °C, green",
            "G SYS BRK, white", "NORM, amber; ALTN EMER, green",
            "Brake 5 temperature: 20 °C, green", "Brake 6 temperature: 20 °C, green", "Brake 7 temperature: 20 °C, green",
            "Brake 8 temperature: 20 °C, green",
            "Left spoilers: retracted, amber", "Right spoilers: retracted, amber", "Nose gear: down, green; doors closed, green",
            "Left main gear: down, green; door closed, green", "Right main gear: down, green; door closed, green", "Brake pressure: 3400 PSI, green",
            "Yellow accumulator: 3500 PSI, green", "Green accumulator: 3500 PSI, green",
        }).Concat(NoPressure), Wheel("wheel_apu"));
        Assert.Equal(Wheel("wheel_apu"), Wheel("wheel_switched"));
    }

    private static readonly string[] EnginesRunning = Top.Concat(new[]
    {
        "Y SYS BRK, white", "NORM, amber; ALTN EMER, green",
        "Brake 1 temperature: 20 °C, green", "Brake 2 temperature: 10 °C, green", "Brake 3 temperature: 15 °C, green",
        "Brake 4 temperature: 20 °C, green",
        "G SYS BRK, white", "NORM, amber; ALTN EMER, green",
        "Brake 5 temperature: 20 °C, green", "Brake 6 temperature: 25 °C, green", "Brake 7 temperature: 20 °C, green",
        "Brake 8 temperature: 20 °C, green",
    }).Concat(Gauges("retracted, green", "3400 PSI", "3500 PSI")).ToArray();

    // Both systems at pressure, MORE off: the page draws no supply (it draws them only with a system's pressure low or MORE pressed).
    [Fact]
    public void Both_engines_running_read_whole() => Assert.Equal(EnginesRunning, Wheel("wheel_engines"));

    // The live aircraft parked after a flight (2026-12-19), the brakes still warm: as on APU power.
    [Fact]
    public void Parked_after_a_flight_reads_whole()
    {
        Assert.Equal(Top.Concat(new[]
        {
            "Y SYS BRK, white", "NORM ALTN EMER, green",
            "Brake 1 temperature: 130 °C, green", "Brake 2 temperature: 130 °C, green", "Brake 3 temperature: 135 °C, green",
            "Brake 4 temperature: 135 °C, green",
            "G SYS BRK, white", "NORM ALTN EMER, green",
            "Brake 5 temperature: 125 °C, green", "Brake 6 temperature: 125 °C, green", "Brake 7 temperature: 135 °C, green",
            "Brake 8 temperature: 130 °C, green",
            "Left spoilers: retracted, amber", "Right spoilers: retracted, amber", "Nose gear: down, green; doors closed, green",
            "Left main gear: down, green; door closed, green", "Right main gear: down, green; door closed, green", "Brake pressure: 3400 PSI, green",
            "Yellow accumulator: 3500 PSI, green", "Green accumulator: 3500 PSI, green",
        }).Concat(NoPressure), Wheel("wheel_parked"));
    }

    // The same with MORE pressed: each tire's pressure, the nose wheels' under the nose gear, each main wheel's under its brake. Until
    // 2026-12-19 the pressures, drawn where no brake temperature is, made the page refuse its brakes ("this wheel layout is not known").
    [Fact]
    public void More_reads_the_tire_pressures_and_keeps_the_brakes()
    {
        Assert.Equal(TopWithMore.Concat(new[]
        {
            "Y SYS BRK, white", "NORM ALTN EMER, green",
            "Nose left tire pressure: 207 PSI, green", "Nose right tire pressure: 206 PSI, green",
            "Brake 1 temperature: 130 °C, green", "Brake 2 temperature: 130 °C, green", "Brake 3 temperature: 135 °C, green",
            "Brake 4 temperature: 135 °C, green",
            "Tire 1 pressure: 206 PSI, green", "Tire 2 pressure: 206 PSI, green", "Tire 3 pressure: 206 PSI, green",
            "Tire 4 pressure: 206 PSI, green",
            "G SYS BRK, white", "NORM ALTN EMER, green",
            "Brake 5 temperature: 125 °C, green", "Brake 6 temperature: 125 °C, green", "Brake 7 temperature: 135 °C, green",
            "Brake 8 temperature: 130 °C, green",
            "Tire 5 pressure: 206 PSI, green", "Tire 6 pressure: 206 PSI, green", "Tire 7 pressure: 207 PSI, green",
            "Tire 8 pressure: 206 PSI, green",
            "Left spoilers: retracted, amber", "Right spoilers: retracted, amber", "Nose gear: down, green; doors closed, green",
            "Left main gear: down, green; door closed, green", "Right main gear: down, green; door closed, green", "Brake pressure: 3400 PSI, green",
            "Yellow accumulator: 3500 PSI, green", "Green accumulator: 3500 PSI, green",
        }).Concat(NoPressure), Wheel("wheel_more"));
        Assert.DoesNotContain(A350SdPage.UnknownWheelLayout, Wheel("wheel_more"));
    }

    // MORE pressed with both systems at pressure: every supply's letter green in its box, the pairs of brakes on their systems.
    [Fact]
    public void More_at_pressure_reads_every_supply_green()
    {
        Assert.Equal(TopWithMore.Concat(new[]
        {
            "Y SYS BRK, white", "NORM ALTN EMER, green",
            "Nose left tire pressure: 207 PSI, green", "Nose right tire pressure: 207 PSI, green",
            "Brake 1 temperature: 180 °C, green", "Brake 2 temperature: 170 °C, green", "Brake 3 temperature: 180 °C, green",
            "Brake 4 temperature: 180 °C, green",
            "Tire 1 pressure: 206 PSI, green", "Tire 2 pressure: 206 PSI, green", "Tire 3 pressure: 206 PSI, green",
            "Tire 4 pressure: 206 PSI, green",
            "G SYS BRK, white", "NORM ALTN EMER, green",
            "Brake 5 temperature: 185 °C, green", "Brake 6 temperature: 185 °C, green", "Brake 7 temperature: 180 °C, green",
            "Brake 8 temperature: 180 °C, green",
            "Tire 5 pressure: 206 PSI, green", "Tire 6 pressure: 207 PSI, green", "Tire 7 pressure: 207 PSI, green",
            "Tire 8 pressure: 206 PSI, green",
            "Left spoilers: retracted, green", "Right spoilers: retracted, green", "Nose gear: down, green; doors closed, green",
            "Left main gear: down, green; door closed, green", "Right main gear: down, green; door closed, green", "Brake pressure: 3400 PSI, green",
            "Yellow accumulator: 3050 PSI, green", "Green accumulator: 3050 PSI, green",
            // The arc over the hottest brake (2026-12-20): brakes 5 and 6 both read 185, the page draws its arc over brake 6's wheel.
            "Brake 6: hottest, green",
            "Nose gear hydraulic supply: Y green", "Nose wheel steering hydraulic supply: Y green",
            "Left main gear hydraulic supply: G green", "Right main gear hydraulic supply: G green",
            "Brakes 1 and 2 hydraulic supply: Y green", "Brakes 3 and 4 hydraulic supply: Y green",
            "Brakes 5 and 6 hydraulic supply: G green", "Brakes 7 and 8 hydraulic supply: G green",
        }), Wheel("wheel_engines_more"));
    }

    // The tire pressures are named only under the cyan PSI the page draws with them, between the bogies: figures at their places with
    // no PSI there are not this layout's tires, so the page refuses as before.
    [Fact]
    public void Figures_at_the_tires_places_without_their_psi_are_not_tire_pressures()
    {
        var rows = A350SdPageTests.Rows("wheel_engines_more").Select(r => (IReadOnlyList<DrawnCell>)r
            .Where(c => !(c.Text.Trim() == "PSI" && c.Colour == "cyan" && c.Y > 700)).ToList()).Where(r => r.Count > 0).ToList();
        var lines = A350SdPage.Read(rows, 12);
        Assert.Contains(A350SdPage.UnknownWheelLayout, lines);
        Assert.DoesNotContain(lines, l => l.Contains("tire pressure", StringComparison.OrdinalIgnoreCase));
        Assert.Contains("Tire 1 pressure: 206 PSI, green", A350SdPage.Read(A350SdPageTests.Rows("wheel_engines_more"), 12));
    }

    // Review focus: a WHEEL page that is neither variant's must not be read through the -900's places (the A350-1000's own page, twelve
    // brakes at other places, is read by its own table: A350SdWheel1000PageTests). Built from v2_sd_wheel_engines with a third row of
    // four brake temperatures (green "30", between the -900's rows) and their white numbers 9 to 12: the page reads its other lines as
    // usual and, where the brake lines stood, the one refusal; no brake is numbered by guess, and the added figures (the temperatures
    // and the numbers) are never read bare: left unread and counted.
    [Fact]
    public void An_unknown_wheel_layout_is_refused_in_words()
    {
        float[] xs = { 82, 181, 357, 456 };
        var rows = A350SdPageTests.Rows("wheel_engines")
            .Append(xs.Select(x => new DrawnCell("30", "green", x, 760)).ToList())
            .Append(new[] { 58f, 208f, 333f, 483f }.Select((x, i) => new DrawnCell((9 + i).ToString(CultureInfo.InvariantCulture), "white", x, 783)).ToList())
            .OrderBy(r => r[0].Y).Select(r => (IReadOnlyList<DrawnCell>)r).ToList();
        using var unnamed = A350SdPage.WatchUnnamed();
        var lines = A350SdPage.Read(rows, 12);
        Assert.Equal(AsDrawn.Concat(new[]
        {
            "Y SYS BRK, white", "NORM, amber; ALTN EMER, green", "Y ACCU, white",
            A350SdPage.UnknownWheelLayout,
            "G SYS BRK, white", "NORM, amber; ALTN EMER, green", "G ACCU, white",
        }), lines);
        Assert.Equal("Brake temperatures: not read, this wheel layout is not known", A350SdPage.UnknownWheelLayout);
        Assert.Equal(new[]
        {
            "12 30 green 82,760", "12 30 green 181,760", "12 30 green 357,760", "12 30 green 456,760",
            "12 9 white 58,783", "12 10 white 208,783", "12 11 white 333,783", "12 12 white 483,783",
        }.Order(StringComparer.Ordinal), unnamed.Seen.Order(StringComparer.Ordinal));
        // A brake temperature moved off its place is a layout not known too; the -900's own captures read their brakes.
        var moved = A350SdPageTests.Rows("wheel_engines").Select(r => (IReadOnlyList<DrawnCell>)r.Select(c =>
            c.Text == "25" && c.Colour == "green" ? c with { X = c.X + 40 } : c).ToList()).ToList();
        Assert.Contains(A350SdPage.UnknownWheelLayout, A350SdPage.Read(moved, 12));
        Assert.DoesNotContain(A350SdPage.Read(moved, 12), l => l.StartsWith("Brake ", StringComparison.Ordinal) && l != A350SdPage.UnknownWheelLayout);
        // A third row drawn where the -900's tire pressures stand, with no PSI under it, is refused the same way.
        var third = A350SdPageTests.Rows("wheel_engines")
            .Append(new[] { 82f, 179f, 357f, 454f }.Select(x => new DrawnCell("30", "green", x, 716)).ToList())
            .OrderBy(r => r[0].Y).Select(r => (IReadOnlyList<DrawnCell>)r).ToList();
        Assert.Contains(A350SdPage.UnknownWheelLayout, A350SdPage.Read(third, 12));
        Assert.DoesNotContain(A350SdPage.Read(third, 12), l => l.StartsWith("Tire ", StringComparison.Ordinal));
        foreach (var f in new[] { "wheel_apu", "wheel_switched", "wheel_engines", "wheel_eng1_only", "wheel_eng2_only", "wheel_parked", "wheel_more", "wheel_engines_more" })
            Assert.DoesNotContain(A350SdPage.UnknownWheelLayout, A350SdPage.Read(A350SdPageTests.Rows(f), 12));
    }

    // No WHEEL value is drawn with a decimal (the gauges' 1.6 and 3.5 are scale marks): the lines are the same whatever the culture.
    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void The_page_reads_the_same_in_a_comma_culture(string culture)
    {
        var more = Wheel("wheel_more");
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            Assert.Equal(EnginesRunning, Wheel("wheel_engines"));
            Assert.Equal(more, Wheel("wheel_more"));
            Assert.Contains("Tire 7 pressure: 207 PSI, green", Wheel("wheel_more"));
        }
        finally { CultureInfo.CurrentCulture = saved; }
    }
}
