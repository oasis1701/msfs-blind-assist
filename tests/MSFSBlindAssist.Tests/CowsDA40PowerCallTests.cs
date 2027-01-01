using System;
using System.Collections.Generic;
using System.Linq;
using MSFSBlindAssist.Aircraft.DA40;
using MSFSBlindAssist.Services;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The power is spoken once where it settles after the lever moved, never on the way, and again each time
/// it drifts away with the lever still (DA40-25): the NG's load, the XLS's manifold pressure.
/// </summary>
public class CowsDA40PowerCallTests
{
    private const string Gauge = "DA40_POWER_CALL";
    private const string Lever = "DA40_POWER_CALL_LEVER";
    private const string EcuStage = "DA40_ECU_TEST_STEP";
    private static readonly DateTime T0 = new(2026, 12, 31, 12, 0, 0, DateTimeKind.Utc);
    private static readonly Func<string, bool> NothingMuted = _ => false;

    /// <summary>An aircraft with its engine long running, polled every 50 ms as the timer does.</summary>
    private sealed class Rig
    {
        public readonly CowsDA40Definition Def;
        public readonly List<(int Ms, string Said)> Calls = new();
        public Func<string, bool> Mute = NothingMuted;
        private readonly bool _ng;
        private double _lever, _gauge;
        public int Ms { get; private set; }

        public Rig(DA40Variant variant, double lever, double gauge, bool running = true)
        {
            Def = new CowsDA40Definition(variant);
            _ng = variant == DA40Variant.NG;
            _lever = lever;
            _gauge = gauge;
            Engine(running);
            Ms = 20_000;
            Note(Lever, lever);
            Note(Gauge, gauge);
        }

        public Rig Note(string key, double value)
        {
            Def.NotePowerCallValue(key, value, T0.AddMilliseconds(Ms));
            return this;
        }

        public Rig Engine(bool running)
            => _ng ? Note("DA40_POWER_RPM", running ? 1900 : 0) : Note("DA40_XLS_COMBUSTION", running ? 1 : 0);

        /// <summary>Moves both in a straight line over the time given.</summary>
        public Rig Move(double lever, double gauge, int overMs)
        {
            double fromLever = _lever, fromGauge = _gauge;
            int start = Ms;
            while (Ms < start + overMs)
            {
                Ms += 50;
                double part = Math.Min(1, (Ms - start) / (double)overMs);
                double l = fromLever + (lever - fromLever) * part, g = fromGauge + (gauge - fromGauge) * part;
                if (l != _lever) Note(Lever, _lever = l);
                if (g != _gauge) Note(Gauge, _gauge = g);
                if (Def.DuePowerCall(T0.AddMilliseconds(Ms), Mute) is { Length: > 0 } said) Calls.Add((Ms, said));
            }
            return this;
        }

        /// <summary>The gauge alone: the engine changes and the lever does not.</summary>
        public Rig Drift(double gauge, int overMs) => Move(_lever, gauge, overMs);

        public Rig Wait(int ms) => Move(_lever, _gauge, ms);

        public string[] Said => Calls.Select(c => c.Said).ToArray();
    }

    private static Rig Ng(double lever, double load, bool running = true) => new(DA40Variant.NG, lever, load, running);
    private static Rig Xls(double lever, double map, bool running = true) => new(DA40Variant.XLS, lever, map, running);

    // ---------- The lever moved ----------

    [Theory]
    [InlineData(20, 80, 500)]
    [InlineData(20, 80, 20_000)]
    [InlineData(80, 20, 3000)]
    public void NothingIsSaidOnTheWayAndTheFigureOnceTheLeverStops(double from, double to, int overMs)
    {
        var rig = Ng(from, from).Move(to, to, overMs);
        Assert.Empty(rig.Said);
        int stopped = rig.Ms;
        rig.Wait(30_000);
        Assert.Equal($"Engine load {to} percent", Assert.Single(rig.Said));
        Assert.InRange(rig.Calls[0].Ms - stopped, 1000, DA40PowerCall.RestSettleMs + 50);
    }

    [Fact]
    public void AnEngineThatFollowsLateIsWaitedForAndSaidOnce()
        // The lever is there in a tenth of a second; the engine takes three.
        => Assert.Equal("Engine load 63 percent", Assert.Single(
            Ng(40, 40).Move(63, 40, 100).Move(63, 63, 3000).Wait(10_000).Said));

