using MSFSBlindAssist.Aircraft;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>Plan 26 Task 7: the A350's windows list (input Ctrl+Shift+F), as the Fenix's, which lists its display windows with its
/// other windows: every A350 window, the displays first, each naming the key that opens it too.</summary>
public class A350WindowsListTests
{
    private static IReadOnlyList<Forms.A350.A350WindowEntry> Entries()
    {
        var def = new IniBuildsA350Definition();
        var sim = new SimConnect.SimConnectManager(IntPtr.Zero);
        def.Attach(sim);
        // The entries are only built here: none is opened, so no form or hotkey manager is needed.
        return def.WindowEntries(sim, new SpeechCapture(), null!, null!);
    }

    [Fact]
    public void It_lists_every_window_the_displays_first()
    {
        Assert.Equal(new[] { "PFD", "ND", "E/WD", "SD", "ISIS", "SND", "MFD", "RMP", "Mailbox", "FAP", "Printer",
                "EFB", "EFB (First Officer)", "OIS", "OIS (First Officer)" },
            Entries().Select(e => e.Name));
    }

    // Plan v2-08 Task 9: the EFB tablet (2.0.0) and the OIS, each side's, after the Printer, each once.
    [Fact]
    public void The_windows_list_holds_EFB_and_OIS_for_both_sides()
    {
        var names = Entries().Select(e => e.Name).ToList();
        int printer = names.IndexOf("Printer");
        Assert.Equal(new[] { "EFB", "EFB (First Officer)", "OIS", "OIS (First Officer)" }, names.Skip(printer + 1).Take(4));
        foreach (var name in new[] { "EFB", "EFB (First Officer)", "OIS", "OIS (First Officer)" })
            Assert.Single(names, n => n == name);
        // Each opens its own window through MainForm's (the entries' code), the side by name.
        string source = File.ReadAllText(Path.Combine(ClaudeContextBudgetTests.RepoRoot(), "MSFSBlindAssist", "Aircraft",
            "IniBuildsA350Definition.DisplayWindows.cs"));
        Assert.Contains("(parentForm as MainForm)?.ShowA350EfbDialog(firstOfficer: false)", source);
        Assert.Contains("(parentForm as MainForm)?.ShowA350EfbDialog(firstOfficer: true)", source);
        Assert.Contains("(parentForm as MainForm)?.ShowA350OisDialog(firstOfficer: false)", source);
        Assert.Contains("(parentForm as MainForm)?.ShowA350OisDialog(firstOfficer: true)", source);
    }

    [Theory]
    [InlineData("PFD", "Alt+P")]
    [InlineData("ND", "Alt+N")]
    [InlineData("E/WD", "Alt+E")]
    [InlineData("SD", "Alt+S")]
    [InlineData("ISIS", "Alt+I")]
    [InlineData("SND", "Alt+Shift+N")]
    [InlineData("MFD", "Shift+M")]
    [InlineData("RMP", "Ctrl+Shift+R")]
    [InlineData("Mailbox", "Ctrl+Shift+D")]
    [InlineData("EFB", "Shift+T")]
    [InlineData("EFB (First Officer)", "Ctrl+Shift+T")]
    [InlineData("OIS", "Alt+T")]
    [InlineData("OIS (First Officer)", "Alt+Shift+T")]
    public void Each_names_the_key_that_opens_it_too(string name, string key) =>
        Assert.Contains(key, Entries().Single(e => e.Name == name).Description);

    // The OIS entry says what the 2.0.0 OIS holds (its ground and maintenance pages moved to the tablet).
    [Fact]
    public void The_captains_OIS_entry_names_the_pages_the_2_0_0_OIS_holds_and_not_the_tablets()
    {
        string source = File.ReadAllText(Path.Combine(ClaudeContextBudgetTests.RepoRoot(), "MSFSBlindAssist", "Aircraft",
            "IniBuildsA350Definition.DisplayWindows.cs"));
        Assert.Contains("The captain's OIS: the flight operations menu, T.O Perf, LDG Perf, Loadsheet, Terml Chart, Enroute, Flt Folder and Flt Ops Sts. Also input Alt+T.", source);
        Assert.DoesNotContain("ground and maintenance", source);
    }

    // Final review 8: the hotkey reference's A350 input keys still said Ctrl+Shift+F listed only the FAP, the mailbox and the printer.
    [Fact]
    public void The_hotkey_reference_says_the_list_holds_every_window()
    {
        string all = File.ReadAllText(Path.Combine(ClaudeContextBudgetTests.RepoRoot(), "guide", "hotkey-reference.md"));
        int at = all.IndexOf("{#hk-a350-input}", StringComparison.Ordinal);
        string block = all[at..all.IndexOf("\n### ", at, StringComparison.Ordinal)];
        Assert.DoesNotContain("FAP, Mailbox, Printer.", block);
        Assert.Contains("SND", block);
    }
}
