using System.Globalization;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

// The system pages' gears, doors, spoilers, rudder, brake pressure and accumulators, the outlets of COND, and the places that had one
// drawn state until the flight of 2026-12-24 and the failures set at OTHH on 2026-12-25 gave the other.
[Collection("A350SdSymbolsState")]
public class A350SdGaugesTests
{
    private static IReadOnlyList<string> Page(string fixture, int page, Func<int, string?>? packs = null, Func<string, double?>? value = null) =>
        A350SdText.Build(A350Fixtures.Capture($"v2_sd_{fixture}.json"), page, null, null, packs, value).Split('\n').Select(l => l.TrimEnd('\r')).ToList();

    private static void Reads(IReadOnlyList<string> lines, params string[] expected) => Assert.All(expected, e => Assert.Contains(e, lines));

    // On the final, in the cruise and with the gear on its way up: the triangle is drawn down only, the doors turn about their joints.
    [Fact]
    public void The_gears_and_their_doors_read()
    {
        Reads(Page("wheel_gear_down", 12), "Nose gear: down, green; doors closed, green", "Left main gear: down, green; door closed, green",
            "Right main gear: down, green; door closed, green");
        Reads(Page("wheel_gear_up", 12), "Nose gear: up; doors closed, green", "Left main gear: up; door closed, green",
            "Right main gear: up; door closed, green");
        Reads(Page("wheel_gear_moving", 12), "Nose gear: in transit; doors open, green", "Left main gear: in transit; door open, green",
            "Right main gear: in transit; door open, green");
    }

    // On the A350-1000's final into Vienna (2026-12-28) the draw read answered the main gears from an old copy of their variables: the
    // cockpit's page showed three gears down behind closed doors. The variables as the sim streams them put it right.
    [Fact]
    public void The_gears_are_told_from_the_aircrafts_own_variables()
    {
        Reads(Page("wheel_1000_final", 12), "Nose gear: down, green; doors closed, green", "Right main gear: in transit; door open, green");
        Reads(Page("wheel_1000_final", 12, value: Gears(50, 0)), "Nose gear: down, green; doors closed, green",
            "Left main gear: down, green; door closed, green", "Right main gear: down, green; door closed, green");
        Reads(Page("wheel_1000_final", 12, value: Gears(23.4, 1)), "Nose gear: in transit; doors open, green",
            "Left main gear: in transit; door open, green", "Right main gear: in transit; door open, green");
        // The doors open before the gear moves.
        Reads(Page("wheel_1000_cruise", 12, value: Gears(0, 0.3)), "Left main gear: in transit; door open, green");
        Reads(Page("wheel_1000_final", 12, value: Gears(0, 0)), "Nose gear: up; doors closed, green", "Left main gear: up; door closed, green",
            "Right main gear: up; door closed, green");
    }

    // Before the first answer, or with one gear's two variables not both in, that gear stays as drawn.
    [Fact]
    public void A_gear_whose_variables_are_not_in_reads_as_drawn()
    {
        Assert.Equal(Page("wheel_1000_final", 12), Page("wheel_1000_final", 12, value: _ => null));
        Reads(Page("wheel_1000_final", 12, value: name => name == "INI_GEAR2_DOOR_RATIO" ? null : Gears(50, 0)(name)),
            "Left main gear: down, green; door closed, green", "Right main gear: in transit; door open, green");
    }

    private static Func<string, double?> Gears(double position, double doors) =>
        name => name.EndsWith("_POSITION", StringComparison.Ordinal) ? position : name.EndsWith("_DOOR_RATIO", StringComparison.Ordinal) ? doors : null;

