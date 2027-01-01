using System.Globalization;
using System.Text.RegularExpressions;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

// The COND system page on 2.0.0 (plan v2-05 Task 6): the cockpit's, the cabin's (a range, or with hot air 1 off its seven zones,
// numbered front to aft) and the holds' temperatures, the avionics ventilation, the packs' numbers, then the hot air valves and their
// outlets. Fixtures: v2_sd_cond_apu, _switched (pack 1 and hot air 1 off), _engines, _eng1_only (engine 2 shut down: pack 2 off).
// Checked against each capture (task 6 report).
[Collection("A350SdSymbolsState")]
public class A350SdCondPageTests
{
    private static IReadOnlyList<string> Cond(string fixture) => A350SdEngPageTests.Body(fixture, 6);

    [Theory]
    [InlineData("cond_apu")]
    [InlineData("cond_switched")]
    [InlineData("cond_engines")]
    [InlineData("cond_eng1_only")]
    [InlineData("cond_eng2_only")]
    public void No_value_reads_bare(string fixture)
    {
        A350SdEngPageTests.ReadsEveryValueNamed(fixture, 6, "Cond page");
        var lines = Cond(fixture);
        // "dC" (drawn as a cyan "d" and "C" at the page's left) is the unit the values say as °C, never a line of its own.
        Assert.DoesNotContain(lines, l => l.StartsWith("d", StringComparison.Ordinal) || l.StartsWith("C,", StringComparison.Ordinal));
    }

    [Fact]
    public void The_cabin_as_a_range_reads_whole()
    {
        Assert.Equal(new[]
        {
            "MORE, grey", "Cockpit temperature: 20 °C, green", "Cabin temperature: 20 TO 20 °C, green", "CRG, white",
            "Avionics: VENT, green", "Forward cargo temperature: 12 °C, green", "Bulk cargo temperature: 14 °C, green",
            "MIX AIR, white", "HOT AIR 1, white", "HOT AIR 2, white", "Pack 1, green", "Pack 2, green",
            "Hot air 1 valve: open, green", "Hot air 2 valve: open, green", "Hot air 1 outlet: flow, green", "Hot air 2 outlet: flow, green",
            "Ram air valve: closed, green", "Avionics front skin valve: open, green", "Avionics lower skin valve: open, green",
            "Forward cargo outlet valve: open, green", "Aft cargo outlet valve: open, green", "Bulk cargo outlet valve: open, green",
        }, Cond("cond_apu"));
    }

    // Hot air 1 off: the cabin's seven zones, each "H" read with the zone under it (the page draws no zone names: numbered front to aft,
    // a ruling), both hot air valves shut (hot air 2 for want of bleed, pack 2 amber) and their outlets not drawn: nothing is said of an
    // outlet not drawn, as its place's box crosses the cabin's own duct (task 6 report).
    [Fact]
    public void The_cabin_by_zones_reads_whole()
    {
        var zones = Enumerable.Range(1, 7).Select(n => $"Cabin zone {n}: H, amber");
        var temperatures = Enumerable.Range(1, 7).Select(n => $"Cabin zone {n} temperature: 18 °C, green");
        Assert.Equal(new[] { "MORE, grey", "Cockpit: H, amber" }.Concat(zones).Append("Cockpit temperature: 18 °C, green")
            .Concat(temperatures).Concat(new[]
            {
                "Forward cargo: H, amber", "CRG, white", "Avionics: VENT, amber",
                "Avionics bay left, green", "Avionics bay right, amber",
                "Forward cargo temperature: 12 °C, green", "Bulk cargo temperature: 13 °C, green",
                "MIX AIR, white", "HOT AIR 1, white", "HOT AIR 2, white", "Pack 1, amber", "Pack 2, amber",
                "Hot air 1 valve: closed, green", "Hot air 2 valve: closed, green",
                "Ram air valve: closed, green", "Avionics front skin valve: open, green", "Avionics lower skin valve: open, green",
                "Forward cargo outlet valve: open, green", "Aft cargo outlet valve: open, green", "Bulk cargo outlet valve: open, green",
                "Forward cargo extract fan: amber", "Bulk cargo extract fan: amber",
            }), Cond("cond_switched"));
    }

    // The owner's COND page at the stand at KJFK (the A350-1000 on external power, packs off, 2026-12-21 15:57; he looked for the
    // cabin's range and found none): with no hot air the aircraft draws the cabin by zones, each with its own temperature, here one
    // digit wide, and no range. Every figure is still named.
    [Fact]
    public void At_the_stand_with_the_packs_off_the_cabin_reads_by_zones()
    {
        var p = Cond("cond_stand");
        A350SdEngPageTests.ReadsEveryValueNamed("cond_stand", 6, "Cond page");
        Assert.DoesNotContain(p, l => l.StartsWith("Cabin temperature", StringComparison.Ordinal));
        Assert.Equal(new[] { 9, 8, 8, 9, 8, 9, 10 }.Select((t, i) => $"Cabin zone {i + 1} temperature: {t} °C, green"),
            p.Where(l => Regex.IsMatch(l, @"^Cabin zone \d temperature")));
        Assert.Equal(Enumerable.Range(1, 7).Select(n => $"Cabin zone {n}: H, amber"), p.Where(l => Regex.IsMatch(l, @"^Cabin zone \d:")));
        Assert.Contains("Cockpit temperature: 9 °C, green", p);
        Assert.Contains("Forward cargo temperature: 10 °C, green", p);
        Assert.Contains("Bulk cargo temperature: 9 °C, green", p);
        Assert.Equal(new[] { "Pack 1, amber", "Pack 2, amber" }, p.Where(l => l.StartsWith("Pack ", StringComparison.Ordinal)));
        Assert.Equal(new[] { "Hot air 1 valve: closed, green", "Hot air 2 valve: closed, green" }, p.Where(l => l.StartsWith("Hot air", StringComparison.Ordinal)));
    }

