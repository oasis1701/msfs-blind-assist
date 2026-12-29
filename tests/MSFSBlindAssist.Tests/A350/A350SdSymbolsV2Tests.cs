using System.Globalization;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

// The system page's symbols on 2.0.0, read from the strokes and fills the page draws (no sprite atlas any more), each kind by one shared
// rule proven on a pair of captures showing both states (plan v2-05 Task 5). Fixtures: the center upper unit captured whole at EDHI:
// apu (APU running, engines off), switched (apu with thirteen controls changed),
// engines (both at idle). The page is the left display's (class EWD), read in its own coordinates. The places below are the symbols'
// centres measured on those captures; the pages' own tables come with Tasks 6 to 8.
// A test counts what its own reads left unread through a watch (A350SdSymbols.WatchUnread, A350SdPage.WatchUnnamed), which sees only
// the reads of the flow that opened it: no test observes another class's reads, in or out of this collection (task 6 fix round 1). The
// collection stays non-parallel for the SD page classes as a belt to that.
[CollectionDefinition("A350SdSymbolsState", DisableParallelization = true)]
public class A350SdSymbolsStateCollection { }

[Collection("A350SdSymbolsState")]
public class A350SdSymbolsV2Tests
{
    private static A350DrawCapture Own(string fixture) => A350Fixtures.OwnOf($"v2_sd_{fixture}.json", "EWD")!;

    private static IReadOnlyList<string> Said(string page, A350DrawCapture own, IReadOnlyList<A350Symbol>? last, params A350SymbolPlace[] places) =>
        A350SdSymbols.Read(page, places, own, last).Select(A350SdSymbols.Speak).ToList();

    private static IReadOnlyList<string> Said(string fixture, params A350SymbolPlace[] places) => Said("TEST", Own(fixture), null, places);

    // FUEL: crossfeed A on the horizontal crossfeed line, the left main and centre left pumps on their upright feed lines.
    private static readonly A350SymbolPlace CrossfeedA = new(A350SymbolKind.Valve, "Crossfeed A valve", 377, 512) { Line = A350Lie.Horizontal };
    private static readonly A350SymbolPlace LeftMainPump = new(A350SymbolKind.Pump, "Left main pump", 132, 609) { Line = A350Lie.Vertical };
    private static readonly A350SymbolPlace CenterLeftPump = new(A350SymbolKind.Pump, "Center left pump", 309, 609) { Line = A350Lie.Vertical };
    private static readonly A350SymbolPlace CrossfeedLine = new(A350SymbolKind.FlowLine, "Crossfeed line", 410.5f, 505)
    {
        Width = 508, Height = 17, WhenAbsent = "no flow",
    };

    // BLEED: the APU bleed valve on its upright duct. HYD: engine 1's green pump on its upright line, the green system's line.
    private static readonly A350SymbolPlace ApuBleedValve = new(A350SymbolKind.Valve, "APU bleed valve", 410, 665) { Line = A350Lie.Vertical };
    private static readonly A350SymbolPlace Engine1GreenPump = new(A350SymbolKind.Pump, "Engine 1 green pump", 105, 616) { Line = A350Lie.Vertical };
    private static readonly A350SymbolPlace GreenLine = new(A350SymbolKind.FlowLine, "Green system line", 105, 464) { Width = 3, Height = 203 };

    // Pair: v2_sd_fuel_apu / v2_sd_fuel_switched (crossfeed A opened: A350_FUEL_CROSSFEED_A 0 to 1). Its bar at 377, 512 stands upright,
    // across the horizontal line, then lies flat along it. Again on BLEED (APU bleed off: A350_AIR_APU_BLEED 1 to 0), the bar at 410, 665
    // upright along the vertical duct, then flat across it.
    [Fact]
    public void A_valve_in_line_is_open_and_across_is_shut()
    {
        Assert.Equal(new[] { "Crossfeed A valve: closed, green" }, Said("fuel_apu", CrossfeedA));
        Assert.Equal(new[] { "Crossfeed A valve: open, green" }, Said("fuel_switched", CrossfeedA));
        Assert.Equal(new[] { "APU bleed valve: open, green" }, Said("bleed_apu", ApuBleedValve));
        Assert.Equal(new[] { "APU bleed valve: closed, green" }, Said("bleed_switched", ApuBleedValve));
        // A valve on a slanted line, or one whose ring holds no bar, is never guessed at.
        Assert.Empty(Said("fuel_apu", CrossfeedA with { Line = A350Lie.Slanted }));
        Assert.Empty(Said("fuel_apu", CrossfeedA with { Line = null }));
    }

    // The ENG page's start valve is drawn larger than the other pages' valves (plan v2-05 Task 6): a 55 px ring and a 53 px bar. Pair:
    // v2_sd_eng_start_t00 / _t15 (engine 2's start valve at 616, 849 on its upright duct: a flat bar, closed, then an upright one, open).
    // Nothing larger is a ring: the APU page's dial needles, 57 px and more, are never read as one.
    [Fact]
    public void The_start_valves_larger_ring_reads_as_a_valve()
    {
        var start = new A350SymbolPlace(A350SymbolKind.Valve, "Engine 2 start valve", 616, 849) { Line = A350Lie.Vertical };
        Assert.Equal(new[] { "Engine 2 start valve: closed, green" }, Said("eng_start_t00", start));
        Assert.Equal(new[] { "Engine 2 start valve: open, green" }, Said("eng_start_t15", start));
        Assert.Empty(Said("apu_engines", new A350SymbolPlace(A350SymbolKind.Valve, "APU N needle", 165.5f, 658.5f) { Line = A350Lie.Vertical }));
    }

