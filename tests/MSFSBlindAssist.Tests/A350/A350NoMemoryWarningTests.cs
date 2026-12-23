using System.Globalization;
using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.Forms.A350;
using Xunit;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>
/// The spoken low memory warning is gone (the owner, 2026-12-19: "The new announcements about low memory are honestly irritating
/// [...] I'd like that gone"). It was the app's own, not the aircraft's: "Memory low: N gigabytes left. The sim may close soon",
/// said when Windows' free commit fell under 10 and under 5 GB. On his PC that happened with more than 24 GB of RAM free
/// (a350_display.log, 2026-12-19 19:05: 1.8 GB of commit free, 24.1 GB of RAM free), Windows managing the page file and growing it
/// when commit runs short, so the warning alarmed without cause. The minute's log line keeps the machine's memory figures
/// (<see cref="A350MachineMemory"/>, A350ReaderStatsTests), so the sim's growth can still be read from a log.
/// </summary>
public class A350NoMemoryWarningTests
{
    private static string Read(params string[] path) =>
        File.ReadAllText(Path.Combine(new[] { ClaudeContextBudgetTests.RepoRoot() }.Concat(path).ToArray()));

    [Fact]
    public void The_app_holds_no_memory_warning()
    {
        Assert.Null(typeof(A350ReaderStats).Assembly.GetType("MSFSBlindAssist.Aircraft.A350.Display.A350MemoryWarning"));
    }

    [Fact]
    public void Ctrl_M_lists_no_row_for_it()
    {
        var rows = A350MonitorManagerForm.BuildRows(new IniBuildsA350Definition().GetVariables());
        Assert.DoesNotContain(rows, r => r.Key == "A350_MEMORY_LOW" || r.Label.Equals("Low memory warning", StringComparison.OrdinalIgnoreCase));
    }

    // Nothing the reader's worker says is about memory: the service's source holds no such sentence and no such call.
    [Fact]
    public void The_display_service_says_nothing_about_memory()
    {
        string service = Read("MSFSBlindAssist", "Aircraft", "A350", "Display", "A350DisplayService.cs");
        Assert.DoesNotContain("MemoryWarning", service);
        Assert.DoesNotContain("Memory low", service);
        Assert.Contains("A350MachineMemory.Read()", service);   // the log line's figures stay
    }

    [Theory]
    [InlineData("guide", "airbus-aircraft.md")]
    [InlineData("MSFSBlindAssist", "HotkeyGuides", "iniBuilds_A350_Hotkeys.txt")]
    public void No_guide_still_tells_of_it(params string[] path)
    {
        string text = Read(path);
        Assert.DoesNotContain("Memory low", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("low memory", text, StringComparison.OrdinalIgnoreCase);
    }

    // The figures the log keeps, written the same on a comma-decimal PC.
    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void The_logs_memory_figures_read_the_same_in_any_culture(string culture)
    {
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            var memory = new A350MachineMemory(SimCommit: 37L << 30, FreeCommit: (9L << 30) / 5, FreePhysical: 24L << 30, OwnCommit: 1L << 30);
            Assert.Equal("sim commit 37.0 GB, free commit 1.8 GB, free physical 24.0 GB, MSFSBA 1.0 GB", memory.Line);
        }
        finally { CultureInfo.CurrentCulture = saved; }
    }
}
