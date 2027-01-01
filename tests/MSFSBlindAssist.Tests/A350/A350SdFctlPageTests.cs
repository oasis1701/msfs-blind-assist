using System.Globalization;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

// The F/CTL system page on 2.0.0 (plan v2-05 Task 8; its actuators and computers 2026-12-19, rule A350-38): the rudder and pitch trims;
// the flight control computers and the slat and flap systems where the page draws them; then, from the top of the page, each group of
// actuators named, with each elevator's and aileron's pointer over its own, "neutral" on its scale's middle mark or off it the way it
// runs and how far of the half scale ("up 55 percent", "full down"); the rudder's bar the same, left or right, and each wing's seven spoilers. An actuator is said as its box draws it: its hydraulic system's letter, or
// "electric" for the lightning symbol, its color, and "failed" in an amber frame.
// Fixtures: v2_sd_fctl_apu (no hydraulic pressure: the surfaces hang off neutral, amber), _switched, _engines (both at idle, flaps 1+F:
// elevators neutral, ailerons drooped), _eng1_only, _eng2_only (one engine: every surface neutral), of 2026-12-19 _hyd_elec and _deflected
// (the electric pumps switched on gave no pressure: the controls held at full travel, flaps lever 2 and speed brake full moved no
// surface), _airborne, and with the ECAM panel's MORE key pressed _more (the live aircraft parked after a flight, no pressure),
// _engines_more and _airborne_more (the same states with MORE on). Checked against each capture's drawn texts and shapes.
[Collection("A350SdSymbolsState")]
public class A350SdFctlPageTests
{
    private static IReadOnlyList<string> Fctl(string fixture) => A350SdEngPageTests.Body(fixture, 10);

    [Theory]
    [InlineData("fctl_apu")]
    [InlineData("fctl_switched")]
    [InlineData("fctl_engines")]
    [InlineData("fctl_eng1_only")]
    [InlineData("fctl_eng2_only")]
    [InlineData("fctl_hyd_elec")]
    [InlineData("fctl_deflected")]
    [InlineData("fctl_airborne")]
    [InlineData("fctl_more")]
    [InlineData("fctl_engines_more")]
    [InlineData("fctl_airborne_more")]
    public void Every_value_is_named(string fixture) => A350SdEngPageTests.ReadsEveryValueNamed(fixture, 10, "F/Ctl page");

    // What the owner heard on 2026-12-19: fifteen lines that were a letter or two ("Y, amber", "G Y, amber"). No line of the page is a
    // text read as drawn but the MORE prompt: every other line names what it says.
    [Theory]
    [InlineData("fctl_apu")]
    [InlineData("fctl_switched")]
    [InlineData("fctl_engines")]
    [InlineData("fctl_hyd_elec")]
    [InlineData("fctl_deflected")]
    [InlineData("fctl_airborne")]
    [InlineData("fctl_more")]
    [InlineData("fctl_engines_more")]
    [InlineData("fctl_airborne_more")]
    public void No_line_is_a_lone_letter(string fixture) =>
        Assert.All(Fctl(fixture).Where(l => !l.Contains(": ", StringComparison.Ordinal)), l => Assert.StartsWith("MORE, ", l));

    private static readonly string[] Surfaces =
        { "Left elevator", "Right elevator", "Left outer aileron", "Left inner aileron", "Right inner aileron", "Right outer aileron" };

    /// <summary>The page from the rudder down with no hydraulic pressure: every hydraulic actuator's letter amber, the rudder's two and the
    /// inner flaps' two in an amber frame, every electric actuator green, the elevators and ailerons hanging full down.</summary>
    private static readonly string[] NoPressure =
    {
        "Rudder: neutral, green", "Rudder actuators: Y amber failed, G amber failed, electric green",
        "Left elevator: full down, amber", "Left elevator actuators: G amber, electric green",
        "Right elevator: full down, amber", "Right elevator actuators: Y amber, electric green",
        "Pitch trim actuators: electric green, electric green",
        "Slats actuators: electric green, Y amber",
        "Left outer aileron: full down, amber", "Left outer aileron actuators: G amber, Y amber",
        "Left inner aileron: full down, amber", "Left inner aileron actuators: Y amber, electric green",
        "Left spoilers: 1 to 4 retracted, amber; 5 retracted, green; 6 and 7 retracted, amber",
        "Right spoilers: 1 to 4 retracted, amber; 5 retracted, green; 6 and 7 retracted, amber",
        "Right inner aileron: full down, amber", "Right inner aileron actuators: Y amber, electric green",
        "Right outer aileron: full down, amber", "Right outer aileron actuators: G amber, Y amber",
        "Inner flaps actuators: Y amber failed, G amber failed",
        "Outer flaps actuators: Y amber, G amber, electric green",
    };

