using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

// A good draw that holds a piece of the aircraft's memory for a text ([A350-58]). The texts are those of four recordings of 2026-12-24:
// v2_nd_mapdata_flag, v2_unit_center_lower_flight1_085, v2_unit_center_upper_flight1_056 and _003.
public class A350TornTextTests
{
    private const string OnTheNd = "x\u00B9\u0096\u0006,\u00D1$";
    private const string OnTheMfd = ",\u00D1$";
    private const string OnTheEwd = "\u00B8\u00DD{\u0001\u001C\u00D1$";
    private const string OnTheEwdAlone = "\u0004";

    private const int CenterUpper = 46559632;

    private static DrawnText Text(string text, float y = 409) => new(text, 1258, y, 417, y, 1, null);

    [Theory]
    [InlineData(OnTheNd)]
    [InlineData(OnTheMfd)]
    [InlineData(OnTheEwd)]
    [InlineData(OnTheEwdAlone)]
    [InlineData("dme_elevation")]   // on the PFD in SPD BRK AUTO EXT's place, 2026-12-25
    public void A_piece_of_memory_is_no_text(string text) => Assert.True(A350TornText.Is(text));

    [Theory]
    [InlineData("SPEED BRK")]
    [InlineData("lvr clb")]
    [InlineData("____")]
    [InlineData("_")]
    [InlineData("RWY COND ...........................____")]
    [InlineData("")]
    [InlineData("~{|}")]
    [InlineData("{OETF TA\u0092IF RGNL ARPT, INFO INDIA.")]
    [InlineData("{OETF TA\u00E2\u0080\u0099IF RGNL ARPT")]
    [InlineData("TA\u0019IF")]
    public void A_drawn_text_is_one(string text) => Assert.False(A350TornText.Is(text));

    [Fact]
    public void No_test_capture_holds_one()
    {
        var captures = Directory.GetFiles(A350Fixtures.Dir, "*.json").Where(f => File.ReadAllText(f).Contains("\"Gauge\"")).ToList();
        Assert.True(captures.Count > 200);
        Assert.Empty(captures.Where(f => A350TornText.In(A350Fixtures.Capture(f))));
    }

    /// <summary>A component whose FCU holds the text in the readings named.</summary>
    private static A350FakeEngine Holding(string text, Func<int, bool> readings) => new()
    {
        DrawWith = (taken, display, _) => readings(taken)
            ? A350FakeEngine.Drawn(display, Text("SEAT BELTS", 341), Text(text), Text("COMPANY MSG", 443))
            : A350FakeEngine.Drawn(display, Text("SEAT BELTS", 341), Text("SPEED BRK"), Text("COMPANY MSG", 443)),
    };

    [Theory]
    [InlineData(OnTheNd)]
    [InlineData(OnTheMfd)]
    [InlineData(OnTheEwd)]
    [InlineData(OnTheEwdAlone)]
    public async Task A_gauge_holding_one_is_read_again(string text)
    {
        var engine = Holding(text, taken => taken == 1);
        using var service = new A350DisplayService(engine);
        var cap = Assert.Single((await service.DrawAsync(("FCU", 0)))!);
        Assert.Equal(2, engine.Taken);
        Assert.Equal(new[] { "SEAT BELTS", "SPEED BRK", "COMPANY MSG" }, cap.Texts.Select(t => t.Text));
    }

    [Fact]
    public async Task A_window_still_gets_the_rest_of_a_draw_torn_twice()
    {
        using var service = new A350DisplayService(Holding(OnTheEwd, _ => true));
        var cap = Assert.Single((await service.DrawAsync(("FCU", 0)))!);
        Assert.True(cap.Ok);
        Assert.Equal(new[] { "SEAT BELTS", "", "COMPANY MSG" }, cap.Texts.Select(t => t.Text));
    }

    [Fact]
    public async Task The_call_outs_get_no_gauge_torn_twice()
    {
        using var service = new A350DisplayService(Holding(OnTheEwd, taken => taken <= 2));
        var gauges = new[] { ("FCU", 0) };
        Assert.Null(Assert.Single((await service.ReadAsync(Array.Empty<A350Screen>(), gauges))!.Gauges));
        Assert.NotNull(Assert.Single((await service.ReadAsync(Array.Empty<A350Screen>(), gauges))!.Gauges));
    }