    // Pairs: v2_sd_hyd_apu / v2_sd_hyd_engines (the engines running: the green system's line at 105, 464 amber, then green) and
    // v2_sd_fuel_apu / v2_sd_fuel_switched (crossfeed A opened: the crossfeed line, 508 by 17 px, not drawn, then green). The words are
    // 1.2.8's for its flow arrows: green "flow", any other drawn colour "no flow", said with the colour (amber: the display's fault colour).
    [Fact]
    public void A_green_flow_line_flows_and_an_amber_one_reads_no_flow_amber()
    {
        Assert.Equal(new[] { "Green system line: no flow, amber" }, Said("hyd_apu", GreenLine));
        Assert.Equal(new[] { "Green system line: flow, green" }, Said("hyd_engines", GreenLine));
        Assert.Equal(new[] { "Crossfeed line: flow, green" }, Said("fuel_switched", CrossfeedLine));
        // A page's own words replace the rule's (1.2.8's hydraulic pressure: amber "low").
        var pressure = GreenLine with { Words = new Dictionary<string, string> { ["flow"] = "normal", ["no flow"] = "low" } };
        Assert.Equal(new[] { "Green system line: low, amber" }, Said("hyd_apu", pressure));
        // A line is found by its size: a place with none reads nothing, never a valve's ring or bar drawn at it. On v2_sd_fuel_switched
        // the crossfeed line is drawn, green, and crossfeed A's bar lies flat (41 by 3 px) along it: a place with no size at the line
        // reads nothing (without the size rule it would read the line's "flow"), and a 41 by 3 place at the valve reads nothing (without
        // the rule that a bar centred on a ring is no line it would read the flat bar's "flow").
        Assert.Empty(Said("fuel_switched", CrossfeedLine with { Width = 0, Height = 0, WhenAbsent = null }));
        Assert.Empty(Said("fuel_switched", new A350SymbolPlace(A350SymbolKind.FlowLine, "Crossfeed A", 377, 512) { Width = 41, Height = 3 }));
        Assert.Empty(Said("fuel_apu", new A350SymbolPlace(A350SymbolKind.FlowLine, "Crossfeed A", 377, 512) { Width = 43, Height = 43 }));
    }

    /// <summary><paramref name="own"/> with every plain stroke whose box overlaps the box given taken out (the line's place left empty).</summary>
    private static A350DrawCapture Emptied(A350DrawCapture own, float x0, float y0, float x1, float y1) => own with
    {
        Shapes = own.Shapes!.Where(s => !(s.Image == 0 && s.Kind == "stroke" && s.X0 <= x1 && s.X1 >= x0 && s.Y0 <= y1 && s.Y1 >= y0)).ToList(),
    };

    // "No flow" for a line not drawn is said only with the place's whole box empty. Pair: v2_sd_elac_apu / v2_sd_elac_switched (the bus
    // tie off): ELEC AC's network is one stroke, 103 to 713 by 414 to 720 px about 408, 567, with the bus tie closed; with it open the
    // stroke spans only 103 to 410, so its centre moves away while it is still drawn, green, in the place's box. That reads nothing, never
    // "no flow". v2_sd_fuel_apu's crossfeed line is not drawn but its box crosses the crossfeed valve and the green feed line: nothing.
    [Fact]
    public void A_line_not_drawn_reads_its_absence_only_with_its_box_empty()
    {
        var network = new A350SymbolPlace(A350SymbolKind.FlowLine, "AC network line", 408, 566.5f) { Width = 609.6f, Height = 306, WhenAbsent = "no flow" };
        using var unread = A350SdSymbols.WatchUnread();
        Assert.Equal(new[] { "AC network line: flow, green" }, Said("elac_apu", network));
        Assert.Empty(Said("elac_switched", network));
        Assert.Equal(1, unread.Count);

        Assert.Empty(Said("fuel_apu", CrossfeedLine));
        var empty = Emptied(Own("fuel_apu"), 156.5f, 496.5f, 664.5f, 513.5f);
        Assert.Equal(new[] { "Crossfeed line: no flow" }, Said("TEST", empty, null, CrossfeedLine));
        // A place that does not say what its line's absence means says nothing when the line is not drawn.
        Assert.Empty(Said("TEST", empty, null, CrossfeedLine with { WhenAbsent = null }));
    }

