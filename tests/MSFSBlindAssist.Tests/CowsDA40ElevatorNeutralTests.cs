using MSFSBlindAssist.Aircraft.DA40;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// ⚠️ Never subtract a "neutral" from the elevator readout (DA40F-7): it could announce "centred"
/// over a deflected surface, which is what the surface reading exists to catch.
///
/// The model's own chain does carry one: ELEVATOR_ANG_TOT = stick + ELEVATOR_MATH_NEUTRAL, 4
/// degrees of 30, so 13.3 percent with the stick centred. But the readout reads the stock
/// `ELEVATOR POSITION` SimVar, which has not been shown to follow that chain. Measured on an A380,
/// it is a pass-through of the axis: identical to `YOKE Y POSITION` to every digit
/// (0.09099859930574894, an off-centre elevator axis) while the aileron read -1.3e-7 and the rudder
/// 6.3e-6.
///
/// So the surface reads as it reads, and the stick is named beside it when the two disagree, which
/// tells the two causes apart: a jam moves the stick and not the surface, an off-centre axis moves
/// both.
/// </summary>
public class CowsDA40ElevatorNeutralTests
{
    private static string Say(DA40Variant v, string key, double value)
    {
        var def = new CowsDA40Definition(v);
        Assert.True(def.TryGetDisplayOverride(key, value, out string text), $"{key} has no override");
        return text;
    }

    [Fact]
    public void TheSurfaceIsReportedAsItReadsWithNothingSubtracted()
    {
        // ⚠️ The model's own neutral, 4 of 30 degrees. If a pilot's axis really is sitting here,
        // calling it centred would tell them their controls are fine while the surface is
        // deflected.
        string text = Say(DA40Variant.NG, "DA40_CTL_ELEVATOR", 4.0 / 30.0);
        Assert.NotEqual("centred", text);
        Assert.Contains("13 percent nose up", text);
    }

    [Fact]
    public void TheA380ReadingWouldBeReportedToo()
    {
        // The value measured live on the A380.
        Assert.Contains("9 percent nose up",
            Say(DA40Variant.NG, "DA40_CTL_ELEVATOR", 0.09099859930574894));
    }

    [Fact]
    public void AGenuinelyCentredSurfaceStillReadsCentred()
    {
        Assert.Equal("centred", Say(DA40Variant.NG, "DA40_CTL_ELEVATOR", 0.0));
    }

    [Fact]
    public void FullNoseUpIsStillFullNoseUp()
    {
        Assert.Contains("nose up", Say(DA40Variant.NG, "DA40_CTL_ELEVATOR", 1.0));
        Assert.Contains("at the stop", Say(DA40Variant.NG, "DA40_CTL_ELEVATOR", 1.0));
    }

    [Fact]
    public void FullNoseDownIsStillFullNoseDown()
    {
        Assert.Contains("nose down", Say(DA40Variant.NG, "DA40_CTL_ELEVATOR", -1.0));
        Assert.Contains("at the stop", Say(DA40Variant.NG, "DA40_CTL_ELEVATOR", -1.0));
    }

    [Fact]
    public void ASmallNoseDownIsNoseDownRatherThanAScaledNoseUp()
    {
        // With a 13.3 percent bias subtracted, a real nose-up deflection of 5 percent would be
        // announced as nose down.
        Assert.Contains("nose up", Say(DA40Variant.NG, "DA40_CTL_ELEVATOR", 0.05));
        Assert.Contains("nose down", Say(DA40Variant.NG, "DA40_CTL_ELEVATOR", -0.05));
    }

    [Fact]
    public void BothVariantsReportTheSameWayBecauseNeitherIsBiased()
    {
        Assert.Equal(Say(DA40Variant.NG, "DA40_CTL_ELEVATOR", 0.20),
                     Say(DA40Variant.XLS, "DA40_CTL_ELEVATOR", 0.20));
    }

    [Fact]
    public void AileronAndRudderAreUnchangedAndAlwaysWere()
    {
        Assert.Equal("centred", Say(DA40Variant.NG, "DA40_CTL_AILERON", 0.0));
        Assert.Equal("centred", Say(DA40Variant.NG, "DA40_CTL_RUDDER", 0.0));
        Assert.Contains("right wing down", Say(DA40Variant.NG, "DA40_CTL_AILERON", 0.5));
        Assert.Contains("left", Say(DA40Variant.NG, "DA40_CTL_RUDDER", -0.5));
    }
}
