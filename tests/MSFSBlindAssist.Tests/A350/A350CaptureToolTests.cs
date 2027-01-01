using System.Globalization;
using System.Text.RegularExpressions;
using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.Tools.A350Capture;

namespace MSFSBlindAssist.Tests.A350;

// tools/A350Capture: what it names, what it takes for a change, what it finds unread. The simulator half (Program, SimAnswers) is run
// by hand; its source is only held to asking, never writing.
public class A350CaptureToolTests
{
    private static A350DrawCapture Fixture(string name) => A350Fixtures.Capture(name + ".json");

    private static DrawnText Text(string text, float x = 100, float y = 100, string colour = "white") =>
        new(text, x, y, x, y, 0, A350Rgba.Of(colour));

    private static A350DrawCapture With(A350DrawCapture c, params DrawnText[] more) => c with { Texts = c.Texts.Concat(more).ToList() };

    /// <summary>An engine with the six units on, whose center upper unit draws what the test says; the gauges draw nothing.</summary>
    private sealed class UnitsEngine(Func<int, A350DrawCapture?> centerUpper) : A350FakeEngine
    {
        public int TornUnits { get; set; }
        public int State { get; set; } = 2;

        public override IReadOnlyList<A350UnitFacts> Units()
        {
            if (TornUnits > 0) { TornUnits--; throw new A350TornReadingException("mid-change"); }
            return new[] { 6, 1, 4, 3, 2, 5 }.Select(t => new A350UnitFacts(t * 10, t, State, 9, 9, 7, 7)).ToList();
        }

        public override string? DisplayClassOf(int display) => "BLANK";

        public override A350DrawCapture Draw(string display, int index) =>
            display == CaptureTargets.UnitGauge && index == 3 && centerUpper(Taken) is { } c ? c : Drawn(display);
    }

    // ---- names

    [Theory]
    [InlineData("tcas_ra", "v2_tcas_ra.json")]
    [InlineData("v2_TCAS RA.json", "v2_tcas_ra.json")]
    [InlineData(" pfd-cpt flare ", "v2_pfd_cpt_flare.json")]
    public void A_file_is_named_as_a_fixture(string given, string file) => Assert.Equal(file, CaptureTargets.FileName(CaptureTargets.CleanName(given)!));

    [Theory]
    [InlineData("")]
    [InlineData("../")]
    [InlineData("v2_")]
    public void A_name_with_nothing_in_it_is_none(string given) => Assert.Null(CaptureTargets.CleanName(given));

    [Fact]
    public void A_set_is_named_kind_first()
    {
        Assert.Equal("v2_unit_center_upper_gate.json", CaptureTargets.FileName(CaptureTargets.OfUnit(A350Unit.CenterUpper), "gate"));
        Assert.Equal("v2_units_gate.json", CaptureTargets.UnitsFileName("gate"));
        Assert.Equal(CaptureTargets.All.Count, CaptureTargets.All.Select(t => t.Name).Distinct().Count());
    }

    [Theory]
    [InlineData("FCU", null, "fcu")]
    [InlineData("RMP", null, "rmp1")]
    [InlineData("rmp", "3", "rmp3")]
    [InlineData("RMP2", null, "rmp2")]
    [InlineData("HUD", "fo", "hud_fo")]
    [InlineData("ISIS", null, "isis1")]
    [InlineData("center-upper", null, "unit_center_upper")]
    [InlineData("InnerLeft", null, "unit_inner_left")]
    [InlineData("REFUEL_PANEL#0", null, "refuel_panel_0")]
    public void A_gauge_or_a_unit_is_found(string what, string? side, string name) => Assert.Equal(name, CaptureTargets.Parse(what, side).Target?.Name);

    [Theory]
    [InlineData("PFD", null, A350Screen.CaptainPfd)]
    [InlineData("nd", "fo", A350Screen.FirstOfficerNd)]
    [InlineData("MFD", "right", A350Screen.FirstOfficerMfd)]
    [InlineData("EWD", null, A350Screen.EngineWarning)]
    [InlineData("SD", null, A350Screen.SystemDisplay)]
    public void A_display_is_its_screen(string what, string? side, A350Screen screen) => Assert.Equal(screen, CaptureTargets.Parse(what, side).Screens[0]);