    /// <summary>The same with both systems at pressure and MORE pressed: every actuator green, none framed.</summary>
    private static string[] AtPressure(string elevators, string rudder) => new[]
    {
        $"Rudder: {rudder}, green",
        "Rudder actuators: Y green, G green, electric green",
        $"Left elevator: {elevators}, green", "Left elevator actuators: G green, electric green",
        $"Right elevator: {elevators}, green", "Right elevator actuators: Y green, electric green",
        "Pitch trim actuators: electric green, electric green",
        "Slats actuators: electric green, Y green",
        "Left outer aileron: neutral, green", "Left outer aileron actuators: G green, Y green",
        "Left inner aileron: neutral, green", "Left inner aileron actuators: Y green, electric green",
        "Left spoilers: retracted, green", "Right spoilers: retracted, green",
        "Right inner aileron: neutral, green", "Right inner aileron actuators: Y green, electric green",
        "Right outer aileron: neutral, green", "Right outer aileron actuators: G green, Y green",
        "Inner flaps actuators: Y green, G green",
        "Outer flaps actuators: Y green, G green, electric green",
    };

    private static readonly string[] Computers =
    {
        "PRIM: 1 green, 2 green, 3 green", "SEC: 1 green, 2 green, 3 green", "Slats systems: 1 green, 2 green", "Flaps systems: 1 green, 2 green",
    };

    // Engines off on APU power: the page draws every actuator's box. The labels SLATS, FLAPS, INNER and OUTER are in their groups' names;
    // INNER's amber is the two inner flap actuators' "failed" (the aircraft draws both from one check).
    [Fact]
    public void On_apu_power_reads_whole()
    {
        Assert.Equal(new[] { "MORE, grey", "Rudder trim: 0.0, cyan", "Pitch trim: 1.0 UP, green" }.Concat(NoPressure), Fctl("fctl_apu"));
    }

    // Both engines at idle, flaps 1+F: no actuator drawn (the page draws them only with a system's pressure low, both flight control data
    // concentrators failed, or MORE pressed); the elevators on their neutral mark, the ailerons drooped with the flaps, green.
    [Fact]
    public void Both_engines_running_read_whole()
    {
        Assert.Equal(new[]
        {
            "MORE, grey", "Rudder trim: 0.0, cyan", "Pitch trim: 5.7 UP, green",
            "Rudder: neutral, green",
            "Left elevator: neutral, green", "Right elevator: neutral, green",
            
            "Left outer aileron: down 50 percent, green", "Left inner aileron: down 50 percent, green", "Left spoilers: retracted, green",
            "Right spoilers: retracted, green", "Right inner aileron: down 50 percent, green", "Right outer aileron: down 50 percent, green",
        }, Fctl("fctl_engines"));
    }

    // One engine running, flaps up: every surface neutral, green (the ailerons' pair: neutral here, off it in _apu and _engines).
    [Fact]
    public void One_engine_running_reads_every_surface_neutral()
    {
        var expected = new[] { "MORE, grey", "Rudder trim: 0.0, cyan", "Pitch trim: 4.4 UP, green" }
            .Append("Rudder: neutral, green").Concat(Surfaces.Take(4).Select(s => $"{s}: neutral, green"))
            .Concat(new[] { "Left spoilers: retracted, green", "Right spoilers: retracted, green" }).Concat(Surfaces.Skip(4).Select(s => $"{s}: neutral, green")).ToList();
        Assert.Equal(expected, Fctl("fctl_eng1_only"));
        Assert.Equal(expected, Fctl("fctl_eng2_only"));
    }