    /// <summary>The center upper unit on the ground, one of the E/WD's own texts replaced in the readings named.</summary>
    private static A350ScreenReadTests.Scripted CenterUpperUnit(Func<int, bool> readings, out string replaced)
    {
        var good = A350Fixtures.Capture("v2_unit_center_upper_ground.json");
        int ewd = good.Displays!.First(d => d.Class == "EWD").Ptr;
        int at = good.Texts.ToList().FindLastIndex(t => t.Display == ewd && t.Text.Trim().Length > 3);
        replaced = good.Texts[at].Text;
        var units = new TornUnits(A350ScreenReadTests.Rows("v2_units_ground"), readings,
            good with { Texts = good.Texts.Select((t, i) => i == at ? t with { Text = OnTheEwd } : t).ToList() });
        units.Draws[CenterUpper] = good;
        return units;
    }

    private sealed class TornUnits(List<A350ScreenReadTests.Row> rows, Func<int, bool> readings, A350DrawCapture torn)
        : A350ScreenReadTests.Scripted(rows)
    {
        public override A350DrawCapture Draw(string display, int index) =>
            Rows[index].Ptr == CenterUpper && readings(Taken) ? torn : base.Draw(display, index);
    }

    [Fact]
    public async Task A_unit_holding_one_is_read_again()
    {
        var units = CenterUpperUnit(taken => taken == 1, out string replaced);
        using var service = new A350DisplayService(units);
        var reading = Assert.Single((await service.ReadAsync(A350Screen.EngineWarning))!);
        Assert.Equal(2, units.Taken);
        Assert.Contains(reading.Shown!.Capture.Texts, t => t.Text == replaced);
    }

    [Fact]
    public async Task A_window_reads_a_unit_torn_twice_without_that_text()
    {
        using var service = new A350DisplayService(CenterUpperUnit(_ => true, out _));
        var reading = Assert.Single((await service.ReadAsync(A350Screen.EngineWarning))!);
        Assert.False(reading.Failed);
        Assert.NotEmpty(reading.Shown!.Capture.Texts);
        Assert.False(A350TornText.In(reading.Shown.Capture));
    }

    // The call-outs keep their last reading of the torn screen; the other half of the same unit is still read.
    [Fact]
    public async Task The_call_outs_get_no_screen_torn_twice_but_its_neighbour()
    {
        using var service = new A350DisplayService(CenterUpperUnit(taken => taken <= 2, out _));
        var screens = new[] { A350Screen.EngineWarning, A350Screen.SystemDisplay };
        var none = Array.Empty<(string, int)>();
        var torn = (await service.ReadAsync(screens, none))!.Screens!;
        Assert.Equal((true, false), (torn[0].Failed, torn[1].Failed));
        Assert.NotEmpty(torn[1].Shown!.Capture.Texts);
        var good = (await service.ReadAsync(screens, none))!.Screens!;
        Assert.Equal((false, false), (good[0].Failed, good[1].Failed));
    }

    // A text that stays is something the A350 draws and MSFSBA does not know: it may not silence the E/WD for good.
    [Fact]
    public async Task A_text_that_stays_leaves_only_itself_out_after_a_few_ticks()
    {
        using var service = new A350DisplayService(CenterUpperUnit(_ => true, out _));
        var failed = new List<bool>();
        A350ScreenReading? last = null;
        for (int tick = 0; tick <= A350DisplayService.MaxTornTicks; tick++)
        {
            last = Assert.Single((await service.ReadAsync(new[] { A350Screen.EngineWarning }, Array.Empty<(string, int)>()))!.Screens!);
            failed.Add(last.Failed);
        }
        Assert.Equal(Enumerable.Repeat(true, A350DisplayService.MaxTornTicks).Append(false), failed);
        Assert.False(A350TornText.In(last!.Shown!.Capture));
    }

    // The MFD's reader says so in the text's place, and the check box is no longer named by it.
    [Fact]
    public void The_mfd_says_unreadable_in_its_place()
    {
        var display = new DrawnDisplay(7, "FMGS", 0, 0, 1);
        var unit = A350FakeEngine.Drawn("DU_A350", Text(OnTheMfd) with { Display = 7 }, Text(OnTheEwd) with { Display = 8 })
            with { Displays = new[] { display, new DrawnDisplay(8, "FMGC", 0, 0, 1) } };
        Assert.Equal(new[] { OnTheMfd, "" }, A350TornText.Without(unit).Texts.Select(t => t.Text));
        var own = A350UnitSplit.Split(unit)[0].Own;
        Assert.Contains(A350MfdShapes.ReadCapture(own), l => l.Spoken.Contains(A350MfdPage.Unreadable));
        Assert.DoesNotContain(A350MfdShapes.ReadCapture(own), l => l.Spoken.Contains('\u00D1'));
    }
}
