using System;
using System.IO;
using System.Linq;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// ⚠️ A hotkey action existing app-wide says nothing about whether this aircraft handles it: an
/// action the definition has no case for does nothing when pressed. Input mode's Ctrl+A/S/H/V/P
/// and Ctrl+B are how a pilot sets the GFC 700 and the altimeter from the keyboard.
///
/// This scans the definition's own source for each action name, because the enum lists every
/// action whether or not the DA40 answers it.
/// </summary>
public class CowsDA40AutopilotHotkeyTests
{
    private static string DefinitionSource()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "MSFSBlindAssist.sln")))
            dir = dir.Parent;
        Assert.True(dir != null, "Could not locate the repository root.");

        string folder = Path.Combine(dir!.FullName, "MSFSBlindAssist", "Aircraft", "DA40");
        Assert.True(Directory.Exists(folder), $"DA40 source folder not found at {folder}");

        return string.Join("\n", Directory.EnumerateFiles(folder, "CowsDA40Definition*.cs")
                                          .OrderBy(f => f, StringComparer.Ordinal)
                                          .Select(File.ReadAllText));
    }

    /// <summary>
    /// The same source with line comments removed.
    ///
    /// ⚠️ Needed because the comments that explain why AP_ALT_VAR_SET_ENGLISH is not used quote
    /// it exactly as it was measured.
    /// </summary>
    private static string DefinitionCode()
        => string.Join("\n", DefinitionSource()
            .Split('\n')
            .Where(line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal)));

    [Theory]
    [InlineData("FCUSetAltitude")]
    [InlineData("FCUSetSpeed")]
    [InlineData("FCUSetHeading")]
    [InlineData("FCUSetVS")]
    [InlineData("FCUSetAutopilot")]
    [InlineData("FCUSetBaro")]
    public void TheDefinitionHandlesTheAction(string action)
    {
        Assert.Contains("HotkeyAction." + action, DefinitionSource());
    }

    [Fact]
    public void TheAltitudeSetterDoesNotUseTheIncrementEvent()
    {
        // ⚠️ Never set an altitude with AP_ALT_VAR_SET_ENGLISH: here it is an increment and
        // ignores its parameter. Measured live with the preselect at 0,
        // "5000 (>K:AP_ALT_VAR_SET_ENGLISH)" leaves it reading 100, one step of the G1000 knob.
        // Writing the SimVar reads back exactly ("3000 (>A:AUTOPILOT ALTITUDE LOCK VAR, feet)"
        // -> 3000).
        string code = DefinitionCode();
        Assert.DoesNotContain("(>K:AP_ALT_VAR_SET_ENGLISH)", code);
        Assert.Contains("(>A:AUTOPILOT ALTITUDE LOCK VAR, feet)", code);
    }

    [Fact]
    public void TheOtherFourSettersKeepTheirEventsBecauseThoseWereMeasuredToWork()
    {
        // ⚠️ Never "harmonise" these onto the A: form the altitude needs. All four were measured
        // to land exactly on the value asked for: VS 700, speed 90, heading 123, course 45.
        string code = DefinitionCode();
        Assert.Contains("AP_VS_VAR_SET_ENGLISH", code);
        Assert.Contains("AP_SPD_VAR_SET", code);
        Assert.Contains("HEADING_BUG_SET", code);
        Assert.Contains("VOR1_SET", code);
    }

    [Fact]
    public void EveryModeButtonInTheDialogsNamesAVariableTheAircraftDefines()
    {
        // A toggle bound to a key that does not exist reads "Off" forever and does nothing
        // when pressed - silent, and indistinguishable from a mode the aeroplane refused.
        var def = new MSFSBlindAssist.Aircraft.DA40.CowsDA40Definition(
            MSFSBlindAssist.Aircraft.DA40.DA40Variant.NG);
        var vars = def.GetVariables();

        foreach (string key in new[]
        {
            "DA40_AP_MASTER", "DA40_AP_FD", "DA40_AP_HDG", "DA40_AP_NAV", "DA40_AP_APR",
            "DA40_AP_BC", "DA40_AP_ALT", "DA40_AP_VNV", "DA40_AP_VS", "DA40_AP_FLC",
            "DA40_AP_ALT_SET", "DA40_AP_IAS_SET", "DA40_AP_HDG_SET", "DA40_AP_VS_SET"
        })
            Assert.True(vars.ContainsKey(key), $"{key} is used by an autopilot dialog but not defined");
    }

    [Fact]
    public void TheAutopilotWindowHasTheVnvKeyAfterAltitude()
    {
        string code = DefinitionCode();
        int alt = code.IndexOf("ModeToggle(\"Hold current a&ltitude\"", StringComparison.Ordinal);
        Assert.True(alt >= 0, "Ctrl+P should list altitude");
        int vnv = code.IndexOf("ModeToggle(\"V&ertical navigation (VNV)\", VnvKey", alt, StringComparison.Ordinal);
        Assert.True(vnv > alt, "Ctrl+P should list VNV after altitude");
        Assert.True(code.IndexOf("ModeToggle(\"&Vertical speed mode\"", vnv, StringComparison.Ordinal) > vnv,
            "Ctrl+P should list VNV before vertical speed");
    }

    /// <summary>VNV arms only with the selected altitude below the aircraft, so its button is where that altitude is set, as VNAV
    /// is on the PMDG 737, iFly 737 and HS787.</summary>
    [Fact]
    public void TheSelectedAltitudeWindowHasTheVnvKey()
    {
        string code = DefinitionCode();
        int start = code.IndexOf("title = \"Selected Altitude\"", StringComparison.Ordinal);
        Assert.True(start >= 0);
        int end = code.IndexOf("break;", start, StringComparison.Ordinal);
        Assert.Contains("VnvKey", code[start..end]);
    }
}