    // The aircraft's page draws a gear's triangle red or amber for its downlock and uplock faults: never "down" then.
    [Fact]
    public void A_gear_drawn_in_another_colour_is_not_locked()
    {
        var c = A350Fixtures.OwnOf("v2_sd_wheel_gear_down.json", "EWD")!;
        var amber = c.Texts.Concat(A350Fixtures.OwnOf("v2_sd_wheel_1000_hot.json", "EWD")!.Texts).First(t => t.ColourName == "amber").Colour;
        var faulty = c with
        {
            Shapes = c.Shapes.Select(s => s.Kind == "stroke" && Math.Abs(A350ShapeReader.Centre(s).X - 270) < 2 && Math.Abs(A350ShapeReader.Centre(s).Y - 452) < 2
                ? s with { Colour = amber } : s).ToList(),
        };
        Assert.Contains("Nose gear: not locked, amber; doors closed, green", A350SdSymbols.Read("WHEEL", faulty).Select(A350SdSymbols.Speak));
    }

    // One nose door's leaf gone from the draw: the gear is still said, and that a door is missing.
    [Fact]
    public void A_gear_with_one_door_unread_says_so()
    {
        var c = A350Fixtures.OwnOf("v2_sd_wheel_gear_down.json", "EWD")!;
        var one = c with { Shapes = c.Shapes.Where(s => !(Math.Abs(s.X0 - 219) < 14 && Math.Abs(s.Y0 - 433) < 14)).ToList() };
        Assert.True(one.Shapes.Count < c.Shapes.Count);
        Assert.Contains("Nose gear: down, green; one door not read", A350SdSymbols.Read("WHEEL", one).Select(A350SdSymbols.Speak));
    }

    // An empty glass is the case that matters: said, never left out. A valve a pixel off flat still regulates: not "closed".
    [Fact]
    public void An_empty_glass_and_a_valve_almost_shut_are_said()
    {
        var hyd = A350Fixtures.OwnOf("v2_sd_hyd_engines.json", "EWD")!;
        bool Level(DrawnShape s) => s.Kind == "fill" && Math.Abs(A350ShapeReader.Width(s) - 26) <= 3 && A350ShapeReader.Height(s) is > 60 and < 142;
        Assert.Equal(2, hyd.Shapes.Count(Level));
        var empty = A350SdSymbols.Read("HYD", hyd with { Shapes = hyd.Shapes.Where(s => !Level(s)).ToList() }).Select(A350SdSymbols.Speak).ToList();
        Reads(empty, "Green reservoir: no level drawn", "Yellow reservoir: no level drawn");

        var press = A350Fixtures.OwnOf("v2_sd_press_ditching.json", "EWD")!;
        var almost = press with { Shapes = press.Shapes.Select(s => s.Kind == "stroke" && A350ShapeReader.Width(s) is > 40 and < 48 && A350ShapeReader.Height(s) <= 4.5f
            ? s with { Y0 = s.Y0 - 1.5f } : s).ToList() };
        Reads(A350SdSymbols.Read("CAB PRESS", almost).Select(A350SdSymbols.Speak).ToList(), "Forward outflow valve: nearly closed, green", "Aft outflow valve: nearly closed, green");
    }

    // Rolling out with the speed brakes out, the pedals at 2200 and 1100 PSI on the stand, the brakes let go in flight: the pressure is
    // the higher side's, the scale's own marks not evenly apart; the accumulators at 0.929 of 3500 PSI on the stand.
    [Fact]
    public void The_brakes_pressure_and_the_accumulators_read_from_their_scales()
    {
        Reads(Page("wheel_landed", 12), "Brake pressure: 3400 PSI, green", "Yellow accumulator: 3150 PSI, green", "Green accumulator: 3150 PSI, green");
        var pedals = Page("wheel_pedals", 12);
        Reads(pedals, "Brake pressure: 2100 PSI, green", "Yellow accumulator: 3250 PSI, green", "Green accumulator: 3250 PSI, green");
        Reads(Page("wheel_gear_up", 12), "Brake pressure: 0 PSI, green", "Yellow accumulator: 3500 PSI, green");
        Assert.DoesNotContain(pedals, l => l.StartsWith("BRAKES", StringComparison.Ordinal) || l.StartsWith("X 1000", StringComparison.Ordinal)
            || l.Contains("ACCU,", StringComparison.Ordinal));
    }