    // 2.0.0 draws no filled pump: a pump is a ring and a bar. Pairs: v2_sd_fuel_apu / v2_sd_fuel_switched (the left main pump switched off:
    // A350_FUEL_PUMP_LEFT_TANK_MAIN 1 to 0; a green ring with a full upright bar along its line, then an amber ring with a short flat bar;
    // the centre left pump's green ring and short flat bar, the bus tie off, amber) and HYD's engine 1 green pump
    // (A350_HYD_PUMP_ENG_1_GREEN 1 to 0): v2_sd_hyd_apu an amber ring holding "LO", v2_sd_hyd_switched an amber ring and a short flat bar,
    // v2_sd_hyd_engines a green ring and a full upright bar. Words: 1.2.8's ("running", "standby", "off", "LO").
    [Fact]
    public void A_pump_with_a_bar_along_its_line_runs_and_one_with_a_bar_across_is_off()
    {
        Assert.Equal(new[] { "Left main pump: running, green", "Center left pump: standby, green" }, Said("fuel_apu", LeftMainPump, CenterLeftPump));
        Assert.Equal(new[] { "Left main pump: off, amber", "Center left pump: off, amber" }, Said("fuel_switched", LeftMainPump, CenterLeftPump));
        Assert.Equal(new[] { "Engine 1 green pump: LO, amber" }, Said("hyd_apu", Engine1GreenPump));
        Assert.Equal(new[] { "Engine 1 green pump: off, amber" }, Said("hyd_switched", Engine1GreenPump));
        Assert.Equal(new[] { "Engine 1 green pump: running, green" }, Said("hyd_engines", Engine1GreenPump));
    }

    /// <summary><paramref name="own"/> with the plain strokes of at least <paramref name="side"/> px a side about the given centre
    /// (a symbol's ring) drawn in <paramref name="colour"/>.</summary>
    private static A350DrawCapture Recoloured(A350DrawCapture own, float x, float y, float side, string colour) => own with
    {
        Shapes = own.Shapes!.Select(s => s.Image == 0 && s.Kind == "stroke" && A350Rgba.NameOf(s.Colour) != "black"
            && Math.Abs((s.X0 + s.X1) / 2 - x) <= 4 && Math.Abs((s.Y0 + s.Y1) / 2 - y) <= 4 && s.X1 - s.X0 >= side && s.Y1 - s.Y0 >= side
            ? s with { Colour = A350Rgba.Of(colour) } : s).ToList(),
    };

    // "Running" is proven only as a green ring with a green bar along the line (v2_sd_fuel_apu's left main pump, v2_sd_hyd_engines'
    // green pump). An amber ring round a full bar along the line is a draw no pair shows: it reads nothing.
    [Fact]
    public void A_pump_runs_only_drawn_green()
    {
        var amberRing = Recoloured(Own("fuel_apu"), 132, 609, 35, "amber");
        using var unread = A350SdSymbols.WatchUnread();
        Assert.Empty(Said("TEST", amberRing, null, LeftMainPump));
        Assert.Equal(1, unread.Count);
    }

    /// <summary><paramref name="own"/> with a second green bar, 41 px flat, about <paramref name="x"/>, <paramref name="y"/>.</summary>
    private static A350DrawCapture WithSecondBar(A350DrawCapture own, float x, float y) => own with
    {
        Shapes = own.Shapes!.Append(new DrawnShape("stroke", x - 20.5f, y - 1.5f, x + 20.5f, y + 1.5f, 0, A350Rgba.Of("green"))).ToList(),
    };

    // Two bars at one valve or pump: no pair draws it, so which says the state is unknown; it reads nothing (on v2_sd_fuel_apu, a flat
    // bar added at crossfeed A, whose own bar stands upright, and at the left main pump, whose bar stands upright).
    [Fact]
    public void Two_bars_at_a_valve_or_a_pump_read_nothing()
    {
        var fuel = Own("fuel_apu");
        Assert.Empty(Said("TEST", WithSecondBar(fuel, 377, 512), null, CrossfeedA));
        Assert.Empty(Said("TEST", WithSecondBar(fuel, 132, 609), null, LeftMainPump));
        // Not held either: a draw that stays, not a bar in transit.
        var before = A350SdSymbols.Read("TEST", new[] { CrossfeedA, LeftMainPump }, fuel);
        Assert.Empty(A350SdSymbols.Read("TEST", new[] { LeftMainPump }, WithSecondBar(fuel, 132, 609), before));
    }

    /// <summary><paramref name="own"/> with the bar of a symbol (the stroke whose box starts at <paramref name="x0"/>, <paramref name="y0"/>)
    /// turned part way: a 41 px bar at about 45 degrees, a 28 by 28 px box about the same centre.</summary>
    private static A350DrawCapture Turned(A350DrawCapture own, float x0, float y0) => own with
    {
        Shapes = own.Shapes!.Select(s => s.Kind == "stroke" && A350Rgba.NameOf(s.Colour) != "black"
            && Math.Abs(s.X0 - x0) < 0.6f && Math.Abs(s.Y0 - y0) < 0.6f
            ? s with
            {
                X0 = (s.X0 + s.X1) / 2 - 14, X1 = (s.X0 + s.X1) / 2 + 14, Y0 = (s.Y0 + s.Y1) / 2 - 14, Y1 = (s.Y0 + s.Y1) / 2 + 14,
            }
            : s).ToList(),
    };