    [Fact]
    public void AGaugeThatNeverRestsIsSaidAtTheTimeLimit()
    {
        var rig = Ng(50, 50).Move(60, 60, 1000);
        int stopped = rig.Ms;
        for (int i = 0; i < 100; i++) rig.Move(60, i % 2 == 0 ? 63 : 61, 300);
        Assert.InRange(Assert.Single(rig.Calls).Ms - stopped, DA40PowerCall.LongestWaitMs - 50, DA40PowerCall.LongestWaitMs + 50);
    }

    [Fact]
    public void AnAxisThatTremblesSaysNothing()
    {
        var rig = Ng(65, 65);
        for (int i = 0; i < 100; i++) rig.Move(i % 2 == 0 ? 65.6 : 64.7, i % 2 == 0 ? 65.3 : 64.6, 100);
        Assert.Empty(rig.Wait(5000).Said);
    }

    [Fact]
    public void ALeverPutBackWhereItWasSaysNothing()
        => Assert.Empty(Ng(65, 65).Move(67, 67, 500).Move(65, 65, 500).Wait(5000).Said);

    [Fact]
    public void AMoveThatBringsADriftedGaugeBackIsStillAnswered()
        // It drifted 65 to 68 unheard, and the pilot brought it back: the same figure, and it was set.
        => Assert.Equal("Engine load 65 percent", Assert.Single(
            Ng(65, 65).Drift(68, 5000).Move(62, 65, 1000).Wait(5000).Said));

    // ---------- The lever is still and the engine changed ----------

    [Fact]
    public void ADriftIsSaidAtEachFivePercentFromTheFigureLastHeard()
        // A high climb: 15 percent in three minutes.
        => Assert.Equal(new[] { "Engine load 75 percent", "Engine load 70 percent", "Engine load 65 percent" },
            Ng(80, 80).Drift(64.5, 186_000).Wait(10_000).Said);

    [Fact]
    public void ADriftUnderFivePercentIsSilent()
        => Assert.Empty(Ng(80, 80).Drift(75.5, 20_000).Drift(84, 20_000).Wait(10_000).Said);

    [Fact]
    public void ASuddenLossIsOneCallWhereItRests()
        => Assert.Equal("Engine load 30 percent", Assert.Single(Ng(80, 80).Drift(30, 3000).Wait(10_000).Said));

    [Fact]
    public void ADriftCountsFromWhereThePilotSetIt()
        => Assert.Equal(new[] { "Engine load 70 percent", "Engine load 65 percent" },
            Ng(60, 60).Move(70, 70, 2000).Wait(5000).Drift(66, 20_000).Drift(65, 5000).Wait(5000).Said);

    [Fact]
    public void TheXlsDriftsByTwoInches()
        => Assert.Equal(new[] { "Manifold pressure 23 inches" }, Xls(60, 25).Drift(23, 120_000).Wait(5000).Said);

    [Fact]
    public void TheEcuTestRunsTheEngineUpAndDownInSilence()
    {
        var rig = Ng(0, 2).Note(EcuStage, 1).Drift(20, 2000).Wait(5000).Drift(2, 2000);
        rig.Note(EcuStage, 0);
        Assert.Empty(rig.Wait(20_000).Said);
    }

    // ---------- The engine starting and stopping ----------

    [Fact]
    public void AStartAndAShutdownAreSilent()
    {
        // The XLS's manifold holds the outside air's pressure until the engine pulls on it.
        var rig = Xls(10, 29.9, running: false).Wait(5000);
        rig.Engine(true).Drift(12, 3000).Wait(20_000);
        rig.Engine(false).Drift(29.9, 4000).Wait(20_000);
        Assert.Empty(rig.Said);
    }

    [Fact]
    public void AfterTheStartADriftIsNewsAgain()
        => Assert.Equal("Manifold pressure 15 inches", Assert.Single(Xls(10, 29.9, running: false)
            .Engine(true).Drift(12, 3000).Wait(20_000).Drift(15, 3000).Wait(5000).Said));

    [Fact]
    public void AnNgThatFailsSaysItsLoadIsGone()
        => Assert.Equal("Engine load 0 percent", Assert.Single(Ng(75, 75).Drift(0, 1500).Wait(3000).Said));

    // ---------- Colours, as the G1000 draws them ----------

