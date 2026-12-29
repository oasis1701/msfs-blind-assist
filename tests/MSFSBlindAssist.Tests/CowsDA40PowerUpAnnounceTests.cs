using MSFSBlindAssist.Aircraft.DA40;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// Turning the electric master on reads back the bus voltages. Every consequence of that switch
/// is a NUMBER, and numbers are silent by the house rule, so without the read-back a blind pilot
/// gets only the switch POSITION, which says nothing about whether power reached anything. On
/// this aeroplane the master can be on over a dead bus (pulled breaker, flat battery, the
/// essential-bus switch isolating the main bus).
///
/// The read-back reports what the buses came up at. It never says what a reading MEANS.
/// </summary>
public class CowsDA40PowerUpAnnounceTests
{
    [Fact]
    public void PoweredUpNamesWhatTheBusesCameUpAt()
    {
        Assert.Equal("main bus 24.1 volts, essential 24.1, battery 24.0.",
            CowsDA40Definition.ComposeBusState(true, 24.1, 24.1, 24.0));
    }

    [Fact]
    public void ADeadBusIsNamedAsZeroAndNeverSoftened()
    {
        // ⚠️ The reading that matters most. An "electrical normal" summary would hide exactly
        // this, and a pilot would be left with a master reading On over a bus with nothing on
        // it - the state the whole read-back exists to expose.
        string text = CowsDA40Definition.ComposeBusState(true, 0.0, 24.1, 24.0);
        Assert.Contains("main bus 0.0 volts", text);
    }

    [Fact]
    public void ItNeverExplainsWhatAReadingMeans()
    {
        // An announcement reports the aeroplane, it does not coach (DA40-8). A zero
        // bus must not gain "avionics will not power" or any other consequence clause.
        string text = CowsDA40Definition.ComposeBusState(true, 0.0, 0.0, 24.0);
        foreach (string coaching in new[] { "will not", "cannot", "check", "should", "unable" })
            Assert.DoesNotContain(coaching, text, System.StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void SwitchingOffSaysNothingBecauseTheSwitchAlreadyDid()
    {
        // The buses going dead is the expected consequence of switching off; repeating it is
        // noise, and the switch's own announcement already carried the news.
        Assert.Equal("", CowsDA40Definition.ComposeBusState(false, 0.0, 0.0, 24.0));
    }

    [Fact]
    public void NothingCachedYetIsSilentRatherThanInvented()
    {
        // The first master-on of a session can land before the batch has delivered a single
        // voltage. Silence beats a made-up reading.
        Assert.Equal("", CowsDA40Definition.ComposeBusState(true, null, null, null));
    }

    [Fact]
    public void APartialReadNamesOnlyWhatItHas()
    {
        Assert.Equal("main bus 24.1 volts.",
            CowsDA40Definition.ComposeBusState(true, 24.1, null, null));
    }

    [Fact]
    public void TheThreeBusVoltagesAreBatchEligibleOrTheReadBackHasNothingToRead()
    {
        // ⚠️ Batch membership is Continuous AND IsAnnounced AND not ExcludeFromBatch. Without
        // all three the cache is empty, ComposeBusState gets three nulls, and the whole
        // announcement silently degrades to nothing.
        var def = new CowsDA40Definition(DA40Variant.NG);
        var vars = def.GetVariables();

        foreach (string key in new[]
        {
            "DA40_ELEC_BUS_MAIN_VOLT", "DA40_ELEC_BUS_ESS_VOLT", "DA40_ELEC_BUS_BATT_VOLT"
        })
        {
            Assert.True(vars.ContainsKey(key), $"{key} is not defined");
            var d = vars[key];
            Assert.Equal(MSFSBlindAssist.SimConnect.UpdateFrequency.Continuous, d.UpdateFrequency);
            Assert.True(d.IsAnnounced, $"{key} must be IsAnnounced to reach the batch cache");
            Assert.False(d.ExcludeFromBatch, $"{key} must not be excluded from the batch");
        }
    }

    /// <summary>
    /// ⚠️ The first batch after a connect delivers the master as it stands. Arming the
    /// read-back on it would speak the bus voltages over the connect announcements for a
    /// switch nobody touched.
    /// </summary>
    [Fact]
    public void TheFirstReadingOfTheMasterIsNotAFlickOfTheSwitch()
    {
        var seen = new System.Collections.Generic.Dictionary<string, bool>();

        Assert.False(CowsDA40Definition.PowerSwitchMoved(seen, "DA40_ELEC_MASTER_BATTERY", 1));
        Assert.False(CowsDA40Definition.PowerSwitchMoved(seen, "DA40_ELEC_MASTER_BATTERY", 1));
        Assert.True(CowsDA40Definition.PowerSwitchMoved(seen, "DA40_ELEC_MASTER_BATTERY", 0));
        Assert.True(CowsDA40Definition.PowerSwitchMoved(seen, "DA40_ELEC_MASTER_BATTERY", 1));
    }

    // A bus that dies with the master on must speak (DA40F-16): a flat battery under the NG's
    // starter takes the buses from 23 V to 0 and the PFD dark, which a sighted pilot sees at
    // once. A crank's ordinary dip to about 20 V is not a collapse.
    [Theory]
    [InlineData(25.3, 0.2, true)]     // dead
    [InlineData(0.2, 24.8, true)]     // back
    [InlineData(25.3, 20.5, false)]   // a crank's dip
    [InlineData(0.0, 0.2, false)]     // still dead
    [InlineData(24.0, 24.5, false)]
    public void ABusDyingOrComingBackIsAChange(double was, double now, bool changed)
        => Assert.Equal(changed, CowsDA40Definition.BusCollapsedOrRestored(was, now));

    [Fact]
    public void AFirstReadingIsNeverACollapse()
        => Assert.False(CowsDA40Definition.BusCollapsedOrRestored(null, 0));
}