    /// <summary><paramref name="own"/> with the bar centred at <paramref name="x"/>, <paramref name="y"/> (a plain stroke 3 px across,
    /// <paramref name="length"/> long, flat or upright) drawn turned <paramref name="degrees"/> from upright: its box is a turned 3 px bar's.</summary>
    internal static A350DrawCapture Rotated(A350DrawCapture own, float x, float y, float length, double degrees)
    {
        double a = degrees * Math.PI / 180;
        float w = (float)(length * Math.Sin(a) + 3 * Math.Cos(a)), h = (float)(length * Math.Cos(a) + 3 * Math.Sin(a));
        int turned = 0;
        var shapes = own.Shapes!.Select(s =>
        {
            float sw = s.X1 - s.X0, sh = s.Y1 - s.Y0;
            if (s.Image != 0 || s.Kind != "stroke" || A350Rgba.NameOf(s.Colour) == "black"
                || Math.Abs((s.X0 + s.X1) / 2 - x) > 1 || Math.Abs((s.Y0 + s.Y1) / 2 - y) > 1
                || Math.Min(sw, sh) > 4 || Math.Abs(Math.Max(sw, sh) - length) > 2)
                return s;
            turned++;
            return s with { X0 = x - w / 2, X1 = x + w / 2, Y0 = y - h / 2, Y1 = y + h / 2 };
        }).ToList();
        Assert.Equal(1, turned);
        return own with { Shapes = shapes };
    }

    // Fix round 1 (task 6 review, finding 1): the band a turning bar's box falls in scales with its ring, so the ENG page's start valve (a
    // 55 px ring, a 53 px bar) is caught turning through its whole transit, as the 41 px bars are. 1.2.8 said the start valve only "open"
    // or "closed", never "in transit" (05-sentences-to-keep, ENG symbols), so the brief's rule for a symbol between its states with no
    // such word holds: it says, once, what the same reader read just before. Made on v2_sd_eng_start_t15 (the bar upright, open), turned
    // 5 to 85 degrees (one just past 12, one at 45). At rest (t15 itself, t00 flat) nothing is turning.
    [Theory]
    [InlineData(5)]
    [InlineData(13)]
    [InlineData(30)]
    [InlineData(45)]
    [InlineData(60)]
    [InlineData(85)]
    public void A_turning_start_valve_is_held_at_its_last_state(double degrees)
    {
        var start = Own("eng_start_t15");
        var turning = Rotated(start, 616, 849, 53, degrees);
        using var unread = A350SdSymbols.WatchUnread();
        Assert.DoesNotContain(A350SdSymbols.Read("ENG", turning, null).Select(A350SdSymbols.Speak),
            l => l.StartsWith("Engine 2 start valve", StringComparison.Ordinal));
        Assert.Equal(new[] { "ENG Engine 2 start valve: " + A350SdSymbols.Turning }, unread.Seen);

        long now = 0;
        var hold = new A350SymbolHold(() => now);
        Assert.Contains("Engine 2 start valve: open, green", hold.Read("ENG", start).Select(A350SdSymbols.Speak));
        now += 1000;
        Assert.Contains("Engine 2 start valve: open, green", hold.Read("ENG", turning).Select(A350SdSymbols.Speak));
        now += 1000;
        Assert.DoesNotContain(hold.Read("ENG", turning).Select(A350SdSymbols.Speak), l => l.StartsWith("Engine 2 start valve", StringComparison.Ordinal));
    }

    // The same band for the 41 px bars, unchanged: a pump's bar turned anywhere between upright and flat is caught turning (held), a
    // valve's reads "in transit" (1.2.8's word for its valves), at every angle.
    [Theory]
    [InlineData(5)]
    [InlineData(13)]
    [InlineData(30)]
    [InlineData(45)]
    [InlineData(60)]
    [InlineData(85)]
    public void A_41_px_bar_turning_at_any_angle_is_caught(double degrees)
    {
        var fuel = Own("fuel_apu");
        Assert.Equal(new[] { "Crossfeed A valve: in transit, green" }, Said("TEST", Rotated(fuel, 377, 512, 41, degrees), null, CrossfeedA));
        var turning = Rotated(fuel, 132, 609, 41, degrees);
        using var unread = A350SdSymbols.WatchUnread();
        Assert.Empty(Said("TEST", turning, null, LeftMainPump));
        Assert.Equal(new[] { "TEST Left main pump: " + A350SdSymbols.Turning }, unread.Seen);
        var before = A350SdSymbols.Read("TEST", new[] { LeftMainPump }, fuel);
        Assert.Equal(new[] { "Left main pump: running, green" },
            A350SdSymbols.Read("TEST", new[] { LeftMainPump }, turning, before).Select(A350SdSymbols.Speak));
    }

