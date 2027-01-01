using System;
using MSFSBlindAssist.Aircraft.DA40;
using MSFSBlindAssist.Services;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The XLS's mixture and propeller levers speak where they come to rest, once, whoever moved them
/// (DA40X-13), and the readouts give every lever in whole percent.
/// </summary>
public class CowsDA40XlsLeverTests
{
    private const string Mixture = "DA40_XLS_MIXTURE_SET";
    private const string Prop = "DA40_XLS_PROP_SET";
    private static readonly DateTime T0 = new(2026, 12, 30, 12, 0, 0, DateTimeKind.Utc);
    private static readonly Func<string, bool> NothingMuted = _ => false;

    private static DateTime At(int ms) => T0.AddMilliseconds(ms);

    private static CowsDA40Definition Xls(double mixture = 100, double prop = 100)
    {
        var def = new CowsDA40Definition(DA40Variant.XLS);
        def.NoteLeverValue(Mixture, mixture, T0);
        def.NoteLeverValue(Prop, prop, T0);
        return def;
    }

    private static string Due(CowsDA40Definition def, int ms) => def.DueLeverCalls(At(ms), NothingMuted);

    [Fact]
    public void TheFirstValueIsNotNews()
        => Assert.Equal("", Due(Xls(mixture: 0, prop: 40), 10_000));

    [Fact]
    public void PulledToCutOffItSpeaksOnceAtTheStopAndNeverOnTheWay()
    {
        // The key held down: 3 percent a step, a slow repeat of 100 ms.
        var def = Xls();
        int ms = 0;
        for (double v = 97; v > 0; v -= 3)
        {
            def.NoteLeverValue(Mixture, v, At(ms += 100));
            Assert.Equal("", Due(def, ms + 99));
        }
        def.NoteLeverValue(Mixture, 0, At(ms += 100));
        Assert.Equal("", Due(def, ms + DA40LeverSettle.SettleMs - 1));
        Assert.Equal("Mixture idle cut-off", Due(def, ms + DA40LeverSettle.SettleMs));
        Assert.Equal("", Due(def, ms + 20_000));
    }

    [Fact]
    public void OneTapOfTheSmallestMixtureKeyIsAnsweredWithinAThirdOfASecond()
    {
        var def = Xls(mixture: 60);
        def.NoteLeverValue(Mixture, 59, At(1000));
        Assert.Equal("Mixture 59 percent", Due(def, 1333));
    }

    [Theory]
    // From the rich side the walk ends at speed; from the lean side it slows towards nothing.
    [InlineData(100, 62)]
    [InlineData(40, 62)]
    public void TheAircraftsOwnMixtureWalkIsSilentUntilItsFlagClears(double from, double to)
    {
        // Started with the simulator's key, so nothing of MSFSBA's speaks for it.
        var def = Xls(mixture: from);
        def.NoteLeverValue("DA40_XLS_MIXTURE_WALK", 1, At(0));
        double v = from;
        int ms = 0;
        while (Math.Abs(v - to) > 0.1)
        {
            v += (to - v) * 0.02 / 5;   // a frame of an approach with a five-second time constant
            def.NoteLeverValue(Mixture, v, At(ms += 20));
            Assert.Equal("", Due(def, ms + 19));
        }
        def.NoteLeverValue("DA40_XLS_MIXTURE_WALK", 0, At(ms));
        Assert.Equal("Mixture 62 percent", Due(def, ms + DA40LeverSettle.SettleMs));
        Assert.Equal("", Due(def, ms + 20_000));
    }

    [Fact]
    public void AWalkStuckAtAStopStillSaysWhereTheLeverIs()
    {
        // The engine stopped under it: the flag never clears, and the lever is dragged to cut-off.
        var def = Xls(mixture: 60);
        def.NoteLeverValue("DA40_XLS_MIXTURE_WALK", 1, At(0));
        def.NoteLeverValue(Mixture, 0, At(1000));
        Assert.Equal("Mixture idle cut-off", Due(def, 1000 + DA40LeverSettle.WalkSettleMs));
    }

