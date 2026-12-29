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

    [Fact]
    public void ALineThatOnlyAppearedIsNoChange() =>
        Assert.Equal("", G1000Changes.First(Pfd(T("Autopilot: off")), Pfd(T("Autopilot: off"), T("GPS message: x"))));

    [Fact]
    public void AControlIsComparedWithItself() =>
        Assert.Equal("Speed: 2", G1000Changes.First(
            Pfd(T("Speed: 1", id: 4, kind: G1000Kind.Spin)),
            Pfd(T("Speed: 9", id: 7, kind: G1000Kind.Spin), T("Speed: 2", id: 4, kind: G1000Kind.Spin))));

    [Fact]
    public void ARadioInTheSecondListCounts()
    {
        var before = Pfd(T("Autopilot: off"));
        Assert.Equal("COM 1 standby 118.700", G1000Changes.First(before, before with { Extra = new[] { T("COM 1 standby 118.700", "", G1000Kind.RadioStandby) } }));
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
