using System.Globalization;
using MSFSBlindAssist.FirstOfficer.DA40;
using Xunit;
using Act = MSFSBlindAssist.FirstOfficer.DA40.DA40FuelTransfer.Act;

namespace MSFSBlindAssist.Tests.FirstOfficer.DA40;

/// <summary>The NG's automatic fuel transfer (FOD-9): what it starts, what it stops, and whose hand wins.</summary>
public class DA40FuelTransferTests
{
    private static DA40FuelTransfer.Sample S(double main, double aux, bool on, double agl = 4000, bool ground = false, bool engine = true)
        => new(ground, agl, engine, main, aux, on ? 1 : 0);

    /// <summary>Started, and the switch seen on.</summary>
    private static DA40FuelTransfer Running()
    {
        var t = new DA40FuelTransfer();
        Assert.Equal(Act.On, t.Feed(S(8, 14, false), true));
        Assert.Equal(Act.None, t.Feed(S(8, 14, true), true));
        return t;
    }

    [Fact]
    public void It_starts_at_six_gallons_and_stops_when_even()
    {
        var t = new DA40FuelTransfer();
        Assert.Equal(Act.None, t.Feed(S(8.1, 14, false), true));
        Assert.Equal(Act.On, t.Feed(S(8, 14, false), true));
        Assert.Equal(Act.None, t.Feed(S(8, 14, false), true));      // the cache is a second behind the write
        Assert.Equal(Act.None, t.Feed(S(10.9, 11.1, true), true));
        Assert.Equal(Act.Off, t.Feed(S(11, 11, true), true));
        Assert.Equal(Act.None, t.Feed(S(11, 11, true), true));      // and is said once
    }

    [Theory]
    [InlineData(0, true, true)]        // on the ground
    [InlineData(1400, false, true)]    // the approach has it off
    [InlineData(4000, false, false)]   // engine stopped
    [InlineData(double.NaN, false, true)]
    public void It_starts_only_in_flight_with_the_engine_running(double agl, bool ground, bool engine)
        => Assert.Equal(Act.None, new DA40FuelTransfer().Feed(S(6, 14, false, agl, ground, engine), true));

    [Fact]
    public void Off_or_with_a_full_main_it_starts_nothing()
    {
        var t = new DA40FuelTransfer();
        Assert.Equal(Act.None, t.Feed(S(6, 14, false), false));
        Assert.Equal(Act.None, t.Feed(S(13, 19.5, false), true));
        Assert.Equal(Act.None, t.Feed(S(double.NaN, 14, false), true));
    }

    [Theory]
    [InlineData(1400, false, true, true)]    // down on the approach
    [InlineData(0, true, true, true)]
    [InlineData(4000, false, false, true)]
    [InlineData(4000, false, true, false)]   // the setting switched off: never left running unwatched
    public void What_it_started_it_stops(double agl, bool ground, bool engine, bool act)
        => Assert.Equal(Act.Off, Running().Feed(S(9, 13, true, agl, ground, engine), act));

    [Fact]
    public void A_transfer_the_pilot_started_is_left_alone()
    {
        var t = new DA40FuelTransfer();
        Assert.Equal(Act.None, t.Feed(S(8, 14, true), true));
        Assert.Equal(Act.None, t.Feed(S(12, 10, true), true));
    }

    [Fact]
    public void Switched_off_by_the_pilot_it_stays_off_until_the_tanks_have_come_back()
    {
        var t = Running();
        Assert.Equal(Act.None, t.Feed(S(8, 14, false), true));
        Assert.Equal(Act.None, t.Feed(S(7, 14, false), true));
        Assert.Equal(Act.None, t.Feed(S(9, 13, false), true));      // back under six: armed again
        Assert.Equal(Act.On, t.Feed(S(7, 13, false), true));
    }

    [Fact]
    public void A_write_that_does_not_take_is_not_repeated()
    {
        var t = new DA40FuelTransfer();
        Assert.Equal(Act.On, t.Feed(S(8, 14, false), true));
        var after = Enumerable.Range(0, 30).Select(_ => t.Feed(S(8, 14, false), true)).ToList();
        Assert.Equal(Act.Failed, Assert.Single(after, a => a != Act.None));      // "Fuel transfer on" was said: taken back, once
    }

    [Fact]
    public void Switched_off_by_the_pilot_is_no_failure()
    {
        var t = Running();
        for (int i = 0; i < 10; i++) Assert.Equal(Act.None, t.Feed(S(8, 14, false), true));
    }

    [Fact]
    public void The_words()
    {
        var was = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("sv-SE");
            Assert.Equal("Auxiliary tank 6 gallons over the main. Fuel transfer on.", DA40FuelTransfer.OnWords(8, 14.1));
            Assert.Equal("Tanks even. Fuel transfer off.", DA40FuelTransfer.OffWords(11, 11));
            Assert.Equal("Fuel transfer off.", DA40FuelTransfer.OffWords(9, 13));
        }
        finally { CultureInfo.CurrentCulture = was; }
    }
}
