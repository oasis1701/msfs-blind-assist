using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>
/// Plan 28's fixes after the sim checks of 2026-11-26, on the RMP: a VHF 3 swap into the datalink mode reads back what the screen shows
/// (S1), and the label STBY over the selected standby is no line of the VHF page (S3). On 2.0.0's capture of the captain's RMP (plan
/// v2-04: VHF 3 active DATA, VHF 1's standby selected, the label STBY over it at the top).
/// </summary>
public class A350RmpSimFixesTests
{
    private const string DataActive = "v2_rmp1_vhf";

    private static IReadOnlyList<RmpLine> Read(string fixture) => A350RmpPage.Read(A350Fixtures.Capture(fixture + ".json"));

    // S3: the label STBY over the selected standby (line 1 here, drawn at the top) is no line: the selected standby is told by its cyan.
    [Fact]
    public void The_stby_label_over_the_selected_standby_is_no_line()
    {
        Assert.Equal(new[]
        {
            "VHF1: active 122.800, white; standby 123.450, cyan; selected to transmit, green",
            "VHF2: active 121.500, white; standby 124.850, white",
            "VHF3: active DATA, white; standby 121.500, white",
            "SQUAWK : 2000, white",
        }, Read(DataActive).Select(l => l.Spoken));
        Assert.Equal(4, A350GroundDisplays.ReadRmp(A350Fixtures.Capture(DataActive + ".json")).Count);
    }

    // S3 with line 3 selected and its standby DATA (RMP 3 with VHF 3 active 122.800): the label over line 3 is no line either.
    [Fact(Skip = "needs a 2.0.0 capture: RMP 3 with VHF 3 active 122.800 and its standby DATA selected")]
    public void The_stby_label_over_line_3_is_no_line() =>
        Assert.Contains("VHF3: active 122.800, white; standby DATA, cyan", Read("v2_rmp3_vhf3_voice").Select(l => l.Spoken));

    // S3, line 2 selected: the label drawn over VHF 2's standby is no line either.
    [Fact]
    public void The_stby_label_over_line_2_is_no_line()
    {
        var capture = A350Fixtures.Capture(DataActive + ".json");
        var texts = capture.Texts.Select(t => t.Text switch
        {
            "STBY" => t with { Y = 270, LocalY = 270 },
            "124.850" => t with { Colour = A350Rgba.Of("cyan") },
            "123.450" => t with { Colour = A350Rgba.Of("white") },
            _ => t,
        }).ToList();
        var said = A350RmpPage.Read(capture with { Texts = texts }).Select(l => l.Spoken).ToList();
        Assert.DoesNotContain(said, l => l.StartsWith("STBY", StringComparison.Ordinal));
        Assert.Equal(4, said.Count);
    }

    // The SQWK page's own STBY, the transponder's mode, stays a line.
    [Fact(Skip = "needs a 2.0.0 capture: the SQWK page with the transponder in STBY")]
    public void The_squawk_pages_stby_stays()
    {
        Assert.Contains("STBY, white", Read("v2_rmp1_sqwk_stby").Select(l => l.Spoken));
    }

    // S1: the slot's text as drawn, a word in place of the number.
    [Fact]
    public void A_slot_reads_as_drawn_when_it_holds_no_frequency()
    {
        var lines = Read(DataActive);
        Assert.Equal("DATA", A350RmpPage.VhfShown(lines, 3, active: true));
        Assert.Equal("121.500", A350RmpPage.VhfShown(lines, 3, active: false));
        Assert.Null(A350RmpPage.VhfHz(lines, 3, active: true));
        Assert.Null(A350RmpPage.VhfShown(lines, 4, active: true));
    }

    [Fact]
    public void A_swap_into_the_datalink_mode_reads_back_as_drawn()
    {
        Assert.Equal("VHF 3 active DATA", A350RmpTuning.SwapReadBack(3, null, null, null, "DATA"));
        // A screen that really could not be read still says so.
        Assert.Equal("VHF 3 swap sent. The RMP could not be read.", A350RmpTuning.SwapReadBack(3, null, null, null, null));
        Assert.Equal("VHF 3 swap sent. The RMP could not be read.", A350RmpTuning.SwapReadBack(3, null, null, null));
        // A known standby that did not come in: the screen as drawn, after "not taken".
        Assert.Equal("121.900: not taken. VHF 1 active DATA", A350RmpTuning.SwapReadBack(1, 121_900_000, null, null, "DATA"));
        // A frequency read wins over the drawn text.
        Assert.Equal("VHF 3 active 122.800", A350RmpTuning.SwapReadBack(3, null, null, 122_800_000, "122.800"));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task A_panel_swap_of_vhf_3_into_data_says_vhf_3_active_data(int rmp)
    {
        var speech = new SpeechCapture();
        var sim = new SimConnectManager(IntPtr.Zero);
        var screen = Read(DataActive);
        var def = new IniBuildsA350Definition
        {
            Clock = () => 100_000,
            CanLand = _ => true,
            Send = (_, _) => { },
            ReRead = (_, _) => { },
            Delay = _ => Task.CompletedTask,
            ReadFresh = (_, _, _) => Task.FromResult<double?>(null),
            Cached = (_, _) => null,
            IsMuted = _ => false,
            ActiveBatches = _ => new[] { 0 },
            RmpScreenRead = _ => Task.FromResult<IReadOnlyList<RmpLine>?>(screen),
        };
        def.Attach(sim);
        _ = def.GetVariables();
        string key = A350RmpTuning.SwapKey(rmp, 3);
        Assert.True(def.HandleUIVariableSet(key, 1, def.GetVariables()[key], sim, speech));
        for (int i = 0; i < 200 && speech.All.Count == 0; i++)
            await Task.Delay(5);
        Assert.Equal(new[] { "VHF 3 active DATA" }, speech.All);
    }
}