    // Pairs: the hot air valves (86, 759 and 708, 759, on their upright ducts) v2_sd_cond_apu / _switched, and hot air 2's again
    // v2_sd_cond_engines / _eng1_only; each outlet (a 313 by 21 px duct about 241, 730 and 553, 730) drawn green while its valve is open,
    // not drawn while shut.
    [Fact]
    public void Engine_1_only_reads_hot_air_2_shut()
    {
        using var unread = A350SdSymbols.WatchUnread();
        var p = Cond("cond_eng1_only");
        Assert.Contains("Cabin temperature: 19 TO 20 °C, green", p);
        Assert.Contains("Pack 2, amber", p);
        Assert.Equal(new[] { "Hot air 1 valve: open, green", "Hot air 2 valve: closed, green", "Hot air 1 outlet: flow, green" },
            p.Where(l => l.StartsWith("Hot air", StringComparison.Ordinal)));
        Assert.Equal(new[] { "Hot air 1 valve: open, green", "Hot air 2 valve: open, green", "Hot air 1 outlet: flow, green",
            "Hot air 2 outlet: flow, green" }, Cond("cond_engines").Where(l => l.StartsWith("Hot air", StringComparison.Ordinal)));
        Assert.Empty(unread.Seen);
        Assert.DoesNotContain(p, l => Regex.IsMatch(l, @"^Cabin zone"));
    }

    // The mirror, v2_sd_cond_eng2_only (plan v2-05 Task 7, requirement 8): hot air 1 shut on engine 1's side, at the place Task 6
    // measured; hot air 2 open with its outlet drawn.
    [Fact]
    public void Engine_2_only_reads_hot_air_1_shut()
    {
        using var unread = A350SdSymbols.WatchUnread();
        var p = Cond("cond_eng2_only");
        Assert.Contains("Cabin temperature: 19 TO 20 °C, green", p);
        Assert.Equal(new[] { "Hot air 1 valve: closed, green", "Hot air 2 valve: open, green", "Hot air 2 outlet: flow, green" },
            p.Where(l => l.StartsWith("Hot air", StringComparison.Ordinal)));
        Assert.Empty(unread.Seen);
    }

    // The owner, owner check 16 (2026-12-20): "Yes, one range". The page draws the cabin's range as three texts, a green figure, a white
    // "TO" and a green figure; it is said as one range in the figures' color, never "19, green; TO, white; 20 °C, green" (heard as
    // "19 green to white 21 degrees"). The same in a comma culture: the range holds no decimal, and nothing formats it.
    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void The_cabins_range_is_said_as_one_range_in_the_figures_color(string culture)
    {
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            var lines = A350SdPage.Read(A350SdPageTests.Rows("cond_eng1_only"), 6);
            Assert.Contains("Cabin temperature: 19 TO 20 °C, green", lines);
            Assert.DoesNotContain(lines, l => l.Contains("TO, white", StringComparison.Ordinal));
        }
        finally { CultureInfo.CurrentCulture = saved; }
    }

    /// <summary>The page's rows with the cabin range's figures recolored: the one left of its "TO" and the one right of it.</summary>
    private static IReadOnlyList<IReadOnlyList<DrawnCell>> RangeColored(string? left, string? right)
    {
        var rows = A350SdPageTests.Rows("cond_eng1_only");
        var to = rows.SelectMany(r => r).Single(c => c.Text.Trim() == "TO");
        bool Beside(DrawnCell c, bool leftOf) => c != to && Math.Abs(c.Y - to.Y) <= 8 && (leftOf ? to.X - c.X is > 0 and < 80 : c.X - to.X is > 0 and < 80);
        return rows.Select(r => (IReadOnlyList<DrawnCell>)r.Select(c =>
            left != null && Beside(c, true) ? c with { Colour = left } : right != null && Beside(c, false) ? c with { Colour = right } : c).ToList()).ToList();
    }

    // Both figures amber (a state no capture shows, made from one that is green): one range still, in their color.
    [Fact]
    public void A_range_whose_figures_are_both_amber_is_one_amber_range() =>
        Assert.Contains("Cabin temperature: 19 TO 20 °C, amber", A350SdPage.Read(RangeColored("amber", "amber"), 6));

    // The controller's call, the owner's to overturn: two figures of different colors keep each its own color, as before.
    [Fact]
    public void A_range_whose_figures_differ_in_color_keeps_each_its_own()
    {
        Assert.Contains("Cabin temperature: 19, green; TO, white; 20 °C, amber", A350SdPage.Read(RangeColored(null, "amber"), 6));
        Assert.Contains("Cabin temperature: 19, amber; TO, white; 20 °C, green", A350SdPage.Read(RangeColored("amber", null), 6));
    }

    // No COND fixture draws a decimal: the lines are the same whatever the culture.
    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void The_page_reads_the_same_in_a_comma_culture(string culture)
    {
        var expected = Cond("cond_switched");
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            Assert.Equal(expected, Cond("cond_switched"));
        }
        finally { CultureInfo.CurrentCulture = saved; }
    }
}
