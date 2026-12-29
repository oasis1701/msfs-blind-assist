using MSFSBlindAssist.Aircraft.DA40;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// DA40E-16: the NG's running state is its RPM alone. The simulator's combustion flag stays up for
/// minutes after a stop and drops with the engine turning, so nothing may decide on it.
/// </summary>
public class CowsDA40EngineRunningTests
{
    private const string Flag = "DA40_START_COMBUSTION";

    private sealed class Speech : MSFSBlindAssist.Accessibility.ScreenReaderAnnouncer
    {
        public Speech() : base(IntPtr.Zero) { }
        public string Last { get; private set; } = "";
        public override void AnnounceImmediate(string m) => Last = m;
        public override void Announce(string m) => Last = m;
    }

    private static CowsDA40Definition With(double rpm, double flag, Speech speech)
    {
        var def = new CowsDA40Definition(DA40Variant.NG);
        def.ProcessSimVarUpdate("DA40_POWER_RPM", rpm, speech);
        def.ProcessSimVarUpdate(Flag, flag, speech);
        return def;
    }

    private static string Press(CowsDA40Definition def, string key, Speech speech)
    {
        def.HandleUIVariableSet(key, 1, def.GetVariables()[key], new SimConnectManager(IntPtr.Zero), speech);
        return speech.Last;
    }

    [Fact]
    public void RefuellingIsRefusedWithTheEngineTurningAndTheFlagDown()
    {
        var speech = new Speech();
        Assert.Equal("Shut the engine down before refuelling.",
            Press(With(2000, 0, speech), "DA40_FUEL_FILL_FULL", speech));
    }

    [Fact]
    public void RefuellingIsAllowedWithTheEngineStoppedAndTheFlagUp()
        => Assert.Null(With(0, 1, new Speech()).RefuelRefusal(new SimConnectManager(IntPtr.Zero)));

    /// <summary>The XLS has no such RPM row and passes its own answer in.</summary>
    [Fact]
    public void TheXlsAnswersForItsOwnEngine()
    {
        var xls = new CowsDA40Definition(DA40Variant.XLS);
        var sim = new SimConnectManager(IntPtr.Zero);
        Assert.NotNull(xls.RefuelRefusal(sim, engineRunning: true));
        Assert.Null(xls.RefuelRefusal(sim, engineRunning: false));
    }

    [Theory]
    [InlineData(800, "Start key released, engine running")]
    [InlineData(0, "Start key released")]
    public void ReleasingTheStartKeySaysWhetherTheEngineCaught(double rpm, string expected)
    {
        var speech = new Speech();
        Assert.Equal(expected, Press(With(rpm, rpm > 0 ? 0 : 1, speech), "DA40_START_STARTER_RELEASE", speech));
    }

    [Theory]
    [InlineData(0, 1, "Stopped")]
    [InlineData(2000, 0, "Running")]
    public void TheEngineRowFollowsTheRpm(double rpm, double flag, string expected)
    {
        Assert.True(With(rpm, flag, new Speech()).TryGetDisplayOverride(Flag, flag, out string text));
        Assert.Equal(expected, text);
    }
}
