using MSFSBlindAssist.Aircraft.A350;
using Xunit;

namespace MSFSBlindAssist.Tests.A350;

public class A350PrintoutTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  \n \n")]
    public void No_paper_is_said(string? raw) => Assert.Equal(A350Printout.Empty, A350Printout.Text(raw));

    [Fact]
    public void Lines_keep_their_columns_and_end_as_a_text_box_wants()
    {
        Assert.Equal("FM ATC FLIGHT PLAN\r\n    DATE: 30   \tOCT\r\n\r\nEND",
            A350Printout.Text("\nFM ATC FLIGHT PLAN  \n    DATE: 30   \tOCT\r\n\nEND\n\n"));
    }

    [Fact]
    public void A_lone_carriage_return_breaks_a_line()
    {
        Assert.Equal("A\r\nB", A350Printout.Text("A\rB"));
    }

    // The D-ATIS report starts with spaces (2.0.0, 2026-12-26): its whole first line was said, date and all.
    [Theory]
    [InlineData("FM ATC FLIGHT PLAN INITIALIZATION DATA      DATE : 26 DEC 26\nUAE841", "FM ATC FLIGHT PLAN INITIALIZATION DATA")]
    [InlineData("\n   D-ATIS METAR REPORT                      DATE : 26 DEC 26\nOTHH", "D-ATIS METAR REPORT")]
    [InlineData("LOADSHEET\nFINAL", "LOADSHEET")]
    public void The_title_ends_at_the_gap_before_the_date(string raw, string title) => Assert.Equal(title, A350Printout.Title(raw));
}