    [Fact]
    public void YellowIsNamedAndGreenOnTheWayBack()
        => Assert.Equal(new[] { "Engine load yellow, 98 percent", "Engine load yellow, 95 percent", "Engine load green, 90 percent", "Engine load 80 percent" },
            Ng(80, 80).Move(98, 98, 2000).Wait(5000).Move(95, 95, 1000).Wait(5000)
                .Move(90, 90, 1000).Wait(5000).Move(80, 80, 1000).Wait(5000).Said);

    [Fact]
    public void MaximumContinuousIsNotYellow()
        // 92 is the top of the green; a load that reads 92 is never called yellow for its decimals.
        => Assert.Equal("Engine load 92 percent", Assert.Single(Ng(80, 80).Move(92, 92.3, 2000).Wait(5000).Said));

    [Theory]
    [InlineData(20.0, 22.0, "Manifold pressure 22 inches")]
    [InlineData(20.0, 23.4, "Manifold pressure 23.4 inches")]
    [InlineData(16.0, 12.3, "Manifold pressure 12.3 inches")]
    [InlineData(29.0, 31.2, "Manifold pressure red, 31.2 inches")]
    [InlineData(31.2, 29.4, "Manifold pressure green, 29.4 inches")]
    public void TheXlsSaysItsManifoldPressureToATenth(double from, double to, string said)
        => Assert.Equal(said, Assert.Single(Xls(40, from).Move(60, to, 2000).Wait(5000).Said));

    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void TheFigureIsTheSameInEveryCulture(string culture)
        => Assert.Equal("Manifold pressure 23.4 inches", TestCulture.Run(culture,
            () => Xls(40, 20).Move(60, 23.4, 3000).Wait(5000).Said[^1]));

    // ---------- Never a second voice, never old news ----------

    [Fact]
    public void AFlightLoadIsRecordedAndNotSpoken()
    {
        var rig = Ng(20, 20);
        rig.Def.OnSimContextReset();
        Assert.Empty(rig.Move(80, 80, 3000).Wait(5000).Drift(50, 3000).Wait(5000).Said);
    }

    [Fact]
    public void MutedItIsSilentAndNotSaidLater()
    {
        var rig = Ng(50, 50);
        rig.Mute = key => key == Gauge;
        rig.Move(80, 80, 3000).Wait(5000).Drift(70, 3000).Wait(5000);
        rig.Mute = NothingMuted;
        Assert.Empty(rig.Wait(5000).Said);
    }

    [Fact]
    public void TheXlsAutoStartMovesTheThrottleInSilence()
    {
        var rig = Xls(0, 20);
        rig.Def.NoteLeverValue("DA40_XLS_AUTO_LEVERS", 1, T0);
        Assert.Empty(rig.Move(30, 14, 3000).Wait(5000).Said);
    }

    // ---------- Where the values come from ----------

    [Theory]
    [InlineData(DA40Variant.NG, "DISP_LD", "Engine Load")]
    [InlineData(DA40Variant.XLS, "DISP_MAP", "Manifold Pressure")]
    public void TheGaugeIsReadPerFrameOnAKeyOfItsOwnWithAMonitorRow(DA40Variant variant, string name, string label)
    {
        var vars = new CowsDA40Definition(variant).GetVariables();
        Assert.Equal(name, vars[Gauge].Name);
        foreach (string key in new[] { Gauge, Lever })
        {
            Assert.True(vars[key].ExcludeFromBatch && vars[key].HighFrequency && vars[key].IsAnnounced, key);
            Assert.Equal(UpdateFrequency.Continuous, vars[key].UpdateFrequency);
            Assert.Contains(key, CowsDA40Definition.SilentCachedReadoutKeys);
        }
        // What E and the panels read stays on the batch.
        Assert.False(vars[variant == DA40Variant.NG ? "DA40_POWER_LOAD" : "DA40_XLS_MAP"].ExcludeFromBatch);

        var rows = MonitorRowBuilder.Build(vars);
        Assert.Contains(rows, r => r.Key == Gauge && r.Label == label);
        Assert.DoesNotContain(rows, r => r.Key == Lever);
    }

    [Theory]
    [InlineData(DA40Variant.NG, "DA40_POWER_RPM")]
    [InlineData(DA40Variant.NG, EcuStage)]
    [InlineData(DA40Variant.XLS, "DA40_XLS_COMBUSTION")]
    public void WhatDecidesWhetherItSpeaksIsDelivered(DA40Variant variant, string key)
    {
        var v = new CowsDA40Definition(variant).GetVariables()[key];
        Assert.True(v.UpdateFrequency == UpdateFrequency.Continuous && v.IsAnnounced, key);
    }
}
