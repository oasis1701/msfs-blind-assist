using MSFSBlindAssist.Aircraft.Citation680;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// [DA40S-6]: HelpText reaches the pilot on buttons only. A typed field says the default "Type a value and press
/// Enter to set", as on every aircraft; its units and range, and every other row's facts, live in its name or the
/// hotkey guide's PANEL NOTES.
/// </summary>
public class C680PanelHelpTests
{
    private static readonly Dictionary<string, SimVarDefinition> Vars = new SkywardC680Definition().GetVariables();

    private static List<KeyValuePair<string, SimVarDefinition>> TypedFields()
        => Vars.Where(kv => kv.Key.Contains("_SET") && kv.Value.UpdateFrequency == UpdateFrequency.Never).ToList();

    [Fact]
    public void OnlyButtonsCarryHelpText()
        => Assert.Empty(Vars.Where(kv => kv.Value.HelpText != null && !kv.Value.RenderAsButton).Select(kv => kv.Key));

    [Fact]
    public void NoTypedFieldSetsEntryHelpText()
    {
        var typed = TypedFields();
        Assert.NotEmpty(typed);
        Assert.Empty(typed.Where(kv => kv.Value.EntryHelpText != null).Select(kv => kv.Key));
    }

    /// <summary>Generated from the definition: each typed field's name (without "Set ") is in the guide's PANEL NOTES.</summary>
    [Fact]
    public void EveryTypedFieldHasItsRangeInThePanelNotes()
    {
        string guide = File.ReadAllText(Path.Combine(Bbs757SeamsTests.RepoRoot(), "MSFSBlindAssist", "HotkeyGuides", "Skyward_C680_Hotkeys.txt"));
        int start = guide.IndexOf("PANEL NOTES", StringComparison.Ordinal);
        Assert.True(start >= 0, "the guide has no PANEL NOTES section");
        string notes = guide[start..];
        var missing = TypedFields().Select(kv => kv.Value.DisplayName["Set ".Length..])
            .Where(name => !notes.Contains(name, StringComparison.Ordinal)).ToList();
        Assert.True(missing.Count == 0, "typed fields missing from PANEL NOTES: " + string.Join(", ", missing));
    }
}
