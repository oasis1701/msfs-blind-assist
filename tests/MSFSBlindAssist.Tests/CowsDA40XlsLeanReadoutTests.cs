using System.Globalization;
using MSFSBlindAssist.Aircraft.DA40;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// Output Shift+P while the XLS's Lean Assist is on (DA40X-15): how far the cylinder that peaked first is below its peak,
/// said first, because the key is pressed again and again while the mixture moves. COWS's checklist: lean "until one EGT
/// peaks", then for best power enrich "until that EGT drops ~100F".
/// </summary>
public class CowsDA40XlsLeanReadoutTests
{
    private readonly SpeechCapture _said = new();
    private readonly CowsDA40Definition _def = new(DA40Variant.XLS);

    public CowsDA40XlsLeanReadoutTests() => _def.NoteDisplayUnits(new[] { "Display units: temperature fahrenheit" });

    private void Assist(bool on) => _def.ProcessSimVarUpdate("DA40_XLS_LEAN_ASSIST", on ? 1 : 0, _said);

    private void Cylinder(int n, double peak, double below)
    {
        _def.ProcessSimVarUpdate($"DA40_XLS_LEAN_PEAK_{n}", peak, _said);
        _def.ProcessSimVarUpdate($"DA40_XLS_LEAN_DELTA_{n}", below, _said);
    }

    private static double? Gauges(string key) => key switch
    {
        "DA40_XLS_OIL_TEMP" => 180,
        "DA40_XLS_CHT_HOT" => 380,
        "DA40_XLS_EGT_HOT" => 1290,
        _ => null
    };

    private string ShiftP() => _def.EngineTempsReadout(Gauges);

    [Fact]
    public void ItFollowsTheCylinderThatPeakedFirst()
    {
        Assist(true);
        Cylinder(1, 1440, 0);
        Cylinder(3, 1450, 3);
        Assert.StartsWith("No peak yet, hottest exhaust 1290 degrees fahrenheit", ShiftP());

        Cylinder(3, 1484, 12);                    // 3 peaks, then 1, which falls further
        Cylinder(1, 1476, 60);
        Assert.StartsWith("Cylinder 3 peaked at 1484", _said.All[0]);
        Assert.StartsWith("Cylinder 3, 12 degrees fahrenheit below its peak, hottest exhaust 1290", ShiftP());

        Cylinder(3, 1484, 4);                     // enriched back over the peak, and on to best power
        Assert.StartsWith("Cylinder 3 at its peak, hottest exhaust", ShiftP());
        Cylinder(3, 1484, 100);
        Assert.StartsWith("Cylinder 3, 100 degrees fahrenheit below its peak,", ShiftP());
    }

    /// <summary>MSFSBA started, or was restarted, with the assist on (live 2026-12-30): the drops are read before the peaks, and
    /// all four were called at 0 °F, "-18 degrees celsius".</summary>
    [Fact]
    public void PeaksFromBeforeMsfsbaReadThemAreNotCalled()
    {
        Assist(true);
        for (int n = 1; n <= 3; n++) _def.ProcessSimVarUpdate($"DA40_XLS_LEAN_DELTA_{n}", 40, _said);
        Cylinder(4, 1450, 0);
        for (int n = 1; n <= 3; n++) Cylinder(n, 1484, 41);
        Assert.Empty(_said.All);

        Cylinder(4, 1460, 12);                    // still climbing at the first read: its peak is news
        Assert.StartsWith("Cylinder 4 peaked at 1460", Assert.Single(_said.All));

        Assist(false); Assist(true);              // a session MSFSBA saw begin
        Cylinder(1, 1484, 12);
        Assert.StartsWith("Cylinder 1 peaked at 1484", _said.All[^1]);
    }

    /// <summary>Several past their peak at the first read arrive in cylinder order, which says nothing of which was first.</summary>
    [Fact]
    public void WhichPeakedFirstBeforeMsfsbaReadThemIsNotGuessed()
    {
        Assist(true);
        for (int n = 1; n <= 3; n++) Cylinder(n, 1484, 40);
        Assert.StartsWith("First peak not known, hottest exhaust 1290", ShiftP());
        Cylinder(4, 1450, 0);
        Cylinder(4, 1450, 12);                    // peaks now: certainly not the first
        Assert.StartsWith("First peak not known, ", ShiftP());

        Assist(false); Assist(true);              // a new session is MSFSBA's to follow
        Assert.StartsWith("No peak yet, ", ShiftP());
        Cylinder(3, 1484, 12);
        Assert.StartsWith("Cylinder 3, 12 degrees", ShiftP());
    }

    /// <summary>One alone past its peak at the first read is the first, whatever peaks after it.</summary>
    [Fact]
    public void OneAlonePastItsPeakAtTheFirstReadIsTheFirst()
    {
        Assist(true);
        Cylinder(1, 1440, 0); Cylinder(2, 1440, 30); Cylinder(3, 1440, 0); Cylinder(4, 1440, 2);
        Cylinder(1, 1450, 15);
        Assert.StartsWith("Cylinder 2, 30 degrees", ShiftP());
    }

    /// <summary>Its highest so far is where a climbing cylinder is, so "at its peak" would be said at full rich.</summary>
    [Fact]
    public void ACylinderStillClimbingIsNotAtItsPeak()
    {
        Assist(true);
        Assert.StartsWith("No peak yet, ", ShiftP());
        for (int n = 1; n <= 4; n++) Cylinder(n, 1300 + n, 0);
        Assert.StartsWith("No peak yet, ", ShiftP());
    }

    [Fact]
    public void WithTheAssistOffShiftPIsAsBefore()
    {
        string before = ShiftP();
        Assert.Matches("^Oil 180 degrees fahrenheit.*, hottest cylinder head .*380 .*, hottest exhaust 1290 .*\\.$", before);

        Assist(true);
        Cylinder(2, 1484, 40);
        Assert.StartsWith("Cylinder 2, 40 degrees", ShiftP());
        Assist(false);
        Assert.Equal(before, ShiftP());

        Assist(true);                             // a new session starts with no peak
        Cylinder(2, 1400, 0);
        Assert.StartsWith("No peak yet, ", ShiftP());
    }

    /// <summary>With the assist on nothing is left out, and the air/fuel ratio, which no instrument shows, is not said.</summary>
    [Fact]
    public void EveryTemperatureIsStillThere()
    {
        Assist(true);
        Assert.Matches("^No peak yet, hottest exhaust 1290 .*, hottest cylinder head .*380 .*, oil 180 .*\\.$", ShiftP());
        Assert.DoesNotContain("to 1", ShiftP());
    }

    [Fact]
    public void SwitchingTheAircraftAwayForgetsIt()
    {
        Assist(true);
        Cylinder(2, 1484, 40);
        _def.StopBackgroundWork();
        Assert.Null(_def.LeanReadout());
        Assist(true);
        Assert.Equal("No peak yet", _def.LeanReadout());
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void TheDropIsADifferenceInTheG1000sUnitOnAnyPc(string culture)
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            _def.NoteDisplayUnits(new[] { "Display units: temperature celsius" });
            Assist(true);
            Cylinder(4, 1484, 99.5);
            Assert.Equal("Cylinder 4, 55 degrees celsius below its peak", _def.LeanReadout());
        }
        finally { CultureInfo.CurrentCulture = before; }
    }

    [Fact]
    public void TheNgHasNoLeanAssist()
    {
        var ng = new CowsDA40Definition(DA40Variant.NG);
        Assert.Null(ng.LeanReadout());
        Assert.DoesNotContain("DA40_XLS_LEAN_ASSIST", ng.GetVariables().Keys);
    }
}