    [Theory]
    [InlineData("OIS", null)]
    [InlineData("CTR", null)]
    [InlineData("PFD", "middle")]
    [InlineData("RMP", "4")]
    public void What_is_not_drawn_says_so(string what, string? side) => Assert.NotNull(CaptureTargets.Parse(what, side).Error);

    // ---- reading

    [Fact]
    public void A_torn_draw_is_asked_once_more_of_a_fresh_reading()
    {
        var engine = new UnitsEngine(taken => taken == 1 ? A350FakeEngine.Failed("DU_A350") : Fixture("v2_unit_center_upper_ground"));
        var draw = new CaptureReader(engine).Read(_ => new[] { CaptureTargets.OfUnit(A350Unit.CenterUpper) }).Draws.Single();
        Assert.Equal(2, engine.Taken);
        Assert.True(draw.Capture!.Ok);
        Assert.Null(CaptureReader.Nothing(draw));
    }

    [Fact]
    public void A_draw_torn_twice_and_units_torn_twice_are_told_never_saved()
    {
        var torn = new CaptureReader(new UnitsEngine(_ => A350FakeEngine.Failed("DU_A350"))).Read(_ => new[] { CaptureTargets.OfUnit(A350Unit.CenterUpper) }).Draws.Single();
        Assert.Null(torn.Capture);
        Assert.Equal("the draw failed", torn.Why);

        var set = new CaptureReader(new UnitsEngine(_ => null) { TornUnits = 9 }).Read(units => { Assert.Null(units); return CaptureTargets.Units; });
        Assert.All(set.Draws, d => Assert.Equal("the units could not be read", CaptureReader.Nothing(d)));
    }

    [Theory]
    [InlineData("v2_unit_inner_left_off", 0, "dark: the unit is off")]
    [InlineData("v2_pfd_cpt_dark", 2, "dark: it draws nothing")]
    [InlineData("v2_unit_outer_left_ground", 2, "blank: no display of its own is on it (the OIS is a web page over it)")]
    [InlineData("v2_unit_inner_left_starting", 1, null)]
    [InlineData("v2_unit_center_lower_ground", 2, null)]
    public void A_unit_with_nothing_on_it_says_why(string fixture, int state, string? why) =>
        Assert.Equal(why, CaptureReader.Nothing(new CaptureDraw(CaptureTargets.Units[0], Fixture(fixture), null, A350UnitTables.StateOf(state))));

    [Theory]
    [InlineData("v2_hud_cpt_stowed", true)]
    [InlineData("v2_rmp1_brt_off", true)]
    [InlineData("v2_bat_2_off", true)]
    [InlineData("v2_rmp1_vhf", false)]
    public void A_dark_gauge_is_no_file(string fixture, bool dark) =>
        Assert.Equal(dark, CaptureReader.Nothing(new CaptureDraw(CaptureTargets.Gauges[0], Fixture(fixture), null, null)) is not null);

    // ---- changes

    [Fact]
    public void Numbers_that_count_and_tapes_that_roll_are_no_news()
    {
        var watch = new CaptureWatch(new WatchLimits());
        var before = With(A350FakeEngine.Drawn("SFD"), Text("FL 350"), Text("250", 40, 200), Text("10:42:07", 300));
        var after = With(A350FakeEngine.Drawn("SFD"), Text("FL 351"), Text("251", 40, 230), Text("10:42:08", 300));
        Assert.Equal("first look", watch.News("sfd", CaptureMarks.Of(before)));
        Assert.Null(watch.News("sfd", CaptureMarks.Of(before)));
        Assert.Null(watch.News("sfd", CaptureMarks.Of(after)));
    }