    // A page drawn while it changes (Review Focus): no capture holds a symbol mid-way, so the turning bar is made from v2_sd_fuel_apu's.
    // A valve between its states reads "in transit", as 1.2.8's moving valve sprite did; a pump has no such word (1.2.8 had none), so it
    // says what the read before said, once, and nothing after; a torn reading's shapes throw nothing.
    [Fact]
    public void A_shape_between_two_states_reads_in_transit_or_holds()
    {
        var fuel = Own("fuel_apu");
        Assert.Equal(new[] { "Crossfeed A valve: in transit, green" }, Said("TEST", Turned(fuel, 375.5f, 491.5f), null, CrossfeedA));

        var turning = Turned(fuel, 130.5f, 588.5f);   // the left main pump's upright bar
        Assert.Empty(Said("TEST", turning, null, LeftMainPump));
        var before = A350SdSymbols.Read("TEST", new[] { LeftMainPump }, fuel);
        var held = A350SdSymbols.Read("TEST", new[] { LeftMainPump }, turning, before);
        Assert.Equal(new[] { "Left main pump: running, green" }, held.Select(A350SdSymbols.Speak));
        Assert.True(held[0].Held);
        Assert.Empty(A350SdSymbols.Read("TEST", new[] { LeftMainPump }, turning, held));   // held once only
        Assert.Equal(before, A350SdSymbols.Read("TEST", new[] { LeftMainPump }, fuel, held));   // drawn whole again: read again

        // Each symbol not read is counted once.
        using (var unread = A350SdSymbols.WatchUnread())
        {
            A350SdSymbols.Read("TEST", new[] { LeftMainPump }, turning);
            A350SdSymbols.Read("TEST", new[] { LeftMainPump }, turning);
            Assert.Equal(1, unread.Count);
        }

        var torn = fuel with
        {
            Shapes = fuel.Shapes!.Concat(new[]
            {
                new DrawnShape("stroke", float.NaN, 512, float.NaN, 512, 0, A350Rgba.Of("green")),
                new DrawnShape("stroke", 377, 512, 377, 512, 0, A350Rgba.Of("green")),
                new DrawnShape("fill", 377, float.PositiveInfinity, 377, float.NegativeInfinity, 0, null),
                new DrawnShape("triangles", 370, 505, 384, 519, 0, A350Rgba.Of("amber")),
            }).ToList(),
        };
        Assert.Equal(new[] { "Crossfeed A valve: closed, green", "Left main pump: running, green" },
            Said("TEST", torn, null, CrossfeedA, LeftMainPump));
    }

    // Task 6 fix round 1 (finding 2): a test's watch counts only the reads of its own flow. A read on a thread of its own, as a test of
    // another class running at the same time reads, leaves a symbol and a figure unread, and the watches see neither, whatever collection
    // that class is in.
    [Fact]
    public void A_watch_sees_only_the_reads_of_its_own_flow()
    {
        var turning = Turned(Own("fuel_apu"), 130.5f, 588.5f);
        var rows = A350SdPageTests.Rows("eng_engines").Append(new[] { new DrawnCell("40", "green", 300, 880) }).ToList();
        using var unread = A350SdSymbols.WatchUnread();
        using var unnamed = A350SdPage.WatchUnnamed();
        int theirCount = -1;
        var other = new Thread(() =>
        {
            using var theirs = A350SdSymbols.WatchUnread();
            A350SdSymbols.Read("TEST", new[] { LeftMainPump }, turning);
            A350SdPage.Read(rows, 1);
            theirCount = theirs.Count;
        });
        using (ExecutionContext.SuppressFlow()) other.Start();
        other.Join();
        Assert.Equal(1, theirCount);
        Assert.Empty(unread.Seen);
        Assert.Empty(unnamed.Seen);
        A350SdSymbols.Read("TEST", new[] { LeftMainPump }, turning);
        A350SdPage.Read(rows, 1);
        Assert.Equal(new[] { "TEST Left main pump: " + A350SdSymbols.Turning }, unread.Seen);
        Assert.Equal(new[] { "1 40 green 300,880" }, unnamed.Seen);
    }

    /// <summary>A reader's hold on a clock the test moves.</summary>
    private sealed class Reader
    {
        public long Now;
        public readonly A350SymbolHold Hold;
        public Reader() => Hold = new A350SymbolHold(() => Now);
        public IReadOnlyList<string> Read(string? page, A350DrawCapture own) =>
            Hold.Read(page, new[] { LeftMainPump }, own).Select(A350SdSymbols.Speak).ToList();
    }

    // The hold (A350SymbolHold): a pump whose bar is caught turning says what the same reader read just before, of the same page, once.
    [Fact]
    public void A_turning_bar_is_held_once_from_the_same_readers_read_before()
    {
        var fuel = Own("fuel_apu");
        var turning = Turned(fuel, 130.5f, 588.5f);
        var r = new Reader();
        Assert.Equal(new[] { "Left main pump: running, green" }, r.Read("FUEL", fuel));
        r.Now += 1000;
        Assert.Equal(new[] { "Left main pump: running, green" }, r.Read("FUEL", turning));   // said unmarked: the words have no "held"
        r.Now += 1000;
        Assert.Empty(r.Read("FUEL", turning));   // once only
        Assert.Equal(new[] { "Left main pump: running, green" }, r.Read("FUEL", fuel));
    }

    // A pump with XX in its ring and no bar (a draw that stays, not a bar in transit) is never held: it reads nothing.
    [Fact]
    public void An_unreadable_draw_is_not_held()
    {
        var fuel = Own("fuel_apu");
        var xx = fuel with
        {
            Shapes = fuel.Shapes!.Where(s => !(Math.Abs(s.X0 - 130.5f) < 0.6f && Math.Abs(s.Y0 - 588.5f) < 0.6f)).ToList(),
            Texts = fuel.Texts.Append(new DrawnText("XX", 132, 612, 132, 612, 0, A350Rgba.Of("amber"))).ToList(),
        };
        var r = new Reader();
        Assert.Equal(new[] { "Left main pump: running, green" }, r.Read("FUEL", fuel));
        Assert.Empty(r.Read("FUEL", xx));
    }