    // Airborne (v2_sd_fctl_airborne, 2026-12-19: about 9000 ft in a climb): the scales carry no end lines there, and every surface still reads, the elevators' pointers at an end of their scales, the
    // ailerons' on the middle mark.
    [Fact]
    public void Airborne_reads_whole()
    {
        Assert.Equal(new[]
        {
            "MORE, grey", "Rudder trim: 0.0, cyan", "Pitch trim: 13.7 UP, green",
            
            "Rudder: right 20 percent, green", "Left elevator: full up, green", "Right elevator: full up, green",
            "Left outer aileron: neutral, green", "Left inner aileron: neutral, green",
            "Left spoilers: retracted, green", "Right spoilers: retracted, green", "Right inner aileron: neutral, green",
            "Right outer aileron: neutral, green",
        }, Fctl("fctl_airborne"));
    }

    // The electric pumps switched on gave no pressure (HYD reads 0 PSI): with the controls held at full travel, flaps lever 2 and the
    // speed brake lever full, no pointer moved, so _deflected reads as _hyd_elec; both as _apu but the pitch trim. The white rings drawn at
    // each aileron's droop mark in _deflected (and _engines) read nothing: no figure or label says what they stand at.
    [Fact]
    public void The_controls_held_without_pressure_moved_no_surface()
    {
        Assert.Equal(Fctl("fctl_hyd_elec"), Fctl("fctl_deflected"));
        Assert.Equal(Fctl("fctl_apu").Select(l => l.StartsWith("Pitch trim:", StringComparison.Ordinal) ? "Pitch trim: 4.4 UP, green" : l),
            Fctl("fctl_deflected"));
    }

    // The bus tie off (the switched capture): the page draws the slat systems, top right, system 2's box an amber X. Until 2026-12-19 this
    // read "Slats: 1, green" and "X, amber", as if the 1 were the slats' position: the aircraft's DrawSlats draws the two systems' boxes.
    [Fact]
    public void A_slat_system_without_power_reads_x()
    {
        Assert.Equal(new[] { "MORE, grey", "Rudder trim: 0.0, cyan", "Pitch trim: 1.0 UP, green", "Slats systems: 1 green, X amber" }
            .Concat(NoPressure), Fctl("fctl_switched"));
    }

    // MORE pressed on the ground with no pressure (the live aircraft, 2026-12-19): the three PRIMs, the three SECs and the two slat and
    // flap systems, each number green in its box, then the page as without MORE.
    [Fact]
    public void More_reads_the_computers_over_the_actuators()
    {
        Assert.Equal(new[] { "MORE, white", "Rudder trim: 0.0, cyan", "Pitch trim: 1.0 UP, green" }.Concat(Computers).Concat(NoPressure),
            Fctl("fctl_more"));
    }

    // MORE pressed with both systems at pressure, on the ground with the engines running and in the climb: every actuator green and
    // none framed; INNER white.
    [Fact]
    public void More_at_pressure_reads_every_actuator_green()
    {
        Assert.Equal(new[] { "MORE, white", "Rudder trim: 0.0, cyan", "Pitch trim: 1.0 UP, green" }.Concat(Computers)
            .Concat(AtPressure("down 20 percent", "left 10 percent")), Fctl("fctl_engines_more"));
        Assert.Equal(new[] { "MORE, white", "Rudder trim: 0.0, cyan", "Pitch trim: 13.7 UP, green" }.Concat(Computers)
            .Concat(AtPressure("full up", "right 20 percent")), Fctl("fctl_airborne_more"));
    }

    private static IReadOnlyList<string> Changed(string fixture, Func<DrawnShape, bool> without)
    {
        var lines = A350SdText.Build(A350SdPageTests.Unit(fixture, own => own with { Shapes = own.Shapes!.Where(s => !without(s)).ToList() }), 10)
            .Split("\r\n");
        return lines.Skip(1).TakeWhile(l => l != "Permanent data:").ToList();
    }