    [Theory]
    [InlineData(Mixture)]
    [InlineData(Prop)]
    [InlineData("DA40_XLS_MIXTURE_WALK")]
    [InlineData("DA40_XLS_AUTO_LEVERS")]
    public void TheLeversAndWhatSilencesThemAreReadPerFrame(string key)
    {
        // One of them on the 1 Hz batch, and a tap waits a second or a script's move is spoken first.
        var v = new CowsDA40Definition(DA40Variant.XLS).GetVariables()[key];
        Assert.True(v.ExcludeFromBatch && v.HighFrequency && v.IsAnnounced);
        Assert.Equal(UpdateFrequency.Continuous, v.UpdateFrequency);
    }

    [Fact]
    public void BackWhereItWasSaysNothing()
    {
        var def = Xls();
        def.NoteLeverValue(Mixture, 70, At(1000));
        def.NoteLeverValue(Mixture, 100, At(2000));
        Assert.Equal("", Due(def, 10_000));
    }

    [Fact]
    public void AnAxisTremblingOnARoundingBoundaryStaysQuiet()
    {
        var def = Xls(mixture: 60.4);
        for (int s = 1; s < 20; s++)
        {
            def.NoteLeverValue(Mixture, s % 2 == 0 ? 60.4 : 60.6, At(2000 * s));
            Assert.Equal("", Due(def, 2000 * s + 1900));
        }
    }

    [Fact]
    public void BothLeversAtRestAreOneLine()
    {
        var def = Xls(mixture: 60, prop: 50);
        def.NoteLeverValue(Mixture, 100, At(1000));
        def.NoteLeverValue(Prop, 100, At(1000));
        Assert.Equal("Propeller 100 percent. Mixture full rich", Due(def, 3000));
    }

    [Fact]
    public void AMutedLeverIsSilentAndNotSaidLater()
    {
        var def = Xls();
        def.NoteLeverValue(Mixture, 0, At(1000));
        Assert.Equal("", def.DueLeverCalls(At(3000), key => key == Mixture));
        Assert.Equal("", Due(def, 4000));
    }

    // ---------- Never a second voice ----------

    [Fact]
    public void WhatMsfsbaSetIsNotSaidAgainWhenItArrives()
    {
        // The panel's write and every First Officer step go through the same write.
        var def = Xls();
        def.NoteLeverSetByUs(Mixture, 0, At(1000));
        def.NoteLeverValue(Mixture, 0, At(1100));
        Assert.Equal("", Due(def, 10_000));
    }

    [Fact]
    public void APrimeRichThenCutOffIsSilent()
    {
        var def = Xls(mixture: 0);
        def.NoteLeverSetByUs(Mixture, 100, At(0));
        def.NoteLeverValue(Mixture, 100, At(100));
        def.NoteLeverSetByUs(Mixture, 0, At(5500));
        // A rich sample still on its way when the cut-off was written, and the sim stutters.
        def.NoteLeverValue(Mixture, 100, At(5510));
        Assert.Equal("", Due(def, 6400));
        def.NoteLeverValue(Mixture, 0, At(6410));
        Assert.Equal("", Due(def, 20_000));
    }

    [Fact]
    public void AMoveOfThePilotsAfterASetStillSpeaks()
    {
        var def = Xls();
        def.NoteLeverSetByUs(Mixture, 60, At(0));
        def.NoteLeverValue(Mixture, 60, At(500));
        def.NoteLeverValue(Mixture, 57, At(1500));
        Assert.Equal("Mixture 57 percent", Due(def, 1500 + DA40LeverSettle.SettleMs));
    }

    [Fact]
    public void ALeverThatNeverGotThereSaysWhereItIsAfterTheWait()
    {
        var def = Xls();
        def.NoteLeverSetByUs(Mixture, 60, At(0));
        def.NoteLeverValue(Mixture, 57, At(500));
        Assert.Equal("", Due(def, DA40LeverSettle.OwnWriteGraceMs - 1));
        Assert.Equal("Mixture 57 percent", Due(def, DA40LeverSettle.OwnWriteGraceMs));
    }

