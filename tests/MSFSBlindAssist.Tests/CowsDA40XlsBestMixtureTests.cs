using System;
using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Aircraft.DA40;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// Set Best Mixture walks the lever for seconds, and the mixture is a silent number. A sighted
/// pilot watches the lever stop; the read-back is that, said once when the lever has settled
/// (DA40X-10).
/// </summary>
public class CowsDA40XlsBestMixtureTests
{
    private static readonly DateTime T0 = new(2026, 10, 19, 14, 34, 0, DateTimeKind.Utc);

    [Fact]
    public void TheWalkIsSpokenOnceWhereItStops()
    {
        var s = new CowsDA40Definition.BestMixtureSettle(T0, 100);
        Assert.Null(s.Step(96, T0.AddSeconds(1)));
        Assert.Null(s.Step(80, T0.AddSeconds(2)));
        Assert.Null(s.Step(62, T0.AddSeconds(3)));
        Assert.Null(s.Step(62, T0.AddSeconds(4)));
        Assert.Equal(62, s.Step(62, T0.AddSeconds(3).AddMilliseconds(CowsDA40Definition.BestMixtureSettle.SettleMs)));
        Assert.True(s.Done);
        Assert.Null(s.Step(62, T0.AddSeconds(9)));
    }

    [Fact]
    public void ALeverThatNeverMovesIsStillAnswered()
    {
        // Already at best (or the automixture snap landed before the first sample).
        var s = new CowsDA40Definition.BestMixtureSettle(T0, 72);
        Assert.Null(s.Step(72, T0.AddSeconds(1)));
        Assert.Equal(72, s.Step(72, T0.AddMilliseconds(CowsDA40Definition.BestMixtureSettle.SettleMs)));
    }

    [Fact]
    public void AWalkThatNeverSettlesIsAnsweredAtTheTimeout()
    {
        var s = new CowsDA40Definition.BestMixtureSettle(T0, 100);
        double v = 100;
        for (int ms = 500; ms < CowsDA40Definition.BestMixtureSettle.TimeoutMs; ms += 500)
            Assert.Null(s.Step(v -= 1, T0.AddMilliseconds(ms)));
        Assert.Equal(v - 1, s.Step(v - 1, T0.AddMilliseconds(CowsDA40Definition.BestMixtureSettle.TimeoutMs)));
    }

    // ---------- The walk ends with the engine, and when MSFSBA sets the mixture itself ----------

    private static readonly SimConnectManager Sim = new(IntPtr.Zero);

    private static void Set(CowsDA40Definition def, string key, double value, ScreenReaderAnnouncer quiet)
        => def.HandleUIVariableSet(key, value, def.GetVariables()[key], Sim, quiet);

    /// <summary>An XLS running at 2200 RPM with Set Best Mixture just pressed.</summary>
    private static CowsDA40Definition Walking(ScreenReaderAnnouncer quiet)
    {
        var def = new CowsDA40Definition(DA40Variant.XLS);
        def.ProcessSimVarUpdate("DA40_XLS_COMBUSTION", 1, quiet);
        def.ProcessSimVarUpdate("DA40_XLS_RPM", 2200, quiet);
        Set(def, "DA40_XLS_BEST_MIXTURE", 1, quiet);
        Assert.Equal((true, true), def.BestMixtureState);
        return def;
    }

    [Theory]
    [InlineData("DA40_XLS_RPM", 390.0)]
    // In flight the propeller keeps turning a dead engine.
    [InlineData("DA40_XLS_COMBUSTION", 0.0)]
    public void TheEngineStoppingEndsTheWatchAndTheWalk(string key, double value)
    {
        using var quiet = new ScreenReaderAnnouncer(IntPtr.Zero) { Suppressed = true };
        var def = Walking(quiet);
        def.ProcessSimVarUpdate(key, value, quiet);
        Assert.Equal((false, false), def.BestMixtureState);
        def.StopBackgroundWork();
    }

    [Fact]
    public void ARunningEngineLeavesTheWalkAlone()
    {
        using var quiet = new ScreenReaderAnnouncer(IntPtr.Zero) { Suppressed = true };
        var def = Walking(quiet);
        def.ProcessSimVarUpdate("DA40_XLS_RPM", 1900, quiet);
        def.ProcessSimVarUpdate("DA40_XLS_MIXTURE_SET", 80, quiet);
        Assert.Equal((true, true), def.BestMixtureState);
        def.StopBackgroundWork();
        Assert.Equal((false, false), def.BestMixtureState);
    }

    [Fact]
    public void AMixtureMsfsbaSetsEndsTheWatchAndTheWalk()
    {
        // The panel's write, which every First Officer step uses too.
        using var quiet = new ScreenReaderAnnouncer(IntPtr.Zero) { Suppressed = true };
        var def = Walking(quiet);
        Set(def, "DA40_XLS_MIXTURE_SET", 0, quiet);
        Assert.Equal((false, false), def.BestMixtureState);
        def.StopBackgroundWork();
    }

    [Theory]
    [InlineData(0, "0 (>L:MIXTURE_SET_BEST) 0 (>L:INPUT_MIXTURE)")]
    [InlineData(100, "0 (>L:MIXTURE_SET_BEST) 100 (>L:INPUT_MIXTURE)")]
    public void EveryMixtureWriteClearsTheWalksFlagFirst(int percent, string rpn)
        => Assert.Equal(rpn, TestCulture.Run("sv-SE", () => CowsDA40Definition.MixtureWrite(percent)));

    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    public void TheReadBackIsTheLeverInWholePercent(string culture)
    {
        var old = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo(culture);
            Assert.Equal("Best mixture, mixture 62 percent", CowsDA40Definition.BestMixtureText(61.704));
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = old; }
    }
}
