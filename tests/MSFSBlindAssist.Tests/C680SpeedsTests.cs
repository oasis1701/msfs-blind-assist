using System.Globalization;
using MSFSBlindAssist.Aircraft.Citation680;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The Sovereign+'s speed keys: Shift+1 and Shift+4 from the G3000's V-speed settings (the MFD agent's speeds()),
/// the weight in the avionics' unit, Shift+5 from the PFD's own low-speed bands (the PFD agent's speedBands()),
/// and Shift+A/H/S/V with their FMA row.
/// </summary>
public class C680SpeedsTests
{
    // The groups as the live MFD gave them on 2026-12-11 (MSFS 2020, package 1.0.7), defaults from PANEL.XML.
    private static string Reply(string unit = "kilograms", string takeoff = "", string landing = "")
        => "{\"ok\":true,\"unit\":\"" + unit + "\",\"groups\":["
           + "{\"type\":\"Takeoff\",\"speeds\":["
           + Speed("1", "V1", 110, takeoff) + "," + Speed("r", "Vr", 113, takeoff) + "," + Speed("2", "V2", 121, takeoff) + "," + Speed("fto", "Vfto", 185, "") + "]},"
           + "{\"type\":\"Landing\",\"speeds\":[" + Speed("app", "Vapp", 117, landing) + "," + Speed("ref", "Vref", 110, landing) + "]},"
           + "{\"type\":\"Configuration\",\"speeds\":[" + Speed("f1", "Vf1", 250, "") + "]}]}";

    // A speed; `set` "fms:NAME=V,..." or "user:NAME=V,..." gives it an FMS or user value.
    private static string Speed(string name, string label, int def, string set)
    {
        int user = -1, fms = -1;
        foreach (var part in set.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var (kind, rest) = (part.Split(':')[0], part.Split(':')[1]);
            foreach (var kv in rest.Split(','))
                if (kv.Split('=')[0] == name)
                {
                    int v = int.Parse(kv.Split('=')[1], CultureInfo.InvariantCulture);
                    if (kind == "fms") fms = v; else user = v;
                }
        }
        // Invariant: sv-SE writes -1 with a Unicode minus, which is not JSON.
        return FormattableString.Invariant($"{{\"name\":\"{name}\",\"label\":\"{label}\",\"def\":{def},\"user\":{user},\"fms\":{fms}}}");
    }

    [Fact]
    public void LandingSpeedsAreTheAcceptedOnesTheFmsSet()
        // The 2026-12-11 case: the Landing Data accepted 104 / 111; the vendor's TOLD L:vars later read 101 / 108.
        => Assert.Equal("Vapp 111, Vref 104 knots",
            C680Speeds.ComposeLanding(C680SpeedsReading.Parse(Reply(landing: "fms:ref=104,app=111")), 24155));

    [Fact]
    public void AUserValueWinsOverTheFmsValueAsOnThePfdBug()
        => Assert.Equal("Vapp 115, Vref 104 knots",
            C680Speeds.ComposeLanding(C680SpeedsReading.Parse(Reply(landing: "fms:ref=104,app=111;user:app=115")), 24155));

    [Fact]
    public void TakeoffSpeedsSetSayAnUnsetOneWithItsDefault()
        => Assert.Equal("V1 100, Vr 106, V2 115 knots. Vfto not set, default 185",
            C680Speeds.ComposeTakeoff(C680SpeedsReading.Parse(Reply(takeoff: "fms:1=100,r=106,2=115")), 26061));

    [Fact]
    public void NoneSetGivesTheEstimateInTheAvionicsWeightUnit()
    {
        // 110 * sqrt(24155 / 27575) = 102.95; 117 * the same = 109.5 → 110. 24155 lb = 10957 kg.
        Assert.Equal("Landing speeds not set. Estimate: Vapp 110, Vref 103 knots, estimated at 10957 kilograms",
            C680Speeds.ComposeLanding(C680SpeedsReading.Parse(Reply("kilograms")), 24155));
        Assert.Equal("Landing speeds not set. Estimate: Vapp 110, Vref 103 knots, estimated at 24155 pounds",
            C680Speeds.ComposeLanding(C680SpeedsReading.Parse(Reply("pounds")), 24155));
    }

    [Fact]
    public void AnUnreadUnitSaysPounds()
        => Assert.EndsWith("estimated at 24155 pounds", C680Speeds.ComposeLanding(C680SpeedsReading.Parse(Reply("")), 24155));

    [Fact]
    public void NoWeightGivesTheDefaultsAtReferenceWeight()
        => Assert.Equal("Takeoff speeds not set. Estimate: V1 110, Vr 113, V2 121, Vfto 185 knots at reference weight",
            C680Speeds.ComposeTakeoff(C680SpeedsReading.Parse(Reply()), null));

    [Fact]
    public void AnUnreadMfdSaysSoWithNoEstimate()
    {
        Assert.Equal("Takeoff speeds not available: the MFD is not read", C680Speeds.ComposeTakeoff(C680SpeedsReading.Parse(""), 24155));
        Assert.Equal("Landing speeds not available: the MFD is not read", C680Speeds.ComposeLanding(C680SpeedsReading.Parse("{\"ok\":false,\"error\":\"no wtg3000-mfd\"}"), 24155));
        Assert.Null(C680SpeedsReading.Parse("not json"));
    }

    [Fact]
    public void SpeedsAndWeightsReadTheSameOnACommaDecimalPc()
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            foreach (var name in new[] { "de-DE", "sv-SE" })
            {
                CultureInfo.CurrentCulture = new CultureInfo(name);
                Assert.Equal("Vapp 111, Vref 104 knots",
                    C680Speeds.ComposeLanding(C680SpeedsReading.Parse(Reply(landing: "fms:ref=104,app=111")), 24155.4));
                Assert.EndsWith("estimated at 10957 kilograms", C680Speeds.ComposeLanding(C680SpeedsReading.Parse(Reply()), 24155.4));
                Assert.Equal("24155 pounds", C680Speeds.Weight(24155.4, C680WeightUnit.Pounds));
                Assert.Equal("Low speed: amber 113, red 100", C680SpeedBands.Compose(Bands(112.6, 99.5)));
            }
        }
        finally { CultureInfo.CurrentCulture = before; }
    }

    // The PFD agent's reply, as speedBands() gives it in flight: the yellow band 0.9 → 0.7, the red 40 → 0.9, the barber pole.
    private static string Bands(double amberTop, double redTop)
        => FormattableString.Invariant($"{{\"ok\":true,\"coef\":11000,\"onGround\":false,\"failed\":false,\"bands\":[")
           + FormattableString.Invariant($"{{\"color\":\"Yellow\",\"min\":{redTop},\"max\":{amberTop}}},")
           + FormattableString.Invariant($"{{\"color\":\"Red\",\"min\":40,\"max\":{redTop}}},")
           + "{\"color\":\"BarberPole\",\"min\":null,\"max\":999}]}";

    [Fact]
    public void LowSpeedSaysTheTopOfEachBandAmberFirst()
        => Assert.Equal("Low speed: amber 112, red 99", C680SpeedBands.Compose(Bands(112.2, 98.9)));

    [Fact]
    public void OnTheGroundThePfdDrawsNoAoaBand()
        => Assert.Equal("Low speed bands not shown on the ground", C680SpeedBands.Compose(
            "{\"ok\":true,\"coef\":null,\"onGround\":true,\"failed\":false,\"bands\":[{\"color\":\"Yellow\",\"min\":null,\"max\":null},{\"color\":\"Red\",\"min\":40,\"max\":null}]}"));

    [Fact]
    public void FailedAoaDataSaysSo()
        => Assert.Equal("Low speed bands not shown: the angle of attack data has failed", C680SpeedBands.Compose(
            "{\"ok\":true,\"coef\":null,\"onGround\":false,\"failed\":true,\"bands\":[{\"color\":\"Red\",\"min\":40,\"max\":null}]}"));

    [Fact]
    public void AnUnreadPfdSaysSoWithNoEstimate()
    {
        Assert.Equal("Low speed bands not available: the PFD is not read", C680SpeedBands.Compose(""));
        Assert.Equal("Low speed bands not available: the PFD is not read", C680SpeedBands.Compose("{\"ok\":false,\"error\":\"no PFD AoA data\"}"));
    }

    [Fact]
    public void ATargetReadoutCarriesItsFmaRow()
    {
        var fma = new C680FmaReading("SPD", "", "FMS", "LOC", "VPATH", "ALTV", "GS", false);
        Assert.Equal("Heading bug 270 degrees. Lateral: FMS, LOC armed", C680FmaSpeech.WithMode("Heading bug 270 degrees", fma, C680FmaSpeech.LateralRow));
        Assert.Equal("Altitude preselect 15000 feet. Vertical: VPATH, ALTV armed, GS armed",
            C680FmaSpeech.WithMode("Altitude preselect 15000 feet", fma, C680FmaSpeech.VerticalRow));
        Assert.Equal("Speed target: 250 knots, Manual. Autothrottle: SPD",
            C680FmaSpeech.WithMode(C680PfdReadout.SpeedTarget(false, null, 250, true), fma, C680FmaSpeech.AutothrottleRow));
        Assert.Equal("Vertical speed target 1500 feet per minute. FMA not available",
            C680FmaSpeech.WithMode("Vertical speed target 1500 feet per minute", null, C680FmaSpeech.VerticalRow));
    }

    [Fact]
    public void TheFmaRowsAreTheTargetReadoutsRows()
    {
        var fma = new C680FmaReading("SPD", "", "HDG", "", "ALTS", "", "", true);
        Assert.Equal(new[] { C680FmaSpeech.AutothrottleRow(fma), C680FmaSpeech.LateralRow(fma), C680FmaSpeech.VerticalRow(fma), "CWS" },
            C680FmaSpeech.Rows(fma));
    }

    [Fact]
    public void AMachTargetReadsInvariantOnACommaDecimalPc()
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("sv-SE");
            Assert.Equal("Speed target: Mach 0.72, FMS", C680PfdReadout.SpeedTarget(true, 0.72, 250, false));
        }
        finally { CultureInfo.CurrentCulture = before; }
    }
}
