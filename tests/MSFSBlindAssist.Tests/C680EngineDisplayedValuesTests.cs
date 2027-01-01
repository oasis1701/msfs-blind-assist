using System.Globalization;
using MSFSBlindAssist.Aircraft.Citation680;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// BA's N1, N2 and ITT are the values the MFD engine strip shows. The strip's gauges take the EIS bus topics n1_n,
/// n2_n and itt_n, which the G3000's EISPublisher publishes from TURB ENG CORRECTED N1 / N2 and TURB ENG ITT. At FL430
/// the uncorrected N1 read 92 while the strip showed 101.0 (2026-12-16). Run under de-DE: P must say "101.0" (CORE-21).
/// </summary>
public sealed class C680EngineDisplayedValuesTests : IDisposable
{
    private readonly CultureInfo _previousCulture = CultureInfo.CurrentCulture;

    public C680EngineDisplayedValuesTests() => CultureInfo.CurrentCulture = new CultureInfo("de-DE");

    public void Dispose() => CultureInfo.CurrentCulture = _previousCulture;

    private static readonly Dictionary<string, SimVarDefinition> Vars = new SkywardC680Definition().GetVariables();

    [Theory]
    [InlineData("C680_N1_L", "TURB ENG CORRECTED N1:1")]
    [InlineData("C680_N1_R", "TURB ENG CORRECTED N1:2")]
    [InlineData("C680_N1_TGT_L", "TURB ENG CORRECTED N1:1")]
    [InlineData("C680_N1_TGT_R", "TURB ENG CORRECTED N1:2")]
    [InlineData("C680_N2_L", "TURB ENG CORRECTED N2:1")]
    [InlineData("C680_N2_R", "TURB ENG CORRECTED N2:2")]
    [InlineData("C680_ITT_L", "TURB ENG ITT:1")]
    [InlineData("C680_ITT_R", "TURB ENG ITT:2")]
    public void Engine_rows_read_what_the_strip_shows(string key, string simvar)
    {
        Assert.Equal(simvar, Vars[key].Name);
        Assert.Equal(SimVarType.SimVar, Vars[key].Type);
    }

    [Fact]
    public void No_C680_row_reads_the_uncorrected_spools()
        => Assert.DoesNotContain(Vars.Values, v => v.Name.StartsWith("TURB ENG N1", StringComparison.Ordinal)
            || v.Name.StartsWith("TURB ENG N2", StringComparison.Ordinal));

    [Fact]
    public void Output_P_says_the_strip_values_with_a_point_on_a_comma_decimal_pc()
        => Assert.Equal("N1 101.0 and 101.1 percent, N2 98.4 and 98.5 percent, levers 85 and 86 percent",
            SkywardC680Definition.EnginesWords(101.04, 101.06, 98.4, 98.5, 85.2, 86.4));

    [Fact]
    public void Output_P_says_not_read_for_a_value_it_could_not_read()
        => Assert.Equal("N1 not read and 92.0 percent, N2 not read and 90.0 percent, levers not read and 70 percent",
            SkywardC680Definition.EnginesWords(null, 92, null, 90, null, 70));

    [Theory]
    [InlineData(0.5, false, 0.0)]      // the leftover of a stopped engine, MSFS 2020
    [InlineData(1.17, false, 0.0)]     // the same, MSFS 2024
    [InlineData(1.17, true, 0.0)]
    [InlineData(90, false, 80.0)]
    [InlineData(90, true, 160.0)]      // a running engine under 160 shows 160
    [InlineData(1139.9, true, 1120.0)]
    public void Fuel_flow_is_what_the_strip_shows(double pph, bool running, double shown)
        => Assert.Equal(shown, SkywardC680Definition.DisplayedFuelFlow(pph, running));

    [Fact]
    public void Fuel_flow_not_read_stays_not_read() => Assert.Null(SkywardC680Definition.DisplayedFuelFlow(null, false));

    [Theory]
    [InlineData("C680_FF_L", "C680_COMB_L")]
    [InlineData("C680_FF_R", "C680_COMB_R")]
    public void Fuel_flow_rows_say_what_the_strip_shows(string row, string engine)
    {
        var def = new SkywardC680Definition();
        def.SetLiveForTest(engine, 0);
        Assert.True(def.TryGetDisplayOverride(row, 1.17, out var stopped));
        Assert.Equal("0", stopped);
        def.SetLiveForTest(engine, 1);
        Assert.True(def.TryGetDisplayOverride(row, 1139.9, out var running));
        Assert.Equal("1120", running);
    }
}