    // Never across a page change: a read of another page, or of a page with no title, ends what was held.
    [Fact]
    public void A_symbol_is_not_held_across_a_page_change()
    {
        var fuel = Own("fuel_apu");
        var turning = Turned(fuel, 130.5f, 588.5f);
        var r = new Reader();
        r.Read("FUEL", fuel);
        r.Read("HYD", fuel);
        Assert.Empty(r.Read("FUEL", turning));
        r.Read("FUEL", fuel);
        r.Read(null, fuel);
        Assert.Empty(r.Read("FUEL", turning));
    }

    // Never after more than a few seconds (A350SymbolHold.MaxAgeMs), on the reader's own clock.
    [Fact]
    public void A_symbol_is_not_held_after_the_time_limit()
    {
        var fuel = Own("fuel_apu");
        var turning = Turned(fuel, 130.5f, 588.5f);
        var r = new Reader();
        r.Read("FUEL", fuel);
        r.Now += A350SymbolHold.MaxAgeMs;
        Assert.Equal(new[] { "Left main pump: running, green" }, r.Read("FUEL", turning));   // at the limit: held
        r.Read("FUEL", fuel);
        r.Now += A350SymbolHold.MaxAgeMs + 1;
        Assert.Empty(r.Read("FUEL", turning));
    }

    // The SD window and the status display each keep their own hold: one never says what the other read.
    [Fact]
    public void Two_readers_do_not_share_a_held_symbol()
    {
        var fuel = Own("fuel_apu");
        var turning = Turned(fuel, 130.5f, 588.5f);
        var window = new Reader();
        var status = new Reader();
        window.Read("FUEL", fuel);
        Assert.Empty(status.Read("FUEL", turning));
        Assert.Equal(new[] { "Left main pump: running, green" }, window.Read("FUEL", turning));
    }

    // The CRUISE and C/B pages, and the reader's unreadable page (-1, an unknown title: A350SdText.UnreadablePage), have no symbol table
    // (CRUISE has a title and values since 2026-12-20, but no symbol); nor has any page before Tasks 6 to 8 fill them. Such a page reads
    // no symbol and throws nothing, whatever is drawn.
    [Fact]
    public void A_page_with_no_table_reads_no_symbol_and_does_not_throw()
    {
        Assert.Null(A350SdPage.TitleOfPage(A350SdText.UnreadablePage));
        Assert.Equal("CRUISE", A350SdPage.TitleOfPage(13));
        Assert.Empty(A350SdSymbols.Read("CRUISE", A350Fixtures.OwnOf("v2_sd_cruise_air.json", "EWD")!));
        Assert.Equal("FUEL", A350SdPage.TitleOfPage(8));
        var fuel = Own("fuel_apu");
        foreach (var page in new[] { "CRUISE", "C/B", "", "OVHD PNL" })
        {
            Assert.Empty(A350SdSymbols.Read(page, fuel));
            Assert.Empty(A350SdSymbols.Read(page, null, null));
        }
        Assert.Empty(A350SdSymbols.Read("FUEL", fuel with { Shapes = null }));
        foreach (var file in Directory.GetFiles(A350Fixtures.Dir, "v2_sd_*.json").Select(Path.GetFileName))
        {
            var own = A350Fixtures.OwnOf(file!, "EWD")!;
            foreach (var page in A350SdSymbols.Tables.Keys.Append("CRUISE"))
                _ = A350SdSymbols.Read(page, own);
        }
        // The window's text of an unknown page: its title as drawn, the refusal, no symbol line.
        var lines = A350SdText.Build(A350SdPageTests.Retitled("eng_engines", "C/B"), A350SdText.UnreadablePage).Split("\r\n");
        Assert.Equal(new[] { "C/B page", A350MfdPage.NotReadableYet, "Permanent data:" }, lines.Take(3));
    }

    // Pair: v2_sd_elac_apu / v2_sd_elac_switched (the bus tie off: A350_ELEC_BUS_TIE 1 to 0). AC 2A's bus indicator at 763, 605 is a green
    // fill with its bus powered, a white outline without; 1.2.8 said it by its colour alone.
    [Fact]
    public void A_marker_reads_its_colour()
    {
        var indicator = new A350SymbolPlace(A350SymbolKind.Marker, "AC 2A bus indicator", 763, 605);
        Assert.Equal(new[] { "AC 2A bus indicator: green" }, Said("elac_apu", indicator));
        Assert.Equal(new[] { "AC 2A bus indicator: white" }, Said("elac_switched", indicator));
    }