    // A box whose content cannot be read names nothing: the group's line is left out, noted once as not read, and its letters stay on
    // the page as drawn, so nothing a sighted pilot sees is dropped. Here the rudder's electric actuator with its lightning symbol gone.
    [Fact]
    public void A_group_with_an_empty_box_is_left_as_drawn()
    {
        using var unread = A350SdSymbols.WatchUnread();
        var lines = Changed("fctl_apu", s => s.Kind == "fill" && Math.Abs(s.X0 - 305) < 1 && Math.Abs(s.Y0 - 444) < 1);
        Assert.DoesNotContain(lines, l => l.StartsWith("Rudder actuators", StringComparison.Ordinal));
        Assert.Contains("Y, amber", lines);
        Assert.Contains("G, amber", lines);
        Assert.Contains("Left elevator actuators: G amber, electric green", lines);
        Assert.Equal(new[] { "F/CTL Rudder actuators: box 3 is empty" }, unread.Seen);
    }

    // A letter in a color the aircraft does not use for an actuator (here white) is not named green or amber by guess: its
    // group is left unread and the letter stays on the page as drawn.
    [Fact]
    public void A_letter_in_an_unknown_color_leaves_its_group_as_drawn()
    {
        using var unread = A350SdSymbols.WatchUnread();
        var lines = A350SdText.Build(A350SdPageTests.Unit("fctl_apu", own => own with
        {
            Texts = own.Texts.Select(t => t.Text.Trim() == "G" && Math.Abs(t.X - 240) < 2 && Math.Abs(t.Y - 627) < 2 && t.ColourName == "amber"
                ? t with { Colour = new A350Rgba(1, 1, 1, 1) } : t).ToList(),
        }), 10).Split("\r\n");
        Assert.DoesNotContain(lines, l => l.StartsWith("Left elevator actuators", StringComparison.Ordinal));
        Assert.Contains("G, white", lines);
        Assert.Contains("Left elevator: full down, amber", lines);
        Assert.Equal(new[] { "F/CTL Left elevator actuators: box 1 drawn white" }, unread.Seen);
    }

    // The boxes of a group are drawn together: with one of the rudder's three gone, the two left are not said as if they were all.
    [Fact]
    public void A_group_drawn_in_part_is_left_as_drawn()
    {
        using var unread = A350SdSymbols.WatchUnread();
        var lines = Changed("fctl_apu", s => s.Kind == "fill" && Math.Abs(s.X0 - 300) < 1 && Math.Abs(s.Y0 - 407) < 1 && A350Rgba.NameOf(s.Colour) == "grey");
        Assert.DoesNotContain(lines, l => l.StartsWith("Rudder actuators", StringComparison.Ordinal));
        Assert.Contains("Y, amber", lines);
        Assert.Contains("G, amber", lines);
        Assert.Equal(new[] { "F/CTL Rudder actuators: 2 of its 3 boxes drawn" }, unread.Seen);
    }

    // INNER is in its group's name only while its amber says no more than the line does: with one inner flap actuator unframed, the
    // label drawn amber stays on the page as drawn.
    [Fact]
    public void A_label_whose_color_the_line_does_not_say_stays_as_drawn()
    {
        var lines = Changed("fctl_apu", s => s.Kind == "stroke" && Math.Abs(s.X0 - 359) < 1 && Math.Abs(s.Y0 - 881) < 1 && A350Rgba.NameOf(s.Colour) == "amber");
        Assert.Contains("Inner flaps actuators: Y amber failed, G amber", lines);
        Assert.Contains("INNER, amber", lines);
        Assert.DoesNotContain("INNER, amber", Fctl("fctl_apu"));
        Assert.DoesNotContain(lines, l => l.StartsWith("OUTER", StringComparison.Ordinal) || l.StartsWith("SLATS", StringComparison.Ordinal)
            || l.StartsWith("FLAPS", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void The_page_reads_the_same_in_a_comma_culture(string culture)
    {
        var expected = Fctl("fctl_engines");
        var more = Fctl("fctl_more");
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            Assert.Equal(expected, Fctl("fctl_engines"));
            Assert.Contains("Pitch trim: 5.7 UP, green", Fctl("fctl_engines"));
            Assert.Contains("Rudder trim: 0.0, cyan", Fctl("fctl_engines"));
            Assert.Equal(more, Fctl("fctl_more"));
            Assert.Contains("Pitch trim: 1.0 UP, green", Fctl("fctl_more"));
        }
        finally { CultureInfo.CurrentCulture = saved; }
    }
}
