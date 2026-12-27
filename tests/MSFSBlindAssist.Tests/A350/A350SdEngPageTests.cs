using System.Globalization;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

// The ENG system page on 2.0.0 (plan v2-05 Task 6): what the engine display no longer draws (N2, N3, fuel flow, the oil, the
// vibrations, during a start the ignition letter and the start valve pressures), each named per engine, then the start valve and the
// start sequence. Fixtures: v2_sd_eng_apu (engines off), _switched (engines off), _engines (both at idle), _eng1_only (engine 2 shut
// down), and v2_sd_eng_start_t00 to _t70 (engine 2's start, seconds after its master lever went ON at IGN START).
// The expected lines were checked against each capture's drawn texts and shapes (task 6 report).
[Collection("A350SdSymbolsState")]
public class A350SdEngPageTests
{
    /// <summary>The SD window's text of a v2 capture between its title and the permanent data: the page's values, then its symbols.</summary>
    internal static IReadOnlyList<string> Body(string fixture, double page)
    {
        var lines = A350SdText.Build(A350SdPageTests.Unit(fixture), page).Split("\r\n");
        return lines.Skip(1).TakeWhile(l => l != "Permanent data:").ToList();
    }

    private static IReadOnlyList<string> Eng(string fixture) => Body(fixture, 1);

    /// <summary>A page's fixture read as the SD window reads it: titled <paramref name="title"/>, no line with a bare number, no figure
    /// left unnamed and no symbol of its table left unread (plan v2-05 Task 7, requirement 8: every new fixture of a page).</summary>
    internal static void ReadsEveryValueNamed(string fixture, double page, string title)
    {
        using var unnamed = A350SdPage.WatchUnnamed();
        using var unread = A350SdSymbols.WatchUnread();
        var lines = A350SdText.Build(A350SdPageTests.Unit(fixture), page).Split("\r\n");
        Assert.Equal(title, lines[0]);
        Assert.All(lines, l => Assert.Null(A350SdPageTests.BareNumber(l)));
        Assert.Empty(unnamed.Seen);
        Assert.Empty(unread.Seen);
    }

    [Theory]
    [InlineData("eng_apu")]
    [InlineData("eng_switched")]
    [InlineData("eng_engines")]
    [InlineData("eng_eng1_only")]
    [InlineData("eng_eng2_only")]
    [InlineData("eng_start_t00")]
    [InlineData("eng_start_t15")]
    [InlineData("eng_start_t35")]
    [InlineData("eng_start_t50")]
    [InlineData("eng_start_t70")]
    [InlineData("eng_start1_t00")]
    [InlineData("eng_start1_t05")]
    [InlineData("eng_start1_t15")]
    [InlineData("eng_start1_t35")]
    [InlineData("eng_start1_t40")]
    [InlineData("eng_start1_t60")]
    [InlineData("eng_start1_t90")]
    public void No_value_reads_bare(string fixture) => ReadsEveryValueNamed(fixture, 1, "Engine page");

    [Fact]
    public void Both_engines_at_idle_read_whole()
    {
        Assert.Equal(new[]
        {
            "Engine 1 fuel flow: 790 KG/H, green", "Engine 2 fuel flow: 780 KG/H, green",
            "Engine 1 N2: 57.9 %, green", "Engine 2 N2: 58.2 %, green",
            "Engine 1 N3: 64.6 %, green", "Engine 2 N3: 64.6 %, green",
            "Engine 1 oil quantity: 17.1 QT, green", "Engine 2 oil quantity: 17.3 QT, green",
            "Engine 1 oil temperature: 114 °C, green", "Engine 2 oil temperature: 117 °C, green",
            "Engine 1 oil pressure: 123 PSI, green", "Engine 2 oil pressure: 123 PSI, green",
            "Engine 1 vibration N1: 0.1, green", "Engine 2 vibration N1: 0.0, green",
            "Engine 1 vibration N2: 0.2, green", "Engine 2 vibration N2: 0.2, green",
            "Engine 1 vibration N3: 0.1, green", "Engine 2 vibration N3: 0.2, green",
        }, Eng("eng_engines"));
    }