    // Pairs: v2_sd_elac_apu / v2_sd_elac_switched (TR 2's small ring at 749, 660: white, then amber with AC 2 unpowered) and
    // v2_sd_elac_engines / v2_sd_elac_gen1a_fault (GEN 1A's line contactor at 105, 739: green, then not drawn with the generator off).
    // Its colour alone, or the page's words for it (1.2.8's TR feed: white "normal", amber "fault"); not drawn, nothing. (The battery
    // rings of ELEC DC are no contactor: Task 7's fix round 1, they read nothing.)
    [Fact]
    public void A_contactor_reads_its_colour()
    {
        var tr2 = new A350SymbolPlace(A350SymbolKind.Contactor, "TR 2 feed", 749, 660)
        {
            Words = new Dictionary<string, string> { ["white"] = "normal", ["amber"] = "fault" },
        };
        Assert.Equal(new[] { "TR 2 feed: normal, white" }, Said("elac_apu", tr2));
        Assert.Equal(new[] { "TR 2 feed: fault, amber" }, Said("elac_switched", tr2));
        var gen1a = new A350SymbolPlace(A350SymbolKind.Contactor, "GEN 1A", 105, 739);
        Assert.Equal(new[] { "GEN 1A: green" }, Said("elac_engines", gen1a));
        Assert.Empty(Said("elac_gen1a_fault", gen1a));
    }

    // Generators: no 2.0.0 capture shows one in two states, so they read nothing (never a guessed state), whatever is drawn at their
    // place. A brake reads only the arc over the hottest (A_brake_reads_the_arc_over_the_hottest): its wheel, drawn one way hot or cold,
    // reads nothing.
    [Fact]
    public void A_kind_with_no_proven_rule_reads_nothing()
    {
        Assert.Empty(Said("elac_engines", new A350SymbolPlace(A350SymbolKind.Generator, "GEN 1A", 105, 739)));
        Assert.Empty(Said("wheel_engines", new A350SymbolPlace(A350SymbolKind.Brake, "Brake 1", 67, 681.5f, 30)));
        Assert.Empty(Said("wheel_1000_hot", new A350SymbolPlace(A350SymbolKind.Brake, "Brake 12", 474, 872.5f, 30)));
    }

    [Fact(Skip = "needs a 2.0.0 capture: GEN 1A drawn two ways (v2_sd_elac_apu and v2_sd_elac_engines draw it alike, engines off and on; "
        + "v2_sd_elac_gen1a_fault changes only the label's colour and a contactor's ring)")]
    public void A_generator_reads_its_state() => Assert.Fail("Write the generator's rule from the pair, then this test.");

    // Door, proven on v2_sd_door_apu / v2_sd_door_all_open (plan v2-05 Task 8): closed, a green outline (a passenger door's one, a cargo
    // door's two nested); open, an amber fill (a cargo door's with an amber outline). Any other draw reads nothing: an outline in another
    // colour, a fill in another colour, two colours at one door.
    [Fact]
    public void A_door_reads_open_and_closed()
    {
        var door1L = new A350SymbolPlace(A350SymbolKind.Door, "Door 1L", 271, 422);
        var forwardCargo = new A350SymbolPlace(A350SymbolKind.Door, "Forward cargo door", 341, 474);
        Assert.Equal(new[] { "Door 1L: closed, green", "Forward cargo door: closed, green" }, Said("door_apu", door1L, forwardCargo));
        Assert.Equal(new[] { "Door 1L: open, amber", "Forward cargo door: open, amber" }, Said("door_all_open", door1L, forwardCargo));
        Assert.Equal(new[] { "Door 1L: open, amber", "Forward cargo door: open, amber" },
            Said("door_1l_fwd_cargo_open", door1L, forwardCargo));
        // The forward cargo door's outline amber but no fill, its fill green, or its two outlines in two colours: no proven draw.
        string[] Recoloured(string fixture, Func<DrawnShape, DrawnShape> change)
        {
            var own = Own(fixture);
            own = own with { Shapes = own.Shapes!.Select(s => Math.Abs((s.X0 + s.X1) / 2 - 341) < 1 && Math.Abs((s.Y0 + s.Y1) / 2 - 474) < 1 ? change(s) : s).ToList() };
            using var unread = A350SdSymbols.WatchUnread();
            Assert.Empty(Said("TEST", own, null, forwardCargo));
            return unread.Seen.ToArray();
        }
        var amber = new A350Rgba(1, 0.55f, 0, 1);
        Assert.Equal(new[] { "TEST Forward cargo door: an amber outline" }, Recoloured("door_apu", s => s with { Colour = amber }));
        Assert.Equal(new[] { "TEST Forward cargo door: a green fill" },
            Recoloured("door_all_open", s => s with { Colour = new A350Rgba(0.15294118f, 0.84705883f, 0.101960786f, 1) }));
        Assert.Single(Recoloured("door_apu", s => s.X1 - s.X0 > 25 ? s with { Colour = amber } : s));
    }

