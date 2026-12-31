using MSFSBlindAssist.Aircraft.G1000.Window;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>What a softkey or a knob key changed, as the G1000 window says it, and what a line is called.</summary>
public class G1000ChangesTests
{
    private static G1000Line T(string text, string state = "", G1000Kind kind = G1000Kind.Text, int id = 0) => new(id, kind, text, false, false, state);

    private static G1000Screen Pfd(params G1000Line[] lines) =>
        new("PFD", "", "", "", false, false, false, "", lines, Array.Empty<G1000Softkey>(), new[] { T("COM 1 standby 124.850", "", G1000Kind.RadioStandby) });

    [Fact]
    public void ASquawkDigitIsAnsweredWithTheCodeNotTheClock() =>
        Assert.Equal("Transponder: code 0 0 0 7, on", G1000Changes.First(
            Pfd(T("Time: UTC 03:04:12"), T("Transponder: code 1 0 0 0, on", "", G1000Kind.Xpdr)),
            Pfd(T("Time: UTC 03:04:13"), T("Transponder: code 0 0 0 7, on", "", G1000Kind.Xpdr))));

    [Fact]
    public void ACautionOrAGaugeIsNeverTheAnswer() =>
        Assert.Equal("Navigation source: LOC1", G1000Changes.First(
            Pfd(T("CAS messages: 1"), T("Caution: PITOT HT OFF", "moving"), T("RPM: 710", "moving"), T("Navigation source: GPS")),
            Pfd(T("CAS messages: 2"), T("Caution: FUEL LOW", "moving"), T("Caution: PITOT HT OFF", "moving"), T("RPM: 720", "moving"), T("Navigation source: LOC1"))));

    /// <summary>The Engine page's gauges and the calculator's own counting move by themselves; what DEC, INC and RST Fuel set does not.</summary>
    [Theory]
    [InlineData("30.8", "31.8", "Gallons Remain: 31.8")]
    [InlineData("39.0", "39.0", "")]
    public void AFuelKeyIsAnsweredWithTheFuelNeverWithAnEngineGauge(string before, string after, string said)
    {
        G1000Screen Engine(string coolant, string fuel, string used) => Pfd(T("Coolant °C: " + coolant, "moving"), T("Gallons Remain: " + fuel),
            T("Gallons Used: " + used, "moving"));
        Assert.Equal(said, G1000Changes.First(Engine("5", before, "7.8"), Engine("6", after, "7.9")));
    }

    /// <summary>The needles move with the aeroplane, so a softkey is never answered with one.</summary>
    [Theory]
    [InlineData("Localizer: pointer 0.4 dots right", "Localizer: pointer 0.3 dots right")]
    [InlineData("Course: pointer centred", "Course: pointer 0.1 dots left")]
    [InlineData("Glideslope: pointer 1.3 dots above", "Glideslope: pointer 1.2 dots above")]
    [InlineData("Glidepath preview: pointer 1.0 dots below", "Glidepath preview: pointer 0.9 dots below")]
    [InlineData("Vertical path: pointer 0.5 dots above", "Vertical path: pointer 0.4 dots above")]
    // The flight plan page's VNV profile runs on its own too.
    [InlineData("Waypoint: ABQ, 9500 FT", "Waypoint: SAF, 7500 FT")]
    [InlineData("Top of descent: in 17:26", "Top of descent: in 17:25")]
    [InlineData("Bottom of descent: in 0:26", "Bottom of descent: in 0:25")]
    [InlineData("Target vertical speed: -666 FPM", "Target vertical speed: -660 FPM")]
    [InlineData("Required vertical speed: -640 FPM", "Required vertical speed: -650 FPM")]
    public void ANeedleIsNeverTheAnswer(string before, string after) =>
        Assert.Equal("Navigation source: LOC1", G1000Changes.First(
            Pfd(T(before), T("Navigation source: GPS")), Pfd(T(after), T("Navigation source: LOC1"))));

    [Fact]
    public void ALineThatOnlyAppearedIsNoChange() =>
        Assert.Equal("", G1000Changes.First(Pfd(T("Autopilot: off")), Pfd(T("Autopilot: off"), T("GPS message: x"))));

    [Fact]
    public void AControlIsComparedWithItself() =>
        Assert.Equal("Speed: 2", G1000Changes.First(
            Pfd(T("Speed: 1", id: 4, kind: G1000Kind.Spin)),
            Pfd(T("Speed: 9", id: 7, kind: G1000Kind.Spin), T("Speed: 2", id: 4, kind: G1000Kind.Spin))));