    // Engine 2 at 50 s into its start: the ignition letter under IGN (its label folded), the start valve pressures under it (PSI drawn
    // once between them), the start valve closed again (N3 52.0) and the start box still drawn round engine 2's column.
    [Fact]
    public void Engine_2s_start_reads_whole()
    {
        Assert.Equal(new[]
        {
            "Engine 1 fuel flow: 790 KG/H, green", "Engine 2 fuel flow: 720 KG/H, green",
            "Engine 1 N2: 57.9 %, green", "Engine 2 N2: 32.1 %, green",
            "Engine 1 N3: 64.6 %, green", "Engine 2 N3: 52.0 %, green",
            "Engine 1 oil quantity: 16.8 QT, green", "Engine 2 oil quantity: 17.1 QT, green",
            "Engine 1 oil temperature: 114 °C, green", "Engine 2 oil temperature: 3 °C, green",
            "Engine 1 oil pressure: 122 PSI, green", "Engine 2 oil pressure: 84 PSI, green",
            "Engine 1 vibration N1: 0.1, green", "Engine 2 vibration N1: 0.0, green",
            "Engine 1 vibration N2: 0.2, green", "Engine 2 vibration N2: 0.0, green",
            "Engine 1 vibration N3: 0.1, green", "Engine 2 vibration N3: 0.0, green",
            "Engine 2 igniter: A, green",
            "Engine 1 start air pressure: 38 PSI, green", "Engine 2 start air pressure: 34 PSI, green",
            "Engine 1 start valve: closed, green", "Engine 2 start valve: closed, green", "Engine 2 start sequence: in progress, white",
        }, Eng("eng_start_t50"));
    }

    // Fix round 1 (ruling: what a sighted pilot sees stays spoken): the IGN label drawn with no letter under it (t00, t15, t35, t70) reads
    // as drawn, in its place in the page's order; with a letter under it (t50) it is folded into "Engine 2 igniter: A". Engine 2 at 15 s
    // into its start, whole: its start valve open, the start box drawn.
    [Fact]
    public void Engine_2s_start_at_15_s_reads_whole_with_its_ign_label()
    {
        Assert.Equal(new[]
        {
            "Engine 1 fuel flow: 790 KG/H, green", "Engine 2 fuel flow: 0 KG/H, green",
            "Engine 1 N2: 57.9 %, green", "Engine 2 N2: 10.8 %, green",
            "Engine 1 N3: 64.6 %, green", "Engine 2 N3: 33.8 %, green",
            "Engine 1 oil quantity: 16.8 QT, green", "Engine 2 oil quantity: 20.5 QT, green",
            "Engine 1 oil temperature: 114 °C, green", "Engine 2 oil temperature: 3 °C, green",
            "Engine 1 oil pressure: 122 PSI, green", "Engine 2 oil pressure: 41 PSI, green",
            "Engine 1 vibration N1: 0.1, green", "Engine 2 vibration N1: 0.0, green",
            "Engine 1 vibration N2: 0.2, green", "Engine 2 vibration N2: 0.0, green",
            "Engine 1 vibration N3: 0.1, green", "Engine 2 vibration N3: 0.0, green",
            "IGN, white",
            "Engine 1 start air pressure: 38 PSI, green", "Engine 2 start air pressure: 34 PSI, green",
            "Engine 1 start valve: closed, green", "Engine 2 start valve: open, green", "Engine 2 start sequence: in progress, white",
        }, Eng("eng_start_t15"));
        foreach (var f in new[] { "eng_start_t00", "eng_start_t35", "eng_start_t70" })
            Assert.Single(Eng(f), "IGN, white");
        Assert.DoesNotContain("IGN, white", Eng("eng_start_t50"));
    }

    // Engines off: every value an amber XX, named, with the unit drawn in the middle column; the switched state's page is the same.
    [Fact]
    public void Engines_off_every_value_reads_xx_by_name()
    {
        var off = Eng("eng_apu");
        Assert.Equal(18, off.Count);
        Assert.All(off, l => Assert.Matches(@"^Engine [12] [^:]+: XX( \S+)?, amber$", l));
        Assert.Contains("Engine 1 fuel flow: XX KG/H, amber", off);
        Assert.Contains("Engine 2 vibration N3: XX, amber", off);
        Assert.Equal(off, Eng("eng_switched"));
    }