    [Fact]
    public void The_spoilers_read_in_groups_by_how_far_they_are_out()
    {
        Reads(Page("wheel_landed", 12),
            "Left spoilers: 1 and 2 at 45 percent, green; 3 to 5 at 95 percent, green; 6 and 7 at 65 percent, green",
            "Right spoilers: 1 and 2 at 45 percent, green; 3 to 5 at 95 percent, green; 6 and 7 at 65 percent, green");
        Reads(Page("wheel_pedals", 12), "Left spoilers: retracted, green", "Right spoilers: retracted, green");
        Reads(Page("fctl_spoilers", 10), "Left spoilers: 1 and 2 full, green; 3 to 5 at 90 percent, green; 6 and 7 full, green",
            "Right spoilers: 1 and 2 at 70 percent, green; 3 to 5 at 35 percent, green; 6 and 7 at 75 percent, green");
        Assert.DoesNotContain(Page("wheel_gear_up", 12), l => l.Contains("spoilers", StringComparison.Ordinal));   // not drawn airborne with the gear up
    }

    // The stick to the left and the rudder pedal pushed (OTHH), and the rudder to the other side in the air.
    [Fact]
    public void The_surfaces_say_which_way_they_are_and_how_far()
    {
        Reads(Page("fctl_spoilers", 10), "Rudder: left 55 percent, green", "Left outer aileron: up 55 percent, green",
            "Right inner aileron: down 80 percent, green", "Left elevator: neutral, green");
        Reads(Page("fctl_airborne", 10), "Rudder: right 20 percent, green");
    }

