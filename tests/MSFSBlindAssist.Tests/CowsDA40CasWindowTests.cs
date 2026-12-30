using MSFSBlindAssist.Forms.DA40;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>Output Alt+E on the DA40: the CAS messages, then the engine, in one list. The form is never shown.</summary>
public class CowsDA40CasWindowTests
{
    private static readonly string[] Engine = { "Load 42 percent", "2100 R P M, green", "Oil pressure 4.1 bar, green" };

    private static string[] Rows(CowsDA40CasForm form) => form.List.Items.Cast<string>().ToArray();

    [Fact]
    public void TheMessagesComeFirstThenTheEngine()
    {
        IReadOnlyList<string> cas = new[] { "WARNING: OIL PRES LO", "Caution: L FUEL LOW" };
        using var form = new CowsDA40CasForm(() => cas, () => Engine);
        form.RefreshRows();
        Assert.Equal(new[] { "WARNING: OIL PRES LO", "Caution: L FUEL LOW", "", "Load 42 percent", "2100 R P M, green", "Oil pressure 4.1 bar, green" }, Rows(form));
        Assert.Equal(0, form.List.SelectedIndex);

        cas = new[] { "No CAS messages" };
        form.RefreshRows();
        Assert.Equal("No CAS messages", Rows(form)[0]);
        Assert.Equal(0, form.List.SelectedIndex);
    }

    [Fact]
    public void WithoutEngineReadingsItSaysSo()
        => Assert.Equal(new[] { "The PFD is off", "", "Engine readings not available yet" },
            CowsDA40CasForm.LinesOf(new[] { "The PFD is off" }, Array.Empty<string>()));

    /// <summary>The gauge the pilot is on changes its value in the tick a caution appears above it: they stay on that gauge.</summary>
    [Fact]
    public void ThePilotStaysOnTheirGaugeWhenAMessageComesAndGoes()
    {
        IReadOnlyList<string> cas = new[] { "No CAS messages" };
        string[] engine = Engine;
        using var form = new CowsDA40CasForm(() => cas, () => engine);
        form.RefreshRows();
        form.List.SelectedIndex = 4;     // oil pressure

        cas = new[] { "WARNING: OIL PRES LO", "Caution: L FUEL LOW" };
        engine = new[] { "Load 40 percent", "2090 R P M, green", "Oil pressure 0.8 bar, red" };
        form.RefreshRows();
        Assert.Equal("Oil pressure 0.8 bar, red", form.List.SelectedItem);

        cas = new[] { "No CAS messages" };
        engine = Engine;
        form.RefreshRows();
        Assert.Equal("Oil pressure 4.1 bar, green", form.List.SelectedItem);
    }

    [Fact]
    public void TheAcknowledgeButtonSaysWhatWaitsAndIsAfterTheList()
    {
        string waiting = "";
        int pressed = 0;
        using var form = new CowsDA40CasForm(() => new[] { "WARNING: OIL PRES" }, () => Engine, () => waiting, () => pressed++);
        form.RefreshRows();
        Assert.Equal("&Acknowledge, nothing new", form.AcknowledgeButton!.Text);

        waiting = "Warning";
        form.RefreshRows();
        Assert.Equal("&Acknowledge warning", form.AcknowledgeButton.Text);
        Assert.True(form.List.TabIndex < form.AcknowledgeButton.TabIndex);
    }

    [Theory]
    [InlineData("Softkey 12: Warning, lit", "Warning")]
    [InlineData("Softkey 12: Caution", "Caution")]
    [InlineData("Softkey 12: Alerts, lit", "")]     // at rest the key opens the Alerts window
    [InlineData("Softkey 12: blank", "")]
    [InlineData("Softkey 1: Warning", "")]
    [InlineData("Display power: off", "")]
    public void OnlyTheAlertsKeyAsksForAnAcknowledge(string row, string expected)
        => Assert.Equal(expected, MSFSBlindAssist.Aircraft.G1000.G1000CasWatcher.UnacknowledgedOf(new[] { "CAS messages: 1", row }));

    [Theory]
    [InlineData("Caution: L FUEL LOW", 1, 2)]     // a warning came in above the pilot's caution
    [InlineData("Caution: GONE", 2, 2)]           // their message cleared: still on the messages, never on the gauges
    public void ThePilotStaysOnTheMessages(string line, int selected, int expected)
        => Assert.Equal(expected, CowsDA40CasForm.PlaceAfter(selected, line, 3,
            new[] { "WARNING: OIL PRES LO", "Caution: PITOT HT OFF", "Caution: L FUEL LOW" }));
}
