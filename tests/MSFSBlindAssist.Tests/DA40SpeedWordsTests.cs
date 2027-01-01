using System;
using System.Globalization;
using System.IO;
using MSFSBlindAssist.Aircraft.DA40;
using MSFSBlindAssist.Aircraft.G1000;
using MSFSBlindAssist.Hotkeys;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>What Shift+1 to Shift+5 say on the DA40: the airspeed tape's own speeds, and the manual's by weight.</summary>
public class DA40SpeedWordsTests
{
    /// <summary>The agent's reply, read live on the NG 2026-12-30 (the XLS's from its panel.xml and flight_model.cfg).</summary>
    private const string NgTape = """
        {"ok":true,"failed":false,"ias":0,"minimum":20,"maximum":999,"trend":null,"lookahead":6,"bands":[
        {"color":"Red","from":20,"to":60},{"color":"White","from":60,"to":98},{"color":"Green","from":66,"to":98},{"color":"Green","from":98,"to":129},
        {"color":"Yellow","from":129,"to":172},{"color":"BarberPole","from":172,"to":999}],"speeds":[
        {"name":"VNE","label":"Vne","knots":172,"shown":true},{"name":"Vg","label":"Vg","knots":88,"shown":true},{"name":"Vy","label":"Vy","knots":90,"shown":true},
        {"name":"Vx","label":"Vx","knots":72,"shown":true},{"name":"Vr","label":"Vr","knots":67,"shown":true}]}
        """;
    private const string XlsTape = """
        {"ok":true,"failed":false,"bands":[{"color":"White","from":49,"to":91},{"color":"Green","from":52,"to":91},{"color":"Green","from":91,"to":129},
        {"color":"Yellow","from":129,"to":178}],"speeds":[{"name":"VNE","knots":178},{"name":"Vg","knots":76},{"name":"Vy","knots":67},{"name":"Vx","knots":60},{"name":"Vr","knots":59}]}
        """;

    private static string Say(HotkeyAction key, DA40Variant v, string? tape, double? lb) => DA40SpeedWords.Compose(key, DA40Speeds.For(v), G1000SpeedTape.Parse(tape), lb);

    [Theory]
    [InlineData(HotkeyAction.ReadSpeedGD, "Stall 60 knots with landing flap, 66 clean.")]
    [InlineData(HotkeyAction.ReadSpeedS, "Manoeuvring 108 knots. Never exceed 172. Maximum structural cruise 129.")]
    [InlineData(HotkeyAction.ReadSpeedF, "Best glide 88 knots.")]
    [InlineData(HotkeyAction.ReadSpeedVLS, "Approach 73 knots. Short field 63 to 69.")]
    [InlineData(HotkeyAction.ReadSpeedVS, "Rotate 67 knots. Best rate of climb 72 with take-off flap, 90 clean.")]
    public void TheNgsKeysSayItsTape(HotkeyAction key, string words)
    {
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            Assert.Equal(words, Say(key, DA40Variant.NG, NgTape, 2501.3));
        }
        finally { CultureInfo.CurrentCulture = culture; }
    }

    /// <summary>⚠️ The XLS's Vy marker is the climb with take-off flap; said as the clean one it would be 9 knots slow.</summary>
    [Fact]
    public void TheXlssVyMarkerIsTheClimbWithTakeOffFlap()
        => Assert.Equal("Rotate 59 knots. Best rate of climb 67 with take-off flap, 76 clean.", Say(HotkeyAction.ReadSpeedVS, DA40Variant.XLS, XlsTape, 2646));

    /// <summary>A value the pilot gave a marker is the one the tape shows.</summary>
    [Fact]
    public void TheMarkersOwnValueIsSaid()
        => Assert.StartsWith("Rotate 70 knots.", Say(HotkeyAction.ReadSpeedVS, DA40Variant.NG, NgTape.Replace("\"knots\":67", "\"knots\":70"), 2501));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("undefined")]
    [InlineData("""{"ok":false}""")]
    [InlineData("""{"ok":true,"failed":true}""")]
    [InlineData("""{"ok":true,"failed":false}""")]
    public void WithNoTapeTheManualsSpeedsAreSaidAsTheManuals(string? reply)
        => Assert.Equal("Speed tape not read. By the manual: Best glide 88 knots.", Say(HotkeyAction.ReadSpeedF, DA40Variant.NG, reply, 2501));

    [Fact]
    public void ApproachIsOnNoTapeAndNeverSaysOneIsMissing()
        => Assert.Equal("Approach 77 knots. Short field 63 to 69.", Say(HotkeyAction.ReadSpeedVLS, DA40Variant.NG, null, 2888));

    [Fact]
    public void AWeightNotReadGivesBothEndsNeverOne()
    {
        Assert.Equal("Approach 66 to 77 knots, by weight. Short field 63 to 69.", Say(HotkeyAction.ReadSpeedVLS, DA40Variant.NG, null, null));
        Assert.StartsWith("Manoeuvring 101 to 113 knots, by weight.", Say(HotkeyAction.ReadSpeedS, DA40Variant.NG, NgTape, null));
    }

    /// <summary>The manuals' own points, the steps' edges, between two points, and past both ends.</summary>
    [Theory]
    [InlineData(DA40Variant.NG, 900, 66, 101)]
    [InlineData(DA40Variant.NG, 1080, 71.2, 101)]
    [InlineData(DA40Variant.NG, 1081, 71.24, 108)]
    [InlineData(DA40Variant.NG, 1100, 72, 108)]
    [InlineData(DA40Variant.NG, 1181, 75.24, 113)]
    [InlineData(DA40Variant.NG, 1310, 77, 113)]
    [InlineData(DA40Variant.XLS, 1000, 63, 94)]
    [InlineData(DA40Variant.XLS, 1200, 73, 111)]
    [InlineData(DA40Variant.XLS, 1250, 73, 111)]
    public void ApproachAndManoeuvringGoByTheWeight(DA40Variant v, double kg, double approach, double manoeuvring)
    {
        double lb = (kg - 0.0001) / 0.45359237;
        Assert.Equal(approach, DA40Speeds.For(v).Vref.At(lb), 2);
        Assert.Equal(manoeuvring, DA40Speeds.For(v).Va.At(lb));
    }

    [Fact]
    public void TheAgentHasTheFunctionTheKeysCall()
    {
        string agent = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Resources", "coherent-da40-g1000-agent.js"));
        Assert.Contains("A.speedTapeJson = function", agent, StringComparison.Ordinal);
        Assert.EndsWith("__MSFSBA_DA40G1000.speedTapeJson()", G1000SpeedTape.Expression);
    }
}