    [Fact]
    public void A_short_lived_word_is_kept_once_and_what_goes_is_told()
    {
        var watch = new CaptureWatch(new WatchLimits());
        var calm = With(A350FakeEngine.Drawn("SFD"), Text("SPEED", colour: "green"));
        var shear = With(calm, Text("WIND SHEAR", colour: "red"));
        watch.News("a", CaptureMarks.Of(calm));
        Assert.Equal("now SFD: \"WIND SHEAR\" red", watch.News("a", CaptureMarks.Of(shear)));
        Assert.Null(watch.News("a", CaptureMarks.Of(calm)));     // written already
        Assert.Null(watch.News("a", CaptureMarks.Of(shear)));
        Assert.Null(watch.News("a", CaptureMarks.Of(calm)));
        Assert.Equal("gone SFD: \"SPEED\" green", watch.News("a", CaptureMarks.Of(A350FakeEngine.Drawn("SFD"))));
    }

    [Fact]
    public void A_shape_of_a_new_color_is_news_and_a_moved_one_is_not()
    {
        static A350DrawCapture Shape(string colour, float y) => A350FakeEngine.Drawn("SFD") with
        {
            Shapes = new[] { new DrawnShape("fill", 20, y, 30, y + 40, 0, A350Rgba.Of(colour)) },
        };
        var watch = new CaptureWatch(new WatchLimits());
        watch.News("a", CaptureMarks.Of(Shape("green", 100)));
        Assert.Null(watch.News("a", CaptureMarks.Of(Shape("green", 140))));
        Assert.Contains("fill red", watch.News("a", CaptureMarks.Of(Shape("red", 100))));
    }

    [Fact]
    public void Two_seconds_of_one_flight_state_differ_in_nothing_and_two_states_do()
    {
        string? News(string first, string second)
        {
            var watch = new CaptureWatch(new WatchLimits());
            watch.News("a", CaptureMarks.Of(Fixture(first)));
            return watch.News("a", CaptureMarks.Of(Fixture(second)));
        }
        Assert.Null(News("v2_pfd_cpt_flight_op_climb", "v2_pfd_cpt_flight_op_climb"));
        Assert.Contains("PFD left", News("v2_pfd_cpt_flight_level_2000", "v2_pfd_cpt_flight_op_climb"));
        Assert.Contains("SAFETY TEST", News("v2_unit_inner_left_off", "v2_unit_inner_left_starting"));
    }

    [Fact]
    public void A_used_up_source_writes_only_what_is_red_or_amber_and_new()
    {
        var watch = new CaptureWatch(new WatchLimits(Files: 3, PerSource: 1));
        var calm = A350FakeEngine.Drawn("SFD");
        watch.News("a", CaptureMarks.Of(calm));
        watch.Wrote("a", 10);
        Assert.Null(watch.News("a", CaptureMarks.Of(With(calm, Text("ALT CRZ", colour: "green")))));
        Assert.Equal(1, watch.Withheld);
        Assert.NotNull(watch.News("a", CaptureMarks.Of(With(calm, Text("TCAS RA", colour: "red")))));
        watch.Wrote("a", 10);
        Assert.False(watch.Full);
        watch.Wrote("a", 10);
        Assert.True(watch.Full);
        Assert.Null(watch.News("b", CaptureMarks.Of(calm)));
    }