    // Engine 1 at idle, engine 2 shut down: the sides read apart (engine 2's oil pressure red at 0), and nothing of a start.
    [Fact]
    public void Engine_1_only_reads_each_side_apart()
    {
        var p = Eng("eng_eng1_only");
        Assert.Contains("Engine 1 N2: 57.9 %, green", p);
        Assert.Contains("Engine 2 N2: 0.0 %, green", p);
        Assert.Contains("Engine 2 N3: 7.6 %, green", p);
        Assert.Contains("Engine 1 oil pressure: 122 PSI, green", p);
        Assert.Contains("Engine 2 oil pressure: 0 PSI, red", p);
        Assert.Contains("Engine 2 fuel flow: 0 KG/H, green", p);
        Assert.DoesNotContain(p, l => l.Contains("start", StringComparison.Ordinal) || l.Contains("igniter", StringComparison.Ordinal));
    }

    // 1.2.8's sentences (05-sentences-to-keep, ENG): "Engine {n} igniter: {A or B}, {colour}" and "Engine {n} start air pressure: {v}
    // PSI, {colour}". The letter is drawn at t50 only; the pressures from t00 (26 and 26) through the start (38 and 34) to t70 (32 and 32).
    [Fact]
    public void A_start_reads_the_igniter_and_the_start_air_pressure()
    {
        var t00 = Eng("eng_start_t00");
        Assert.Contains("Engine 1 start air pressure: 26 PSI, green", t00);
        Assert.Contains("Engine 2 start air pressure: 26 PSI, green", t00);
        Assert.DoesNotContain(t00, l => l.Contains("igniter", StringComparison.Ordinal));
        Assert.Contains("Engine 2 start air pressure: 34 PSI, green", Eng("eng_start_t15"));
        Assert.Contains("Engine 1 start air pressure: 38 PSI, green", Eng("eng_start_t35"));
        Assert.Contains("Engine 2 igniter: A, green", Eng("eng_start_t50"));
        var t70 = Eng("eng_start_t70");
        Assert.Contains("Engine 2 start air pressure: 32 PSI, green", t70);
        Assert.Contains("Engine 2 N2: 51.7 %, green", t70);
        Assert.Contains("Engine 2 fuel flow: 1180 KG/H, green", t70);
    }

    // Pair: v2_sd_eng_start_t00 / _t15. Engine 2's start valve (a 55 px ring at 616, 849 on its upright duct) holds a flat 53 px bar
    // before the start, across the duct (closed), then an upright one along it (open), closed again from t50 (N3 52). The start box (a
    // white outline about 616, 609 round engine 2's column) is not drawn at t00 and drawn from t15: 1.2.8's "start sequence: in
    // progress". Engine 1's start valve stays closed through engine 2's start and its start box is not drawn (its own pair is engine 1's
    // start, below). With the start over (v2_sd_eng_engines, selector NORM) neither engine's is drawn.
    [Fact]
    public void The_eng_page_reads_the_start_valve_and_sequence()
    {
        using var unread = A350SdSymbols.WatchUnread();
        var before = Eng("eng_start_t00");
        Assert.Contains("Engine 2 start valve: closed, green", before);
        Assert.DoesNotContain(before, l => l.StartsWith("Engine 2 start sequence", StringComparison.Ordinal));
        var starting = Eng("eng_start_t15");
        Assert.Contains("Engine 2 start valve: open, green", starting);
        Assert.Contains("Engine 2 start sequence: in progress, white", starting);
        Assert.Contains("Engine 2 start valve: open, green", Eng("eng_start_t35"));
        Assert.Contains("Engine 2 start valve: closed, green", Eng("eng_start_t70"));
        foreach (var f in new[] { "eng_start_t00", "eng_start_t15", "eng_start_t50", "eng_start_t70" })
        {
            Assert.Contains("Engine 1 start valve: closed, green", Eng(f));
            Assert.DoesNotContain(Eng(f), l => l.StartsWith("Engine 1 start sequence", StringComparison.Ordinal));
        }
        Assert.DoesNotContain(Eng("eng_engines"), l => l.Contains("start", StringComparison.Ordinal));
        Assert.Empty(unread.Seen);
    }

