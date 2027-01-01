using System.Linq;
using MSFSBlindAssist.Aircraft.DA40;
using MSFSBlindAssist.FirstOfficer.DA40;
using Xunit;

namespace MSFSBlindAssist.Tests.FirstOfficer.DA40;

using E = DA40FoStateEvaluator;

/// <summary>The XLS mixture by the altitude, and the start that primes only an engine short of fuel.</summary>
public class DA40FoXlsMixtureTests
{
    // KSAF, 2026-12-30: indicated 6322 ft on 30.08, 7 degrees.
    private static readonly (string, double)[] Ksaf = { ("INDICATED_ALTITUDE", 6322), ("DA40_G1000_BARO", 30.08), ("DA40_PERF_OAT", 7), ("DA40_XLS_RPM", 0) };
    private static readonly (string, double)[] SeaLevel = { ("INDICATED_ALTITUDE", 20), ("DA40_G1000_BARO", 29.92), ("DA40_PERF_OAT", 15), ("DA40_XLS_RPM", 0) };

    private static E Eval((string, double)[] at, double? mixture = null, PrimeState? prime = null)
    {
        var e = new E { Variant = DA40Variant.XLS };
        e.SetSimConnect(SeededSimConnectCache.With(mixture is { } m ? at.Append(("DA40_XLS_MIXTURE_SET", m)).ToArray() : at));
        e.SetPrimeState(() => prime);
        return e;
    }

    private static MSFSBlindAssist.FirstOfficer.Models.FlowStep<E> Step(string id)
        => DA40FoFlowDefinitions.Build(DA40Variant.XLS).SelectMany(f => f.Steps).Single(s => s.Id == id);

    [Fact]
    public void KSAF_gives_the_aeroplanes_own_73_percent()
    {
        Assert.Equal(6680, Eval(Ksaf).DensityAltitudeFt(), 30.0);
        Assert.Equal(73, Eval(Ksaf).FullPowerMixture());
    }

    [Theory]
    [InlineData(double.NaN, 100)]
    [InlineData(-500, 100)]
    [InlineData(4999, 100)]
    [InlineData(5000, 80)]
    [InlineData(10000, 60)]
    [InlineData(16000, 40)]
    public void Full_rich_below_5000_feet_then_4_percent_a_thousand(double densityAltitude, int percent)
        => Assert.Equal(percent, DA40XlsMixture.Percent(densityAltitude));

    [Theory]
    [InlineData("BT_MIXTURE")]
    [InlineData("LD_MIXTURE")]
    public void Take_off_and_landing_say_and_set_the_mixture_for_the_altitude(string id)
    {
        FbwA380StateEvaluatorTests.InCulture("sv-SE", () =>
        {
            var step = Step(id);
            Assert.False(step.SkipCondition!(Eval(Ksaf, 100)));
            Assert.Equal("Mixture: 73 percent, leaned for the altitude", step.AnnounceText);
            Assert.Equal(73, step.TargetValueProvider!(Eval(Ksaf, 100)));
            Assert.False(step.SkipCondition!(Eval(SeaLevel, 73)));
            Assert.Equal("Mixture: full rich", step.AnnounceText);
            Assert.Equal(100, step.TargetValueProvider!(Eval(SeaLevel, 73)));
        });
    }

    /// <summary>A mixture left alone is said as it stands: "Already set: Mixture: 73 percent" was said with the lever at 60.</summary>
    [Theory]
    [InlineData(60, "Mixture: 60 percent, leaned for the altitude")]
    [InlineData(75.4, "Mixture: 75 percent, leaned for the altitude")]
    [InlineData(45, "Mixture: 73 percent, leaned for the altitude")]      // too lean, so this is what it sets
    public void A_mixture_left_alone_is_said_where_the_lever_is(double lever, string said)
    {
        FbwA380StateEvaluatorTests.InCulture("de-DE", () =>
        {
            var step = Step("BT_MIXTURE");
            step.SkipCondition!(Eval(Ksaf, lever));
            Assert.Equal(said, step.AnnounceText);
        });
    }

    /// <summary>An engine that died running has its mixture in: cut off before the pump goes on, prime or no prime.</summary>
    [Theory]
    [InlineData("ENGINE_START", "ES_MIXTURE", "ES_PUMP_ON")]
    [InlineData("ENGINE_START_REPRIME", "ER_MIXTURE", "ER_PUMP_ON")]
    public void The_mixture_is_cut_off_before_the_pump(string flow, string mixture, string pump)
    {
        var ids = DA40FoFlowDefinitions.Build(DA40Variant.XLS).Single(f => f.Id == flow).Steps.Select(s => s.Id).ToList();
        Assert.InRange(ids.IndexOf(mixture), 0, ids.IndexOf(pump) - 1);
    }

    /// <summary>Best power (60 at KSAF) set by the pilot stands; a ground lean too lean for full power does not.</summary>
    [Theory]
    [InlineData(73, 1)]
    [InlineData(60, 1)]
    [InlineData(45, 0)]
    [InlineData(100, 0)]
    public void At_altitude_a_mixture_between_best_power_and_the_setting_is_right(double lever, double holds)
        => Assert.Equal(holds, Eval(Ksaf, lever).GetValue(E.FullPowerMixtureField));

    [Fact]
    public void An_unread_mixture_is_not_right() => Assert.True(double.IsNaN(Eval(Ksaf).GetValue(E.FullPowerMixtureField)));

    [Theory]
    [InlineData("ES_PRIME", null, false)]
    [InlineData("ES_PRIME", PrimeState.NotPrimed, false)]
    [InlineData("ES_PRIME", PrimeState.Primed, true)]
    [InlineData("ES_PRIME", PrimeState.Flooded, true)]
    [InlineData("ER_PRIME", PrimeState.Primed, false)]
    [InlineData("ER_PRIME", PrimeState.Flooded, true)]
    public void Only_an_engine_short_of_fuel_is_primed(string id, PrimeState? prime, bool leftAlone)
        => Assert.Equal(leftAlone, Step(id).LeaveAloneWhen!(Eval(Ksaf, prime: prime)));
}
