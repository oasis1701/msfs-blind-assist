using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Forms.A350;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>Plan 28 task 4: the autopilot window has AP disconnect, the captain's sidestick takeover, as the A380's, the FBW
/// A320's and the Fenix's windows do.</summary>
public class A350AutopilotWindowTests
{
    [Fact]
    public void It_ends_with_ap_disconnect()
    {
        var last = A350AutopilotWindow.Buttons[^1];
        var takeover = new IniBuildsA350Definition().GetVariables()
            .Single(v => v.Value.DisplayName == "Captain sidestick takeover").Key;
        Assert.Equal(("AP disconnect", takeover), last);
    }

    [Fact]
    public void Every_row_it_presses_is_a_row_of_the_aircraft()
    {
        var rows = new IniBuildsA350Definition().GetVariables();
        foreach (var (name, row) in A350AutopilotWindow.Buttons)
            Assert.True(rows.ContainsKey(row), $"{name}: {row}");
    }
}
