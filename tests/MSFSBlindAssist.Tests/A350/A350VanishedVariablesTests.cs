using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Aircraft.A350;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>2.0.0 dropped 33 variables the 1.2.8 aircraft had (Fixtures/variables-gone-in-2.0.0.txt): the app
/// registers none of them, and the speed brake lever is the app's own lever.</summary>
public class A350VanishedVariablesTests
{
    /// <summary>Still registered, each with the reason it is allowed. None since plan v2-06 Task 5 took the alpha speeds off the PFD:
    /// a gone variable registered again fails <see cref="No_registered_variable_is_on_the_gone_list"/>.</summary>
    private static readonly Dictionary<string, string> Exempt = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The list's names (the first line is a header sentence).</summary>
    internal static List<string> Gone()
    {
        string path = Path.Combine(ClaudeContextBudgetTests.RepoRoot(), "tests", "MSFSBlindAssist.Tests", "A350", "Fixtures", "variables-gone-in-2.0.0.txt");
        return File.ReadAllLines(path).Skip(1).Where(l => l.Length > 0).ToList();
    }

    [Fact]
    public void The_gone_list_is_read()
    {
        Assert.Equal(33, Gone().Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void No_registered_variable_is_on_the_gone_list()
    {
        var gone = new HashSet<string>(Gone(), StringComparer.OrdinalIgnoreCase);
        var def = new IniBuildsA350Definition();
        var found = def.GetVariables().Where(v => gone.Contains(v.Value.Name) && !Exempt.ContainsKey(v.Value.Name))
            .Select(v => $"{v.Key} ({v.Value.Name})").OrderBy(s => s, StringComparer.Ordinal).ToList();
        Assert.True(found.Count == 0, "registered, but gone in 2.0.0: " + string.Join(", ", found));
    }

    [Fact]
    public void An_exemption_no_variable_needs_any_more_fails()
    {
        var registered = new HashSet<string>(new IniBuildsA350Definition().GetVariables().Values.Select(v => v.Name), StringComparer.OrdinalIgnoreCase);
        var stale = Exempt.Where(e => !registered.Contains(e.Key)).Select(e => e.Key).OrderBy(s => s, StringComparer.Ordinal).ToList();
        Assert.True(stale.Count == 0, "no longer registered, delete its exemption from Exempt: " + string.Join(", ", stale));
    }

    [Fact]
    public void The_speed_brake_lever_needs_no_map_control()
    {
        var map = A350ControlMap.Load();
        Assert.DoesNotContain(map.Controls, c => c.Id.Contains("SPD_BRK", StringComparison.OrdinalIgnoreCase));
        var row = A350PanelLayout.Place(map).RowsByPanel["Speed Brake"].Single(r => r.Key == "A350_FCTL_SPD_BRK_LEVER");
        Assert.Equal(("Speed brake", A350RowAction.Set), (row.Name, row.Action));
        Assert.Equal("L:INI_SPOILERS_HANDLE_POSITION", row.Control!.StateVar);
        // The ground spoilers' arming sits beside it, in the same panel.
        Assert.Contains(A350PanelLayout.Place(map).RowsByPanel["Speed Brake"], r => r.Key == "A350_SPOILERS_ARM");
    }
}
