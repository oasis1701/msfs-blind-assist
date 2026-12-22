using System.Text.Json;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

// The layout turns a gauge's drawn texts into rows in reading order and cuts a display into the parts it draws. Fixtures: the
// center upper unit on 2.0.0 at EDHI (plan v2-05), each display in its own coordinates.
public class A350DrawLayoutTests
{
    private static A350DrawCapture Ewd(string file) => A350Fixtures.OwnOf(file + ".json", "EWD")!;

    private static A350DrawCapture Sd(string file) => A350Fixtures.OwnOf(file + ".json", "SD")!;

    private static string Show(IReadOnlyList<DrawnCell> row) => string.Join(" | ", row.Select(c => c.Text + "{" + c.Colour + "}"));

    // Plan v2-04 Task 5: on 2.0.0 the ND is a display of its own on either side's unit, read in its own coordinates; the layout's
    // rectangle is its whole screen (836 by 1024), the same on both sides, and the vertical display its bottom.
    [Fact]
    public void The_nd_is_read_on_its_own_screen()
    {
        var cpt = A350Fixtures.OwnOf("v2_pfd_cpt_aligning.json", "ND")!;
        Assert.Contains(A350DrawLayout.Region(cpt.Texts, A350DrawLayout.NdScreen), t => t.Text == "MAP NOT AVAIL");
        Assert.True(A350DrawLayout.NdScreen.Contains(418, 332));
        Assert.False(A350DrawLayout.NdScreen.Contains(1098, 332));
        Assert.True(A350DrawLayout.NdVerticalDisplay.Contains(418, 960));
        Assert.False(A350DrawLayout.NdVerticalDisplay.Contains(418, 600));
    }

    // The system display's warning display (under its mailbox): each line one row, a waiting alert's "..." its own row here (the E/WD
    // reader says it on its alert's line, A350EwdTests).
    [Fact]
    public void The_warning_display_reads_in_rows_with_colours()
    {
        var wd = A350DrawLayout.Region(Sd("v2_ewd_gen1a_queued").Texts, A350DrawLayout.CtrWarningDisplay);
        Assert.Equal(new[]
        {
            "CONFIG SPEED BRAKES NOT RETRACTED{red}", "CLEAR{cyan}", "F/CTL PITCH TRIM/FMS/CG DISAGREE{amber}",
            "T.O SPEEDS NOT INSERTED{amber}", "ELEC GEN 1A FAULT{amber}", "...{white}",
        }, A350DrawLayout.Rows(wd).Select(Show));
    }

    [Fact]
    public void Cells_of_one_row_read_left_to_right()
    {
        var rows = A350DrawLayout.Rows(A350DrawLayout.Region(Ewd("v2_ewd_to_memo").Texts, A350DrawLayout.CtrPermanentData)).Select(Show).ToList();
        // The flight time's colon is drawn 3 px under its digits, FLT 3 px under TAT: one visual line, read together.
        Assert.Equal("TAT{white} | +2{green} | dC{cyan} | FLT{white} | 00{green} | :{green} | 00{green} | GW{white} | 151900{green} | KG{cyan}", rows[0]);
        // UTC's first colon is drawn left of its hours (x 373, "03" at 377): read where it is drawn (A350SdPage joins the time).
        Assert.Equal(":{green} | 03{green} | :{green} | 53{green} | 56{green}", rows[2]);
        Assert.Equal("FOB{white} | 11900{green} | KG{cyan}", rows[^1]);
    }

    // A figure drawn as two texts a few pixels apart reads as one: 2.0.0's thrust limit ("98." and "7", 3 px), THR ("3." and "4",
    // 5 px) and N1 ("21." and "1", one place).
    [Fact]
    public void A_split_figure_reads_as_one_number()
    {
        var eng = A350DrawLayout.Rows(A350DrawLayout.Region(Ewd("v2_ewd_to_memo").Texts, A350DrawLayout.CtrEngineDisplay)).Select(Show).ToList();
        Assert.Contains("TOGA{cyan} | 98.7{green} | %{cyan} | PACKS{green}", eng);
        Assert.Contains("3.4{green} | 3.4{green}", eng);
        Assert.Contains("21.1{green} | %{cyan} | 21.1{green}", eng);
    }

    [Fact]
    public void The_engine_display_and_the_sd_are_cut_apart()
    {
        var texts = Ewd("v2_sd_wheel_apu").Texts;
        var eng = A350DrawLayout.Rows(A350DrawLayout.Region(texts, A350DrawLayout.CtrEngineDisplay)).Select(Show).ToList();
        Assert.Contains("THR XX{amber} | THR XX{amber}", eng);
        Assert.DoesNotContain(eng, r => r.Contains("WHEEL") || r.Contains("BRAKES"));
        var page = A350Ewd.Read(A350Fixtures.Capture("v2_sd_wheel_apu.json")).SystemDisplay.Select(Show).ToList();
        Assert.Contains(page, r => r.StartsWith("WHEEL{white}", StringComparison.Ordinal));
        Assert.DoesNotContain(page, r => r.Contains("THR XX") || r.Contains("GWCG") || r.Contains("FOB"));
    }

    [Fact]
    public void Blank_texts_are_dropped_and_text_is_trimmed()
    {
        var rows = A350DrawLayout.Rows(new[]
        {
            new DrawnText("  ", 10, 10, 10, 10, 1, null),
            new DrawnText(" PARK BRK ", 50, 11, 50, 11, 1, new A350Rgba(0, 1, 0, 1)),
        });
        Assert.Equal("PARK BRK{green}", Show(Assert.Single(rows)));
    }

    [Fact]
    public void A_row_is_spoken_with_its_colours_by_run()
    {
        var row = new List<DrawnCell>
        {
            new("PARK", "green", 0, 0), new("BRK", "green", 10, 0), new("ON", "amber", 20, 0),
        };
        Assert.Equal("PARK BRK, green; ON, amber", A350DrawLayout.Speak(row));
        Assert.Equal("SURV SYS 1+2 FAULT, amber", A350DrawLayout.Speak(new[] { new DrawnCell("SURV SYS 1+2 FAULT", "amber", 0, 0) }));
    }
}