    // Surface (a flight control surface's pointer on its scale), proven on v2_sd_fctl_eng1_only / v2_sd_fctl_apu (plan v2-05 Task 8): a
    // bar 15 px wide inside the scale's outline (16 by 123), 4 px tall on the scale's middle mark "neutral", running from that mark toward
    // an end "deflected" (the elevators' 61 px with no hydraulic pressure); outline and bar in one colour, said after it. The scale's ends
    // carry no label, so no side is said.
    [Fact]
    public void A_surface_reads_neutral_and_deflected()
    {
        var elevator = new A350SymbolPlace(A350SymbolKind.Surface, "Left elevator", 241.5f, 536) { Width = 16, Height = 123 };
        var aileron = new A350SymbolPlace(A350SymbolKind.Surface, "Left outer aileron", 63.5f, 781) { Width = 16, Height = 123 };
        Assert.Equal(new[] { "Left elevator: neutral, green", "Left outer aileron: neutral, green" }, Said("fctl_eng1_only", elevator, aileron));
        Assert.Equal(new[] { "Left elevator: deflected, amber", "Left outer aileron: deflected, amber" }, Said("fctl_apu", elevator, aileron));
        Assert.Equal(new[] { "Left elevator: neutral, green", "Left outer aileron: deflected, green" }, Said("fctl_engines", elevator, aileron));
        // A place with no size reads nothing; a bar off the middle mark (moved 20 px down) is no proven draw.
        Assert.Empty(Said("fctl_engines", elevator with { Width = 0, Height = 0 }));
        var own = Own("fctl_engines");
        var moved = own with
        {
            Shapes = own.Shapes!.Select(s => s.Kind == "fill" && Math.Abs((s.X0 + s.X1) / 2 - 241.5f) < 1 && s.Y1 - s.Y0 < 6
                ? s with { Y0 = s.Y0 + 20, Y1 = s.Y1 + 20 } : s).ToList(),
        };
        Assert.Empty(Said("TEST", moved, null, elevator));
    }

    // A surface airborne (v2_sd_fctl_airborne, 2026-12-19: about 9000 ft in a climb).
    // The scale's two end lines, drawn in the pointer's color in every ground capture, are not drawn there: the scale
    // is its grey bar alone (15 by 120 px), and the pointer's own colour is said. The elevators' pointers run from the middle mark to an
    // end, the ailerons' sit on it. With no scale at all at the place (its grey bar taken away) a surface still reads nothing.
    [Fact]
    public void A_surface_reads_airborne_where_its_scale_has_no_end_lines()
    {
        var elevator = new A350SymbolPlace(A350SymbolKind.Surface, "Left elevator", 241.5f, 536) { Width = 16, Height = 123 };
        var aileron = new A350SymbolPlace(A350SymbolKind.Surface, "Left outer aileron", 63.5f, 781) { Width = 16, Height = 123 };
        Assert.Equal(new[] { "Left elevator: deflected, green", "Left outer aileron: neutral, green" }, Said("fctl_airborne", elevator, aileron));
        var own = Own("fctl_airborne");
        var bare = own with { Shapes = own.Shapes!.Where(s => A350Rgba.NameOf(s.Colour) != "grey").ToList() };
        Assert.Empty(Said("TEST", bare, null, elevator, aileron));
    }

    // Pair: v2_sd_wheel_1000_hot (the owner's A350-1000 after landing, 2026-12-20: brake 12 the hottest at 325 degrees, amber) and
    // v2_sd_wheel_engines_more (the A350-900 after landing: brakes 5 and 6 the hottest at 185, green), beside v2_sd_wheel_parked (125 to
    // 135) and _engines (10 to 25), which draw none. A hot brake's wheel is drawn as a cold one's (white outline, white hatch): the one
    // thing drawn for a brake's state is the arc over the hottest brake's wheel, a stroke 40 by 9 px on the top of its outline, green,
    // or amber over an amber temperature.
    [Fact]
    public void A_brake_reads_the_arc_over_the_hottest()
    {
        var brake11 = new A350SymbolPlace(A350SymbolKind.Brake, "Brake 11", 343.5f, 833.1f);
        var brake12 = new A350SymbolPlace(A350SymbolKind.Brake, "Brake 12", 475.2f, 833.1f);
        Assert.Equal(new[] { "Brake 12: hottest, amber" }, Said("wheel_1000_hot", brake11, brake12));
        var brake6 = new A350SymbolPlace(A350SymbolKind.Brake, "Brake 6", 200.2f, 785.1f);
        Assert.Equal(new[] { "Brake 6: hottest, green" }, Said("wheel_engines_more", brake6));
        Assert.Empty(Said("wheel_parked", brake6));
        Assert.Empty(Said("wheel_engines", brake6));
        // An arc drawn in a colour no capture shows is never said as the hottest.
        var own = Own("wheel_1000_hot");
        var white = own.Shapes!.First(s => A350Rgba.NameOf(s.Colour) == "white").Colour;
        var recoloured = own with { Shapes = own.Shapes!.Select(s => A350Rgba.NameOf(s.Colour) == "amber" && s.Kind == "stroke" ? s with { Colour = white } : s).ToList() };
        Assert.Empty(Said("TEST", recoloured, null, brake12));
    }

    // Nothing a symbol says is a number formatted for the culture: the same words under a comma-decimal culture.
    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void Symbols_read_the_same_in_a_comma_culture(string culture)
    {
        var expected = Said("fuel_apu", CrossfeedA, LeftMainPump, CrossfeedLine);
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            Assert.Equal(expected, Said("fuel_apu", CrossfeedA, LeftMainPump, CrossfeedLine));
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }
}