    [Fact]
    public void An_index_line_keeps_its_columns_in_any_culture()
    {
        var was = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("sv-SE");
            Assert.Equal("2026-12-24 10:05:03.2Z\tv2_a.json\tpfd\tnow a b",
                CaptureWatch.IndexLine(new DateTime(2026, 12, 24, 10, 5, 3, 200, DateTimeKind.Utc), "v2_a.json", "pfd", "now a\tb"));
        }
        finally { CultureInfo.CurrentCulture = was; }
    }

    // A power-up as the watch sees it: dark, the self test, the display. Each is one file; a reading that throws and an aircraft that is
    // gone are lines of the index, and the watch goes on.
    [Fact]
    public void A_watch_writes_a_power_up()
    {
        var engine = new UnitsEngine(taken => taken switch
        {
            1 or 2 => Fixture("v2_unit_inner_left_off"),
            3 or 4 => Fixture("v2_unit_inner_left_starting"),
            5 => throw new InvalidOperationException("reload"),
            _ => Fixture("v2_unit_center_upper_ground"),
        });
        var index = new List<string>();
        var files = new List<string>();
        double ms = 0;
        int looks = 0;
        var run = new CaptureWatchRun(new CaptureReader(engine), () => ++looks != 7, new WatchLimits(), (file, _) => { files.Add(file); return 1000; },
            index.Add, () => TimeSpan.FromMilliseconds(ms), wait => { ms += wait; return false; });
        string end = run.Run("boot", TimeSpan.FromSeconds(20), 1000);
        Assert.Equal(new[] { "v2_unit_center_upper_boot_001.json", "v2_unit_center_upper_boot_002.json" }, files);
        Assert.Contains(index, l => l.Contains("a reading failed: reload"));
        Assert.Contains(index, l => l.Contains("the A350 is not there"));
        Assert.Contains("2 files", end);
        Assert.EndsWith(end, index[^1]);
    }

    // ---- reading a saved capture

    [Fact]
    public void A_capture_reads_as_the_app_reads_it()
    {
        Assert.Equal(new[] { "Battery voltage: 28.0 V, grey" }, CaptureText.Read(Fixture("v2_bat_0")).Single().Lines);
        var unit = CaptureText.Read(Fixture("v2_unit_center_upper_ground"));
        Assert.Equal(new[] { "EWD, left half", "SD, right half" }, unit.Select(p => p.Name));
        Assert.Contains("Elec DC page", unit[0].Lines);
        Assert.Contains("ELEC BAT EMER 1 OFF, amber", unit[1].Lines);
        Assert.Equal("dark", CaptureText.Read(Fixture("v2_pfd_cpt_dark")).Single().Note);
        Assert.Equal(new[] { "SAFETY TEST IN PROGRESS (MAX 30 SECONDS)" }, CaptureText.Read(Fixture("v2_unit_inner_left_starting")).Single().Lines);
    }

    [Fact]
    public void Gaps_are_the_texts_and_shapes_no_line_rests_on()
    {
        var bat = Fixture("v2_bat_0");
        var reader = CaptureText.ReaderOf("BAT")!;
        var known = CaptureGaps.Of(bat, reader);
        Assert.Empty(known.Texts);

        var more = With(bat, Text("CHARGING", 40, 50, "amber")) with
        {
            Shapes = bat.Shapes!.Append(new DrawnShape("stroke", 10, 10, 60, 12, 0, A350Rgba.Of("amber"))).ToList(),
        };
        var gaps = CaptureGaps.Of(more, reader);
        Assert.Equal(new[] { "\"CHARGING\" amber at 40, 50" }, gaps.Texts);
        Assert.Contains("stroke amber 50 by 2 at 10, 10", gaps.Shapes);
        Assert.Equal(known.Shapes.Count + 1, gaps.Shapes.Count);
    }

    // The tool only asks the simulator: no call of SimConnect that sets, sends or maps anything, no input, no calculator code.
    [Fact]
    public void The_tool_holds_no_call_that_writes_into_the_simulator()
    {
        string dir = Path.Combine(ClaudeContextBudgetTests.RepoRoot(), "tools", "A350Capture");
        var files = Directory.GetFiles(dir, "*.cs", SearchOption.AllDirectories).Where(f => !Path.GetRelativePath(dir, f).Split(Path.DirectorySeparatorChar).Any(p => p is "bin" or "obj")).ToList();
        Assert.Contains(files, f => f.EndsWith("SimAnswers.cs", StringComparison.Ordinal));
        var writes = new Regex(@"SetData|TransmitClientEvent|ClientData|MapClientEvent|SetInputEvent|ExecuteCalculator|SetLVar|SendEvent|new SimConnectManager|WriteProcessMemory");
        Assert.Empty(files.Where(f => writes.IsMatch(File.ReadAllText(f))).Select(Path.GetFileName));
    }
}
