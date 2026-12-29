using MSFSBlindAssist.Services.Gsx.Remote;

namespace MSFSBlindAssist.Tests;

/// <summary>One passenger milestone is said once, whichever of GSX's two sources brings it first ([GSX-26]).</summary>
public class GsxPassengerCountTests
{
    private static readonly DateTime T0 = new(2026, 12, 24, 15, 2, 31, 803, DateTimeKind.Utc);

    [Theory]
    [InlineData("100/286 passengers deboarded", "pax 100 of 286.")]   // gsx.log 15:02:31.803 and .072
    [InlineData("pax 100 of 286.", "100/286 passengers deboarded")]
    [InlineData("130/286 passengers boarded", "pax 130 of 286.")]     // a350_speech.log 11:45:50.752 and 51.502
    public void The_second_of_the_two_is_not_said(string first, string second)
    {
        var said = new GsxPassengerCount();
        Assert.False(said.JustSaidByTheOther(first, T0));
        Assert.True(said.JustSaidByTheOther(second, T0.AddSeconds(0.9)));
    }

    [Fact]
    public void Nothing_else_is_lost()
    {
        var said = new GsxPassengerCount();
        Assert.False(said.JustSaidByTheOther("100/286 passengers deboarded", T0));
        Assert.False(said.JustSaidByTheOther("pax 101 of 286.", T0.AddSeconds(0.3)));        // another count
        Assert.False(said.JustSaidByTheOther("pax 101 of 290.", T0.AddSeconds(0.6)));        // another total
        Assert.False(said.JustSaidByTheOther("bags 40 percent.", T0.AddSeconds(0.7)));
        Assert.False(said.JustSaidByTheOther("Deboarding passengers now", T0.AddSeconds(0.8)));
        Assert.False(said.JustSaidByTheOther("101/290 passengers deboarded", T0.AddSeconds(30)));   // much later
        Assert.False(said.JustSaidByTheOther("101/290 passengers deboarded", T0.AddSeconds(31)));   // same source: the banner's own rules judge it
    }
}
