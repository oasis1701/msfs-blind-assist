using System.Globalization;
using MSFSBlindAssist.Aircraft.Citation680;
using MSFSBlindAssist.Services;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// C680-BUGS "Speedbrakes extended from the joystick are not announced": the speedbrakes speak where they settle,
/// whoever moved them, as the flaps do, with their own Ctrl+M row ([C680-45]).
/// </summary>
public class C680AnnounceSpeedbrakeTests
{
    private static readonly SkywardC680Definition Def = new();
    private static readonly Dictionary<string, SimVarDefinition> Vars = Def.GetVariables();
    private const string Key = SkywardC680Definition.SpeedbrakeKey;

    private static HashSet<string> CtrlMRows(string sim)
    {
        var def = new SkywardC680Definition();
        def.AttachSimVersion(() => sim);
        return MonitorRowBuilder.Build(def.MonitorVariables()).Select(r => r.Key).ToHashSet();
    }

    [Fact]
    public void TheSpeedbrakesAreASettledReadingWithTheirOwnCtrlMRow()
    {
        var def = Vars[Key];
        Assert.Equal("SPOILERS HANDLE POSITION", def.Name);
        Assert.Equal("Speedbrakes", def.DisplayName);
        Assert.True(def.UpdateFrequency == UpdateFrequency.Continuous && def.IsAnnounced && !def.ExcludeFromMonitorManager);
        Assert.Contains(Key, SkywardC680Definition.SettledReadoutKeys);
        Assert.DoesNotContain(Key, SkywardC680Definition.SilentCachedReadoutKeys);
        Assert.Contains(Key, CtrlMRows("FS2020"));
        Assert.Contains(Key, CtrlMRows("FS2024"));
        Assert.Contains(Key, Def.GetPanelDisplayVariables()["Flaps and Speedbrake"]);
    }

    [Theory]
    [InlineData(0, "Retracted")]
    [InlineData(0.4, "Retracted")]
    [InlineData(-0.0000001, "Retracted")]
    [InlineData(49.6, "50 percent")]
    [InlineData(50, "50 percent")]
    [InlineData(100, "100 percent")]
    public void TheSpeedbrakesReadAsPercentOrRetracted(double percent, string words)
    {
        Assert.Equal(words, SkywardC680Definition.SpeedbrakeWords(percent));
        Assert.Equal(words, Def.SettledText(Key, percent));
        Assert.True(Def.TryGetDisplayOverride(Key, percent, out var shown));
        Assert.Equal(words, shown);
    }

    /// <summary>CORE-21: the same words on a comma-decimal Windows.</summary>
    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void TheSpeedbrakeWordsAreTheSameOnAnyCulture(string culture)
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            Assert.Equal("75 percent", Def.SettledText(Key, 74.5));
            Assert.Equal("Retracted", Def.SettledText(Key, 0.2));
        }
        finally { CultureInfo.CurrentCulture = before; }
    }

    [Fact]
    public void ASpeedbrakeTravelIsOneLineWhereItSettles()
    {
        var s = new C680Settle();
        s.Stage(Key, SkywardC680Definition.SpeedbrakeWords(0), 0);          // the baseline: silent
        s.Stage(Key, SkywardC680Definition.SpeedbrakeWords(33), 1000);      // still travelling
        Assert.Empty(s.Flush(1500));
        s.Stage(Key, SkywardC680Definition.SpeedbrakeWords(50), 2000);
        var due = s.Flush(2000 + C680Settle.SettleMs);
        Assert.Equal("Speedbrakes: 50 percent", SkywardC680Definition.ComposeSettled(due, _ => true, k => Vars[k].DisplayName));
        s.Stage(Key, SkywardC680Definition.SpeedbrakeWords(20), 5000);
        s.Stage(Key, SkywardC680Definition.SpeedbrakeWords(0), 6000);
        Assert.Equal(new[] { (Key, "Retracted") }, s.Flush(6000 + C680Settle.SettleMs));
    }

    /// <summary>CORE-7: the panel lever is a slider the screen reader reads; the settled position is its one confirmation.</summary>
    [Fact]
    public void ThePanelLeverSaysNothingOfItsOwn()
    {
        Assert.Null(Def.PressConfirmation("C680_SPEEDBRAKE", 50, _ => true));
        Assert.Null(SkywardC680Definition.PressReadBackOf("C680_SPEEDBRAKE"));
        Assert.False(Vars["C680_SPEEDBRAKE"].IsAnnounced);
    }
}
