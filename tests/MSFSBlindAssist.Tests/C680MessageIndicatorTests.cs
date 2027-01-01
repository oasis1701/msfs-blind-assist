using MSFSBlindAssist.Aircraft.Citation680;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The Citation's PFD message indicator as Blind Assist speaks it, from the CAS agent's messageIndicator() reply.
/// The three words were photographed on the PFD parked at TFFR, 2026-12-17.
/// </summary>
public class C680MessageIndicatorTests
{
    private const long Repeat = C680MessageIndicator.RepeatMs;

    private static string Showing(string label) => "{\"ok\":true,\"label\":\"" + label + "\"}";

    [Fact]
    public void TheIndicatorIsSaidWhenItAppearsAgainWhileItFlashesAndWhenItGoes()
    {
        var pfd = new C680MessageIndicator();
        Assert.Null(pfd.Feed(Showing(""), 0));
        Assert.Equal("PFD CPDLC: flashing", pfd.Feed(Showing("CPDLC"), 1000));
        Assert.Null(pfd.Feed(Showing("CPDLC"), 2000));
        Assert.Null(pfd.Feed(Showing("CPDLC"), 1000 + Repeat - 1));
        Assert.Equal("PFD CPDLC: flashing", pfd.Feed(Showing("CPDLC"), 1000 + Repeat));
        Assert.Equal("PFD CPDLC: flashing", pfd.Feed(Showing("CPDLC"), 1000 + 2 * Repeat));
        Assert.Equal("PFD CPDLC: off", pfd.Feed(Showing(""), 1000 + 2 * Repeat + 1000));
        Assert.Null(pfd.Feed(Showing(""), 1000 + 9 * Repeat));
    }

    [Fact]
    public void TheWordIsTheIndicatorsOwn()
    {
        foreach (string word in new[] { "MSG", "ACARS", "SOMETHING NEW" })
        {
            var pfd = new C680MessageIndicator();
            Assert.Equal($"PFD {word}: flashing", pfd.Feed(Showing(word), 0));
            Assert.Equal($"PFD {word}: off", pfd.Feed(Showing(""), 1000));
        }
    }

    [Fact]
    public void AnotherKindTakingTheCornerIsSaidAtOnce()
    {
        var pfd = new C680MessageIndicator();
        Assert.Equal("PFD ACARS: flashing", pfd.Feed(Showing("ACARS"), 0));
        Assert.Equal("PFD CPDLC: flashing", pfd.Feed(Showing("CPDLC"), 1000));
        Assert.Null(pfd.Feed(Showing("CPDLC"), 2000));
    }

    [Fact]
    public void AnIndicatorAlreadyFlashingWhenBlindAssistStartsIsSaid()
    {
        var pfd = new C680MessageIndicator();
        Assert.Equal("PFD CPDLC: flashing", pfd.Feed(Showing("CPDLC"), 0));
    }

    [Fact]
    public void AnUnreadableReplyChangesNothing()
    {
        var pfd = new C680MessageIndicator();
        Assert.Equal("PFD CPDLC: flashing", pfd.Feed(Showing("CPDLC"), 0));
        Assert.Null(pfd.Feed("", 1000));
        Assert.Null(pfd.Feed("{\"ok\":false,\"error\":\"x\"}", 2000));
        Assert.Null(pfd.Feed("not json", 3000));
        Assert.Null(pfd.Feed("{\"ok\":true}", 4000));
        Assert.Equal("PFD CPDLC: flashing", pfd.Feed(Showing("CPDLC"), Repeat));
    }

    [Fact]
    public void AResetForgetsTheIndicatorWithoutSayingItWentOff()
    {
        var pfd = new C680MessageIndicator();
        Assert.Equal("PFD CPDLC: flashing", pfd.Feed(Showing("CPDLC"), 0));
        pfd.Reset();
        Assert.Null(pfd.Feed(Showing(""), 1000));
    }

    [Fact]
    public void TheLinesHaveTheirOwnMonitorRow()
    {
        var v = new SkywardC680Definition().GetVariables();
        Assert.Equal("PFD Message Indicator", v[SkywardC680Definition.MessageIndicatorKey].DisplayName);
        Assert.True(v[SkywardC680Definition.MessageIndicatorKey].IsAnnounced);
        Assert.False(v[SkywardC680Definition.MessageIndicatorKey].ExcludeFromMonitorManager);
    }
}