    // Plan v2-05 Task 7, requirement 8: engine 1's start, v2_sd_eng_start1_t00 to _t90 (seconds after its master went ON at IGN START,
    // engine 2 at idle). Its igniter letter "B" is drawn at own (203, 808) at t15 and t35, not at (189, 808) as Task 6 took by symmetry:
    // there it reads "Engine 1 igniter: B, green" with IGN folded; at t40 the letter is gone and IGN reads as drawn, once.
    [Fact]
    public void Engine_1s_igniter_reads_at_its_measured_place()
    {
        foreach (var f in new[] { "eng_start1_t15", "eng_start1_t35" })
        {
            var p = Eng(f);
            Assert.Contains("Engine 1 igniter: B, green", p);
            Assert.DoesNotContain("IGN, white", p);
        }
        var t40 = Eng("eng_start1_t40");
        Assert.DoesNotContain(t40, l => l.Contains("igniter", StringComparison.Ordinal));
        Assert.Single(t40, "IGN, white");
    }

    // Relit in the air at IGN START (UAE841, 2026-12-26) both igniters fire: "A" at own (189, 808) beside "B" at (203, 808). Engine 2's
    // letters stand at 609 and 623, its "B" in a start on the ground.
    [Theory]
    [InlineData("eng1relight2", "Engine 1 igniter: A and B, green")]
    [InlineData("eng_start2_b", "Engine 2 igniter: B, green")]
    public void Each_igniter_that_fires_is_said(string fixture, string expected)
    {
        var p = Eng(fixture);
        Assert.Equal(expected, Assert.Single(p, l => l.Contains("igniter", StringComparison.Ordinal)));
        Assert.DoesNotContain("IGN, white", p);
    }

    // Engine 1's start valve, a 55 px ring at own (196, 849) on its upright duct (measured, its pair v2_sd_eng_start1_t00 / _t15): a flat
    // green bar 170..222 by 848..850 before the start (closed), an upright one 194..198 by 822..876 at t05 and t15 (open), flat again
    // from t35. Its start box, a white outline 136 by 618 px about (196, 609), is not drawn at t00 or t90 and drawn t05 to t60 (pair t00
    // / t05). The words and rules of engine 2's: "open" or "closed" with the colour, held when turning, never "in transit".
    [Fact]
    public void Engine_1s_start_reads_its_start_valve_and_sequence()
    {
        using var unread = A350SdSymbols.WatchUnread();
        string Valve(string f) => Assert.Single(Eng(f), l => l.StartsWith("Engine 1 start valve: ", StringComparison.Ordinal));
        bool Sequence(string f) => Eng(f).Contains("Engine 1 start sequence: in progress, white");
        Assert.Equal("Engine 1 start valve: closed, green", Valve("eng_start1_t00"));
        Assert.Equal("Engine 1 start valve: open, green", Valve("eng_start1_t05"));
        Assert.Equal("Engine 1 start valve: open, green", Valve("eng_start1_t15"));
        foreach (var f in new[] { "eng_start1_t35", "eng_start1_t40", "eng_start1_t60", "eng_start1_t90" })
            Assert.Equal("Engine 1 start valve: closed, green", Valve(f));
        Assert.False(Sequence("eng_start1_t00"));
        foreach (var f in new[] { "eng_start1_t05", "eng_start1_t15", "eng_start1_t35", "eng_start1_t40", "eng_start1_t60" })
            Assert.True(Sequence(f), f);
        Assert.False(Sequence("eng_start1_t90"));
        Assert.Equal(new[] { "Engine 1 start valve", "Engine 1 start sequence", "Engine 2 start valve" },
            Eng("eng_start1_t15").Where(l => l.Contains(" start valve: ", StringComparison.Ordinal)
                || l.Contains(" start sequence: ", StringComparison.Ordinal)).Select(l => l[..l.IndexOf(':')]));
        Assert.Empty(unread.Seen);
        Assert.Equal(A350SdSymbols.PlacesOf("ENG").Single(p => p.Name == "Engine 2 start valve").SaysInTransit,
            A350SdSymbols.PlacesOf("ENG").Single(p => p.Name == "Engine 1 start valve").SaysInTransit);
    }