    [Fact]
    public void TheAutoStartSpeaksForTheLeversUntilItsLastMoveHasLanded()
    {
        var def = Xls();
        // The script zeroes the mixture in its first step, delivered a frame before its flag.
        def.NoteLeverValue(Mixture, 0, At(0));
        def.NoteLeverValue("DA40_XLS_AUTO_LEVERS", 0.01, At(20));
        Assert.Equal("", Due(def, 5000));

        def.NoteLeverValue("DA40_XLS_AUTO_LEVERS", 0, At(20_000));
        def.NoteLeverValue(Mixture, 90, At(20_100));
        Assert.Equal("", Due(def, 28_000));

        // Over: the pilot's own move is news again.
        def.NoteLeverValue(Mixture, 70, At(29_000));
        Assert.Equal("Mixture 70 percent", Due(def, 29_000 + DA40LeverSettle.SettleMs));
    }

    [Fact]
    public void AFlightLoadIsRecordedAndNotSpoken()
    {
        var def = Xls();
        def.OnSimContextReset();
        def.NoteLeverValue(Mixture, 0, At(1000));
        Assert.Equal("", Due(def, 10_000));
    }

    // ---------- Words, rows and Ctrl+M ----------

    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void TheWordsAreWholePercentInAnyCulture(string culture)
    {
        string said = TestCulture.Run(culture, () => string.Join("|",
            CowsDA40Definition.MixtureWords(-0.2), CowsDA40Definition.MixtureWords(0.4), CowsDA40Definition.MixtureWords(59.7),
            CowsDA40Definition.MixtureWords(99.6), CowsDA40Definition.PropellerWords(20.7), CowsDA40Definition.PropellerWords(100)));
        Assert.Equal("Mixture idle cut-off|Mixture idle cut-off|Mixture 60 percent|Mixture full rich|Propeller 21 percent|Propeller 100 percent", said);
    }

    [Theory]
    [InlineData(DA40Variant.XLS, "DA40_XLS_THROTTLE_SET")]
    [InlineData(DA40Variant.XLS, Mixture)]
    [InlineData(DA40Variant.XLS, "DA40_XLS_THROTTLE_POS")]
    [InlineData(DA40Variant.XLS, "DA40_XLS_PROP_POS")]
    [InlineData(DA40Variant.XLS, "DA40_XLS_MIXTURE_POS")]
    [InlineData(DA40Variant.NG, "DA40_POWER_LEVER_SET")]
    public void AReadoutGivesALeverInWholePercent(DA40Variant variant, string key)
    {
        var def = new CowsDA40Definition(variant);
        Assert.Equal("21 percent", TestCulture.Run("de-DE",
            () => def.TryGetDisplayOverride(key, 20.7, out string text) ? text : "no text"));
    }

    [Fact]
    public void TheLeversAreOnTheStatusOfTheirPanels()
    {
        var def = new CowsDA40Definition(DA40Variant.XLS);
        var display = def.GetPanelDisplayVariables();
        foreach (string key in new[] { "DA40_XLS_THROTTLE_POS", "DA40_XLS_PROP_POS", "DA40_XLS_MIXTURE_POS" })
        {
            Assert.Contains(key, display["Power and Levers"]);
            // The control's own key holds the live value (VAR-7).
            Assert.Equal(UpdateFrequency.OnRequest, def.GetVariables()[key].UpdateFrequency);
        }
        Assert.Contains("DA40_XLS_PROP_POS", display["Mixture and Propeller"]);
        Assert.Contains("DA40_XLS_MIXTURE_POS", display["Mixture and Propeller"]);
        // And the edit boxes stay.
        Assert.Contains(Mixture, def.GetPanelControls()["Power and Levers"]);
    }

    [Fact]
    public void TheMixtureAndPropellerCanBeMutedAndTheThrottleHasNothingToMute()
    {
        var rows = MonitorRowBuilder.Build(new CowsDA40Definition(DA40Variant.XLS).GetVariables());
        Assert.Contains(rows, r => r.Key == Mixture && r.Label == "Mixture");
        Assert.Contains(rows, r => r.Key == Prop && r.Label == "Propeller");
        Assert.DoesNotContain(rows, r => r.Key == "DA40_XLS_THROTTLE_SET");
    }
}
