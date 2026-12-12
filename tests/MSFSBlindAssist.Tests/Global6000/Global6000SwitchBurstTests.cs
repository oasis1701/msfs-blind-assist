using System.Globalization;
using MSFSBlindAssist.Aircraft;
using Xunit;

namespace MSFSBlindAssist.Tests.Global6000;

/// <summary>
/// The burst gate: each outside switch change speaks, until more than five come within 1.5 s of
/// each other (an EFB panel-state preset flips dozens). Then the rest are held, and after 1.5 s of
/// quiet one summary line gives the total.
/// </summary>
public sealed class Global6000SwitchBurstTests
{
    private static readonly DateTime T0 = new(2026, 12, 12, 12, 0, 0, DateTimeKind.Utc);
    private static DateTime At(int ms) => T0.AddMilliseconds(ms);

    [Fact]
    public void FiveQuickChanges_AllSpoken()
    {
        var gate = new Global6000SwitchBurst();
        foreach (var ms in new[] { 0, 100, 200, 300, 400 })
            Assert.True(gate.Record(At(ms)));
        Assert.Null(gate.TakeSummary(At(2000)));
    }

    [Fact]
    public void SixthWithinWindow_StartsBurst()
    {
        var gate = new Global6000SwitchBurst();
        foreach (var ms in new[] { 0, 100, 200, 300, 400 })
            Assert.True(gate.Record(At(ms)));
        Assert.False(gate.Record(At(500)));
        int last = 500;
        for (int i = 0; i < 28; i++)
        {
            last = 600 + i * 88;
            Assert.False(gate.Record(At(last)));
        }
        Assert.Equal(2976, last);

        Assert.Null(gate.TakeSummary(At(3100)));
        Assert.Equal("34 cockpit switches changed", gate.TakeSummary(At(4600)));
        Assert.Null(gate.TakeSummary(At(4700)));
    }

    [Fact]
    public void SlowChanges_NeverBurst()
    {
        var gate = new Global6000SwitchBurst();
        for (int i = 0; i < 20; i++)
            Assert.True(gate.Record(At(i * 2000)));
        Assert.Null(gate.TakeSummary(At(50000)));
    }

    [Fact]
    public void AfterSummary_CountResets()
    {
        var gate = new Global6000SwitchBurst();
        for (int i = 0; i < 10; i++) gate.Record(At(i * 100));
        Assert.Equal("10 cockpit switches changed", gate.TakeSummary(At(3000)));
        foreach (var ms in new[] { 3100, 3200, 3300, 3400, 3500 })
            Assert.True(gate.Record(At(ms)));
        Assert.False(gate.Record(At(3600)));
    }

    [Fact]
    public void Reset_DropsABurstInProgress()
    {
        var gate = new Global6000SwitchBurst();
        for (int i = 0; i < 10; i++) gate.Record(At(i * 100));
        gate.Reset();
        Assert.Null(gate.TakeSummary(At(5000)));
        Assert.True(gate.Record(At(5100)));
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void Summary_IsInvariant_UnderCommaCultures(string culture)
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            var gate = new Global6000SwitchBurst();
            for (int i = 0; i < 1234; i++) gate.Record(At(i));
            Assert.Equal("1234 cockpit switches changed", gate.TakeSummary(At(1233 + 1500)));
        }
        finally { CultureInfo.CurrentCulture = previous; }
    }
}