    // Engine 1 at 15 s into its start, whole: its igniter B under the folded IGN, its start valve open and its start box drawn.
    [Fact]
    public void Engine_1s_start_at_15_s_reads_whole()
    {
        Assert.Equal(new[]
        {
            "Engine 1 fuel flow: 0 KG/H, green", "Engine 2 fuel flow: 780 KG/H, green",
            "Engine 1 N2: 9.4 %, green", "Engine 2 N2: 56.7 %, green",
            "Engine 1 N3: 32.6 %, green", "Engine 2 N3: 64.1 %, green",
            "Engine 1 oil quantity: 20.4 QT, green", "Engine 2 oil quantity: 16.9 QT, green",
            "Engine 1 oil temperature: 9 °C, green", "Engine 2 oil temperature: 117 °C, green",
            "Engine 1 oil pressure: 38 PSI, red", "Engine 2 oil pressure: 119 PSI, green",
            "Engine 1 vibration N1: 0.0, green", "Engine 2 vibration N1: 0.0, green",
            "Engine 1 vibration N2: 0.0, green", "Engine 2 vibration N2: 0.2, green",
            "Engine 1 vibration N3: 0.0, green", "Engine 2 vibration N3: 0.2, green",
            "Engine 1 igniter: B, green",
            "Engine 1 start air pressure: 22 PSI, green", "Engine 2 start air pressure: 26 PSI, green",
            "Engine 1 start valve: open, green", "Engine 1 start sequence: in progress, white", "Engine 2 start valve: closed, green",
        }, Eng("eng_start1_t15"));
    }

    // At 60 s engine 1's start air pressure is drawn amber (10, as its start valve closes): read with its colour under the same label
    // as the green one, never as a loose figure.
    [Fact]
    public void An_amber_start_air_pressure_reads_under_its_label()
    {
        var t60 = Eng("eng_start1_t60");
        Assert.Contains("Engine 1 start air pressure: 10 PSI, amber", t60);
        Assert.Contains("Engine 2 start air pressure: 32 PSI, green", t60);
        Assert.Contains("Engine 1 start air pressure: 32 PSI, green", Eng("eng_start1_t90"));
    }

    // Engine 2 at idle, engine 1 shut down (v2_sd_eng_eng2_only, the mirror of _eng1_only): the sides read apart (engine 1's oil pressure
    // red at 0), nothing of a start.
    [Fact]
    public void Engine_2_only_reads_each_side_apart()
    {
        var p = Eng("eng_eng2_only");
        Assert.Contains("Engine 1 N2: 0.0 %, green", p);
        Assert.Contains("Engine 1 N3: 0.7 %, green", p);
        Assert.Contains("Engine 2 N2: 56.7 %, green", p);
        Assert.Contains("Engine 1 oil pressure: 0 PSI, red", p);
        Assert.Contains("Engine 2 oil pressure: 119 PSI, green", p);
        Assert.Contains("Engine 1 fuel flow: 0 KG/H, green", p);
        Assert.Equal(18, p.Count);
        Assert.DoesNotContain(p, l => l.Contains("start", StringComparison.Ordinal) || l.Contains("igniter", StringComparison.Ordinal));
    }

    // A value drawn where no table names it (a state no fixture shows: a reverser, an engine fault) is never read as a bare number: here a
    // green "40" and an "88 %" added to the ENG page at an empty place. It is left unread and counted, its neighbours read as before.
    [Fact]
    public void An_unnamed_value_is_left_unread_and_counted()
    {
        var rows = A350SdPageTests.Rows("eng_engines").Append(new[]
        {
            new DrawnCell("40", "green", 300, 880), new DrawnCell("88", "green", 500, 880), new DrawnCell("%", "cyan", 510, 880),
        }).ToList();
        using var unnamed = A350SdPage.WatchUnnamed();
        var lines = A350SdPage.Read(rows, 1);
        Assert.All(lines, l => Assert.Null(A350SdPageTests.BareNumber(l)));
        Assert.DoesNotContain(lines, l => l.Contains("40", StringComparison.Ordinal) || l.Contains("88", StringComparison.Ordinal));
        Assert.Equal(new[] { "1 40 green 300,880", "1 88 green 500,880" }, unnamed.Seen.Order());
        A350SdPage.Read(rows, 1);
        Assert.Equal(2, unnamed.Count);   // counted once each
        Assert.Equal(A350SdPage.Read(A350SdPageTests.Rows("eng_engines"), 1), lines);
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void A_page_with_decimals_reads_the_same_in_a_comma_culture(string culture)
    {
        var expected = Eng("eng_start_t50");
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            Assert.Equal(expected, Eng("eng_start_t50"));
            Assert.Contains("Engine 2 N3: 52.0 %, green", Eng("eng_start_t50"));
        }
        finally { CultureInfo.CurrentCulture = saved; }
    }
}