    /// <summary>In flight a leg's distance, a nearest airport's and a running timer move by themselves; the range key's answer is the range.</summary>
    [Fact]
    public void ALegAListEntryAndARunningTimerAreNeverTheAnswer()
    {
        G1000Screen At(string leg, string item, string timer, string adf, string range) => Pfd(T(leg, id: 1, kind: G1000Kind.Leg), T(item, id: 2, kind: G1000Kind.Item),
            T(timer, id: 3, kind: G1000Kind.Digits), T(adf, id: 4, kind: G1000Kind.Digits), T(range));
        var before = At("MTL, 127°, 91.7 NM", "KPDK, 10 NM", "Timer: 0:05:00", "ADF: 0400.0", "Map range: 15 NM");
        Assert.Equal("Map range: 25 NM", G1000Changes.First(before, At("MTL, 127°, 91.6 NM", "KPDK, 9.9 NM", "Timer: 0:04:59", "ADF: 0400.0", "Map range: 25 NM")));
        Assert.Equal("ADF: 0350.0", G1000Changes.First(before, At("MTL, 127°, 91.7 NM", "KPDK, 10 NM", "Timer: 0:05:00", "ADF: 0350.0", "Map range: 15 NM")));
    }

    [Fact]
    public void ARadioInTheSecondListCounts()
    {
        var before = Pfd(T("Autopilot: off"));
        Assert.Equal("COM 1 standby 118.700", G1000Changes.First(before, before with { Extra = new[] { T("COM 1 standby 118.700", "", G1000Kind.RadioStandby) } }));
    }

    /// <summary>A station comes in and goes out with the signal, so it answers no key; a new active frequency still does.</summary>
    [Theory]
    [InlineData(G1000Kind.RadioActive, "", "NAV 1 active 111.90", "NAV 1 active 111.90 ISPT", "")]
    [InlineData(G1000Kind.RadioActive, "", "NAV 1 active 111.90 ISPT", "NAV 1 active 111.90", "")]
    [InlineData(G1000Kind.Text, "radio", "NAV 1 active 111.90, standby 110.50", "NAV 1 active 111.90 ISPT, standby 110.50", "")]
    [InlineData(G1000Kind.RadioActive, "", "NAV 1 active 111.90 ISPT", "NAV 1 active 110.50", "NAV 1 active 110.50")]
    [InlineData(G1000Kind.Text, "radio", "NAV 1 active 111.90 ISPT, standby 110.50", "NAV 1 active 111.90 ISPT, standby 109.10", "NAV 1 active 111.90 ISPT, standby 109.10")]
    public void AStationComingInIsNeverTheAnswer(G1000Kind kind, string state, string before, string after, string said)
    {
        G1000Screen Nav(string text) => Pfd() with { Extra = new[] { T(text, state, kind) } };
        Assert.Equal(said, G1000Changes.First(Nav(before), Nav(after)));
        Assert.Equal(G1000Screen.NameOf(T(before, state, kind)), G1000Screen.NameOf(T(after, state, kind)));
    }

    [Fact]
    public void ATunedStandbyIsReadPastTheStation()
    {
        G1000Screen Mfd(string text) => Pfd() with { Extra = new[] { T(text, "radio") } };
        Assert.Equal(("NAV 1 standby 109.10", "DA40_RADIO_NAV1_SET"), G1000Changes.Standby(
            Mfd("NAV 1 active 111.90 ISPT, standby 110.50, tuning"), Mfd("NAV 1 active 111.90 ISPT, standby 109.10, tuning")));
    }

    [Theory]
    [InlineData(G1000Kind.Leg, "", "MTL, 127°, 91.7 NM", "MTL")]
    [InlineData(G1000Kind.Combo, "", "Display Units, Temperature: Celsius", "Display Units, Temperature")]
    [InlineData(G1000Kind.RadioActive, "", "COM 1 active 127.850, transmitting", "COM 1 active")]
    [InlineData(G1000Kind.RadioStandby, "tuning", "NAV 2 standby 110.30", "NAV 2 standby")]
    [InlineData(G1000Kind.Text, "radio", "COM 1 active 127.850, standby 124.850", "COM 1")]
    [InlineData(G1000Kind.Button, "", "Load", null)]
    public void ALineIsCalledByWhatStaysTheSame(G1000Kind kind, string state, string text, string? name) =>
        Assert.Equal(name, G1000Screen.NameOf(T(text, state, kind)));
}