    // One line's figures are the pilot's, on any Windows.
    [Fact]
    public void The_figures_do_not_follow_the_Windows_language()
    {
        var was = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("sv-SE");
            Reads(Page("wheel_pedals", 12), "Brake pressure: 2100 PSI, green", "Green accumulator: 3250 PSI, green");
        }
        finally { CultureInfo.CurrentCulture = was; }
    }

    // Smoke is said by where it is; a hold's smoke shuts its outlet and stops its fan.
    [Fact]
    public void Smoke_names_its_place_and_shuts_the_holds_outlets()
    {
        var all = Page("cond_smoke_everywhere", 6);
        Reads(all, "Avionics bay: SMOKE, red", "Forward cargo: SMOKE, red", "Aft and bulk cargo: SMOKE, red", "Avionics bay left, red", "Avionics bay right, green",
            "Forward cargo outlet valve: closed, amber", "Aft cargo outlet valve: closed, amber", "Bulk cargo outlet valve: closed, amber",
            "Bulk cargo extract fan: amber");
        var forward = Page("cond_smoke_forward", 6);
        Reads(forward, "Avionics bay left, green", "Avionics bay right, red", "Forward cargo outlet valve: closed, amber", "Aft cargo outlet valve: open, green");
        Assert.DoesNotContain(forward, l => l.StartsWith("Aft cargo extract fan", StringComparison.Ordinal));
        Reads(Page("cond_stand", 6), "Avionics front skin valve: open, green", "Avionics lower skin valve: open, green");
        Reads(Page("cond_two_engines", 6), "Avionics front skin valve: closed, green", "Avionics lower skin valve: closed, green");
    }

    [Fact]
    public void The_ram_air_valve_reads_on_both_its_pages()
    {
        Reads(Page("cond_ram_air", 6), "Ram air valve: open, green");
        Reads(Page("cond_two_engines", 6), "Ram air valve: closed, green");
        Reads(Page("bleed_ram_air", 5), "Ram air valve: open, green");
        Reads(Page("bleed_apu", 5), "Ram air valve: closed, green");
        Assert.DoesNotContain(Page("cond_ram_air", 6).Concat(Page("bleed_ram_air", 5)), l => l is "RAM AIR, white" or "RAM, white" or "AIR, white");
    }

    // COND's draw has both packs amber, the display component's own copy of the fault variable being a stale one; the cockpit had them
    // green, with both on, no fault and their flow up.
    [Fact]
    public void A_packs_colour_on_COND_is_the_variables_not_the_stale_copys()
    {
        Reads(Page("cond_two_engines", 6), "Pack 1, amber", "Pack 2, amber");
        Reads(Page("cond_two_engines", 6, p => p == 1 ? "green" : null), "Pack 1, green", "Pack 2, amber");
        Reads(Page("bleed_apu", 5, _ => "red"), Page("bleed_apu", 5).ToArray());   // no other page's
    }

    [Theory]
    [InlineData(0.0, 1.0, 1.0, "green")]
    [InlineData(0.0, 0.0, 0.54, null)]     // the pack just off: amber as drawn
    [InlineData(0.0, 1.0, 0.3, null)]
    [InlineData(1.0, 1.0, 1.0, "amber")]
    [InlineData(null, 1.0, 1.0, null)]     // not streamed yet: as drawn
    public void A_packs_colour(double? fault, double button, double flow, string? expected) =>
        Assert.Equal(expected, A350CondPacks.Colour(2, name => name switch
        {
            "INI_AIR_PACK2_FAULT" => fault, "INI_AIR_PACK2_BUTTON" => button, "INI_AIR_PACK2_FLOW" => flow, _ => null,
        }));

    [Fact]
    public void The_electrical_pages_say_their_transformers_feeds_and_batteries()
    {
        Reads(Page("elac_batteries", 4), "AC EMER 1 transformer: not powered, white", "ATU 1A: not powered, white", "TR EMER 2 feed: fault, amber", "TR 1 feed: fault, amber");
        Reads(Page("elac_atus_failed", 4), "ATU 1A: fault, amber", "ATU 2B: fault, amber", "AC EMER 2 transformer: powered, green", "TR EMER 1 feed: normal, white");
        Reads(Page("elac_ext_1_only", 4), "EXT 1: supplying, green", "EXT 2: not supplying, white", "ATU 1B: powered, green");
        var dc = Page("eldc_batteries", 3);
        Reads(dc, "BAT EMER 1: discharging, amber", "BAT EMER 2: discharging, amber", "BAT 2: discharging, amber", "TR EMER 1 feed: fault, amber", "STAT INV, white");
        Assert.DoesNotContain("INV, white", dc);
        Assert.Contains(Page("eldc_apu", 3), l => l == "BAT 1: charging, green");
    }

    [Fact]
    public void Every_fuel_pump_and_both_crossfeeds_read()
    {
        Reads(Page("fuel_left_pumps_failed", 8), "Left main pump: off, amber", "Left standby pump: off, amber", "Center left pump: off, amber",
            "Center right pump: standby, green", "Right main pump: running, green", "Right standby pump: running, green", "Crossfeed B valve: closed, green");
        Reads(Page("fuel_right_pumps_failed", 8), "Left standby pump: running, green", "Center right pump: off, amber", "Right main pump: off, amber",
            "Right standby pump: off, amber");
        Reads(Page("fuel_crossfeed_b", 8), "Crossfeed B valve: open, green", "Crossfeed A valve: closed, green");
    }

    [Fact]
    public void An_engines_fire_shuts_its_hydraulic_valves_and_frames_its_column()
    {
        Reads(Page("hyd_fire12", 2), "Engine 1 green fire valve: closed, amber", "Engine 1 yellow fire valve: closed, amber",
            "Engine 2 green fire valve: closed, amber", "Engine 2 yellow fire valve: closed, amber");
        Reads(Page("hyd_engines", 2), "Engine 1 green fire valve: open, green", "Engine 2 yellow fire valve: open, green");
        var eng = Page("eng_fire1", 1);
        Reads(eng, "Engine 1 alert frame: amber");
        Assert.DoesNotContain(eng, l => l.Contains("start sequence", StringComparison.Ordinal));
    }
}
