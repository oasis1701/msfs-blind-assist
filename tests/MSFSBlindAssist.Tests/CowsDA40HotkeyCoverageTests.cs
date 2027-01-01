using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// Which hotkey actions the DA40 answers itself, and that no two of them share one answer.
///
/// ⚠️ Two labels on one case are a wasted key (DA40A-18): with ReadFuelQuantity and ReadFuelInfo
/// sharing one, F and Shift+F would say the same sentence. Nothing in the compiler minds that — a
/// shared case is legal C# — and nothing in the cockpit shows it either until a pilot presses
/// both and notices.
///
/// The guide is checked against the code for the same reason: airliner wording such as "Read Fuel
/// On Board (pounds)" is wrong on an aeroplane that answers in gallons and litres.
/// </summary>
public class CowsDA40HotkeyCoverageTests
{
    private static string Source(string name)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "MSFSBlindAssist.sln")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        string path = Path.Combine(dir!.FullName, name);
        Assert.True(File.Exists(path), "Not found: " + path);
        return File.ReadAllText(path);
    }

    private static string Hotkeys() =>
        Source(Path.Combine("MSFSBlindAssist", "Aircraft", "DA40", "CowsDA40Definition.Hotkeys.cs"));

    private static string Guide() =>
        Source(Path.Combine("MSFSBlindAssist", "HotkeyGuides", "COWS_DA40_Hotkeys.txt"));

    [Fact]
    public void NoTwoHotkeyActionsShareOneAnswer()
    {
        // A case label followed immediately by another case label is two keys with one answer.
        var doubled = Regex.Matches(Hotkeys(),
                @"case HotkeyAction\.(\w+):\s*\r?\n\s*case HotkeyAction\.(\w+):")
            .Select(m => m.Groups[1].Value + " + " + m.Groups[2].Value)
            .ToList();

        Assert.True(doubled.Count == 0,
            "These hotkey actions share a single answer, so one of each pair is a wasted " +
            "key: " + string.Join(", ", doubled));
    }

    [Theory]
    [InlineData("ReadFuelQuantity")]
    [InlineData("ReadFuelInfo")]
    [InlineData("ReadDisplayUpperECAM")]
    [InlineData("ReadDisplayISIS")]
    [InlineData("ReadEngineRpm")]
    [InlineData("ReadEnginePower")]
    [InlineData("ReadEngineTemps")]
    public void TheDA40AnswersThisKeyItself(string action)
    {
        // The base definition implements none of these (DA40A-16) — it does a variable-map lookup
        // and nothing else — so an action the DA40 does not name here simply does nothing.
        Assert.Contains("case HotkeyAction." + action + ":", Hotkeys(), StringComparison.Ordinal);
    }

    /// <summary>Alt+S finds the Engine page by the name the agent's page list gives it, on both airframes.</summary>
    [Fact]
    public void TheAgentNamesThePageAltSOpens()
        => Assert.Contains("name: \"" + MSFSBlindAssist.Aircraft.DA40.CowsDA40Definition.MfdPageFor(
                MSFSBlindAssist.Hotkeys.HotkeyAction.ReadDisplayLowerECAM) + "\", key: engineKey",
            Source(Path.Combine("MSFSBlindAssist", "Resources", "coherent-da40-g1000-agent.js")), StringComparison.Ordinal);

    [Fact]
    public void TheFuelKeysAnswerDifferentQuestions()
    {
        string src = Hotkeys();

        // Quantity answers the tanks; the second key answers how long that lasts.
        Assert.Contains("endurance", src, StringComparison.Ordinal);
        Assert.Contains("Tank difference", src, StringComparison.Ordinal);
    }

    [Fact]
    public void TheGuideDoesNotAdvertiseAirlinerFuelUnits()
    {
        // The DA40 is fuelled by volume. "Fuel On Board (pounds)" is airliner wording.
        string guide = Guide();
        Assert.DoesNotContain("Read Fuel On Board (pounds)", guide, StringComparison.Ordinal);
        Assert.DoesNotContain("Read Fuel On Board (kilograms)", guide, StringComparison.Ordinal);
    }

    [Fact]
    public void TheGuideDocumentsEveryDisplayKeyTheAircraftAnswers()
    {
        string guide = Guide();

        // Alt+E, Alt+S and Alt+I do another job here than on an Airbus (DA40A-19); a key that exists
        // and is not in the guide is a key nobody will ever press.
        Assert.Contains("  Alt+E      CAS messages and engine window", guide, StringComparison.Ordinal);
        Assert.Contains("  Alt+S      Open the G1000 MFD window on its Engine page", guide, StringComparison.Ordinal);
        Assert.Contains("Alt+I", guide, StringComparison.Ordinal);
        Assert.Contains("Alt+M", guide, StringComparison.Ordinal);
    }

    [Fact]
    public void TheGuideDocumentsTheVSpeedKeysAndHowToSetTakeOffTrim()
    {
        // ⚠️ The guide must name every V-speed key. They carry Airbus names and DA40 numbers, so a
        // pilot reading an airliner guide would never guess that Shift+5 is rotate speed.
        string guide = Guide();

        foreach (string key in new[] { "Shift+1", "Shift+2", "Shift+3", "Shift+4", "Shift+5", "Shift+6" })
        {
            Assert.Contains(key, guide, StringComparison.Ordinal);
        }

        // And what trim to set for take-off. The hotkey list holds keys only, so that answer
        // lives in the user guide's DA40 chapter.
        string chapter = Source(Path.Combine("guide", "diamond-da40.md"));
        Assert.Contains("Centre Trim", chapter, StringComparison.Ordinal);
        Assert.Contains("no number to calculate", chapter, StringComparison.Ordinal);
    }

    [Fact]
    public void TheGuideHasAnInputModeSection()
    {
        // The Hotkey List window files every category after an "INPUT MODE" line under Input;
        // without one, its Input filter shows nothing and the autopilot keys read as output.
        Assert.Contains("\nINPUT MODE", Guide(), StringComparison.Ordinal);
    }

    [Fact]
    public void TheGuideDocumentsTheGeneralAviationEngineKeys()
    {
        // A key that exists and is not in the guide is a key nobody will ever press. These
        // three are registered globally, so an undocumented one is also a letter silently
        // taken away from every other aircraft.
        string guide = Guide();

        Assert.Contains("Shift+P    Engine temperatures", guide, StringComparison.Ordinal);
        Assert.Contains("\nEngine:", guide, StringComparison.Ordinal);
    }
}
