using MSFSBlindAssist.Forms;

namespace MSFSBlindAssist.Tests;

/// <summary>"20 listed, 151 hidden (occupied by traffic)." stayed on the status line after Hide occupied stands was
/// unticked and all 171 stands were in the list (heard at OMDB, 2026-12-24).</summary>
public class TaxiAssistFormHiddenStandsTests
{
    private const string Hidden = "20 listed, 151 hidden (occupied by traffic).";

    [Theory]
    [InlineData(Hidden, Hidden, 171, "171 listed.", "171 listed.")]
    [InlineData("171 listed.", "171 listed.", 3, "3 listed.", "3 listed.")]   // the gate search narrows the list
    [InlineData("171 listed.", "171 listed.", 0, "", null)]                   // a runway, a pad or a place is chosen now
    [InlineData("Guidance stopped.", Hidden, 171, "Guidance stopped.", null)] // another message is not ours to change
    public void The_count_on_the_status_line_stands_only_while_it_is_true(
        string status, string count, int stands, string expected, string? next)
        => Assert.Equal((expected, next), TaxiAssistForm.StatusWithoutHiddenStands(status, count, stands));
}
