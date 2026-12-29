using MSFSBlindAssist.Aircraft.DA40;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>Ctrl+B on the DA40: one field per altimeter, a Set button each, and Set all.</summary>
public class CowsDA40BaroSetTests
{
    /// <summary>
    /// ⚠️ The standby's own Set button wrote nothing: the main field was parsed first and an
    /// empty main returned before the standby was ever read.
    /// </summary>
    [Fact]
    public void TheStandbySetButtonSetsTheStandbyAloneEvenWithTheMainEmpty()
    {
        var plan = CowsDA40Definition.PlanBaroSet(1, "", "29.92");

        Assert.NotNull(plan);
        Assert.Null(plan!.Value.MainInHg);
        Assert.Equal(29.92, plan.Value.StbyInHg!.Value, 2);
    }

    [Fact]
    public void TheMainSetButtonSetsTheMainAlone()
    {
        var plan = CowsDA40Definition.PlanBaroSet(0, "1013", "garbage");

        Assert.Equal(29.91, plan!.Value.MainInHg!.Value, 2);
        Assert.Null(plan.Value.StbyInHg);
    }

    [Fact]
    public void SetAllSetsEachToItsOwnValue()
    {
        var plan = CowsDA40Definition.PlanBaroSet(-1, "30.12", "1013");

        Assert.Equal(30.12, plan!.Value.MainInHg!.Value, 2);
        Assert.Equal(29.91, plan.Value.StbyInHg!.Value, 2);
    }

    [Fact]
    public void NothingReadableSetsNothing()
        => Assert.Null(CowsDA40Definition.PlanBaroSet(1, "29.92", ""));

    /// <summary>CORE-17: a decimal comma is a decimal, on any Windows culture.</summary>
    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void ADecimalCommaIsAccepted(string culture)
    {
        var before = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo(culture);

            Assert.True(CowsDA40Definition.ValidateBaroEntry("29,92").isValid);
            Assert.True(CowsDA40Definition.ValidateBaroEntry("29.92").isValid);
            var plan = CowsDA40Definition.PlanBaroSet(-1, "29,92", "1013,25");
            Assert.Equal(29.92, plan!.Value.MainInHg!.Value, 2);
            Assert.Equal(29.92, plan.Value.StbyInHg!.Value, 2);

            Assert.True(CowsDA40Definition.TryParseApValue("90,5", 0, 360, out double heading));
            Assert.Equal(90.5, heading);
            Assert.False(CowsDA40Definition.TryParseApValue("361", 0, 360, out _));
            Assert.True(CowsDA40Definition.TryParseApValue("-500", -3000, 1500, out double vs));
            Assert.Equal(-500, vs);
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = before; }
    }

    /// <summary>
    /// A knob turned one click and back inside the settle: the queued click is stale, and spoken it
    /// would name a setting the altimeter no longer has.
    /// </summary>
    [Theory]
    [InlineData("DA40_G1000_BARO")]
    [InlineData("DA40_STBY_ALTIMETER_SET")]
    public void ASubscaleBackWhereItWasHasNothingQueued(string key)
    {
        var def = new CowsDA40Definition(DA40Variant.NG);
        Assert.False(def.StageBaroValue(key, 29.92));   // the first reading is the baseline
        Assert.True(def.StageBaroValue(key, 29.93));
        Assert.Equal(29.93, def.PendingBaroValue(key));

        Assert.False(def.StageBaroValue(key, 29.92));
        Assert.Null(def.PendingBaroValue(key));
    }
}
