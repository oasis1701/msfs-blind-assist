using System.Globalization;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

// The DOOR system page on 2.0.0 (plan v2-05 Task 8): each door one line in the cabin's order (1L, 1R to 4R, then the forward, aft and
// bulk cargo doors), its state read from its symbol and a passenger door's armed slide (the white SLIDE drawn beside it) in the same
// line; then the oxygen column (OXYGEN, CAPT and F/O with their pressures) and the rain repellent level. Fixtures: v2_sd_door_apu, _engines,
// _eng1_only, _eng2_only (every door closed; slides disarmed in _apu, armed in the three others), _switched (no door data: amber X and
// XX, read as drawn in 1.2.8's words), and the four of 2026-12-19: _1l_open_armed, _1l_fwd_cargo_open, _all_open, _all_armed.
// Checked against each capture's drawn texts and shapes (task 8 report).
[Collection("A350SdSymbolsState")]
public class A350SdDoorPageTests
{
    private static IReadOnlyList<string> Door(string fixture) => A350SdEngPageTests.Body(fixture, 11);

    [Theory]
    [InlineData("door_apu")]
    [InlineData("door_switched")]
    [InlineData("door_engines")]
    [InlineData("door_eng1_only")]
    [InlineData("door_eng2_only")]
    [InlineData("door_1l_open_armed")]
    [InlineData("door_1l_fwd_cargo_open")]
    [InlineData("door_all_open")]
    [InlineData("door_all_armed")]
    public void Every_value_is_named(string fixture) => A350SdEngPageTests.ReadsEveryValueNamed(fixture, 11, "Door page");

    private static readonly string[] Passenger = { "1L", "1R", "2L", "2R", "3L", "3R", "4L", "4R" };

    private static readonly string[] Cargo = { "Forward cargo door", "Aft cargo door", "Bulk cargo door" };

    private static readonly string[] Oxygen =
    {
        "OXYGEN, white", "CAPT, white", "Captain oxygen pressure: 1884 PSI, green", "F/O, white",
        "First officer oxygen pressure: 1862 PSI, green", "Rain repellent level: NORM, green",
    };

    private static readonly string[] AllArmed = Passenger.Select(d => $"Door {d}: closed, green; slide armed, white")
        .Concat(Cargo.Select(d => $"{d}: closed, green")).Concat(Oxygen).ToArray();

    // Every door closed, the eight slides armed (the tablet's "Arm All Doors"): each passenger door's white SLIDE said in its line as
    // "slide armed", never as a line of its own.
    [Fact]
    public void Every_door_closed_and_armed_reads_whole()
    {
        Assert.Equal(AllArmed, Door("door_all_armed"));
        Assert.DoesNotContain(Door("door_all_armed"), l => l.Contains("slide: ", StringComparison.Ordinal));
        // Both engines running, one engine running: every slide armed, every door closed, as drawn.
        Assert.Equal(AllArmed, Door("door_engines"));
        Assert.Equal(AllArmed, Door("door_eng1_only"));
        Assert.Equal(AllArmed, Door("door_eng2_only"));
    }

    // All eight passenger doors and the three cargo doors open, slides disarmed: each door's symbol an amber fill, said "open, amber"
    // (1.2.8's words); the number drawn in it is black on the fill, a caption the line already names, never a line of its own.
    [Fact]
    public void Every_door_open_reads_whole()
    {
        Assert.Equal(Passenger.Select(d => $"Door {d}: open, amber").Concat(Cargo.Select(d => $"{d}: open, amber")).Concat(Oxygen),
            Door("door_all_open"));
    }

    [Fact]
    public void Every_door_reads_open_when_open()
    {
        var open = Door("door_all_open").Take(11).ToList();
        Assert.Equal(11, open.Count(l => l.Contains(": open, amber", StringComparison.Ordinal)));
        Assert.DoesNotContain(Door("door_all_open"), l => l.Contains("closed", StringComparison.Ordinal));
        Assert.Equal(Passenger.Select(d => $"Door {d}: closed, green; slide armed, white"),
            Door("door_all_armed").Where(l => l.Contains("slide armed", StringComparison.Ordinal)));
    }

    // One door at a time: door 1L open with the others armed (its slide not drawn while it is open: nothing said of it), door 1L and the
    // forward cargo door open with every slide disarmed. A disarmed slide draws nothing; nothing drawn is not proven "disarmed" (an open
    // door draws no slide either), so the line says nothing of it.
    [Fact]
    public void One_door_open_reads_in_its_line()
    {
        var oneOpen = Door("door_1l_open_armed");
        Assert.Equal(new[] { "Door 1L: open, amber" }.Concat(Passenger.Skip(1).Select(d => $"Door {d}: closed, green; slide armed, white"))
            .Concat(Cargo.Select(d => $"{d}: closed, green")).Concat(Oxygen), oneOpen);
        var cargo = Door("door_1l_fwd_cargo_open");
        Assert.Equal(new[] { "Door 1L: open, amber" }.Concat(Passenger.Skip(1).Select(d => $"Door {d}: closed, green"))
            .Concat(new[] { "Forward cargo door: open, amber", "Aft cargo door: closed, green", "Bulk cargo door: closed, green" })
            .Concat(Oxygen), cargo);
        // Engines off on APU power: every door closed, every slide disarmed.
        Assert.Equal(Passenger.Select(d => $"Door {d}: closed, green").Concat(Cargo.Select(d => $"{d}: closed, green")).Concat(Oxygen),
            Door("door_apu"));
    }

    // No door data (the switched capture): no door symbol is drawn, so none is said; each door's amber X and each slide's amber XX read
    // as drawn, in 1.2.8's words ("Door 4R: X, amber", "Door 1L slide: XX, amber"), as do the avionics door's and the escape hatch's.
    [Fact]
    public void No_door_data_reads_the_placeholders()
    {
        var p = Door("door_switched");
        foreach (var d in Passenger)
        {
            Assert.Contains($"Door {d}: X, amber", p);
            Assert.Contains($"Door {d} slide: XX, amber", p);
        }
        foreach (var line in new[] { "Avionics door: X, amber", "Escape hatch: X, amber", "Forward cargo door: X, amber", "Aft cargo door: X, amber",
                     "Bulk cargo door: X, amber" })
            Assert.Contains(line, p);
        Assert.DoesNotContain(p, l => l.Contains("closed", StringComparison.Ordinal) || l.Contains("open", StringComparison.Ordinal));
        Assert.Equal(Oxygen, p.Skip(p.Count - Oxygen.Length));
    }

    // No DOOR value is drawn with a decimal: the lines, its largest number (the captain's 1884 PSI) among them, are the same whatever the
    // culture.
    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void The_page_reads_the_same_in_a_comma_culture(string culture)
    {
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            Assert.Equal(AllArmed, Door("door_all_armed"));
            Assert.Contains("Captain oxygen pressure: 1884 PSI, green", Door("door_all_armed"));
        }
        finally { CultureInfo.CurrentCulture = saved; }
    }
}
