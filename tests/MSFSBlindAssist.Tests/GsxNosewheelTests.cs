using System.Globalization;
using MSFSBlindAssist.Services.Gsx;

namespace MSFSBlindAssist.Tests;

/// <summary>How far the nosewheel sits ahead of the aircraft datum: gsx.cfg, then flight_model.cfg, then the type table.</summary>
public class GsxNosewheelTests
{
    private static string[] Lines(string text) => text.Split('\n');

    private static void InCulture(string name, Action body)
    {
        CultureInfo saved = CultureInfo.CurrentCulture;
        try { CultureInfo.CurrentCulture = new CultureInfo(name); body(); }
        finally { CultureInfo.CurrentCulture = saved; }
    }

    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void Both_files_are_read_in_the_invariant_culture(string culture) => InCulture(culture, () =>
    {
        Assert.Equal(24.22, GsxNosewheel.ParseGsxCfg(Lines("[aircraft]\nicaotype = A359\nnosegear = 24.22\n[exit1]\npos = -2.72 22.01 0.64 7.00")));
        Assert.Equal(24.22, GsxNosewheel.ParseFlightModel(Lines("[CONTACT_POINTS]\npoint.0 = 1, 79.46, 0, -15.90, 1500"))!.Value, 0.01);
    });

    [Theory]
    [InlineData("[aircraft]\nicaotype = A359")]                 // not there
    [InlineData("[aircraft]\nnosegear = 0")]                    // never filled in
    [InlineData("[aircraft]\nnosegear = abc")]
    [InlineData("[exit1]\nnosegear = 24.22")]                   // another section's
    public void A_gsx_cfg_without_a_usable_nosegear_gives_nothing(string text)
        => Assert.Null(GsxNosewheel.ParseGsxCfg(Lines(text)));

    [Fact]
    public void The_msfs_2024_contact_point_form_is_read()
        => Assert.Equal(26.73, GsxNosewheel.ParseFlightModel(Lines(
            "[CONTACT_POINTS]\n" +
            "point.0 = Name:Wheel_Central#Properties:1, 87.7,   0, -13.79,  1500, 0, 1.791 ; nose\n" +
            "point.1 = Name:Wheel_Left#Properties:1,-14.7, -18.0, -15.1, 1500\n" +
            "point.3= Name:Nose#Properties:2, 95.3,    0,  -3.5, 500"))!.Value, 0.01);

    [Fact]
    public void The_datum_offset_of_the_flight_model_is_added()
        => Assert.Equal(6.10, GsxNosewheel.ParseFlightModel(Lines(
            "[WEIGHT_AND_BALANCE]\nreference_datum_position = 10.0, 0, 0\n[CONTACT_POINTS]\npoint.0 = 1, 10.0, 0, -5"))!.Value, 0.01);

    [Theory]
    [InlineData("[CONTACT_POINTS]\npoint.0 = 1, 3.0, -6.0, -5\npoint.1 = 1, 3.0, 6.0, -5\npoint.2 = 1, -18.0, 0, -2")] // a tail wheel
    [InlineData("[CONTACT_POINTS]\npoint.0 = 2, 95.3, 0, -3.5")]   // a scrape point only
    [InlineData("[WEIGHT_AND_BALANCE]\nreference_datum_position = 0,0,0")]
    public void A_flight_model_without_a_nosewheel_gives_nothing(string text)
        => Assert.Null(GsxNosewheel.ParseFlightModel(Lines(text)));

    [Theory] // the cfg value of the aircraft that ship one; the fallback must never put the stop further in
    [InlineData("A320", 8.44)]
    [InlineData("A359", 24.22)]
    [InlineData("A35K", 28.09)]
    [InlineData("B77L", 21.40)]
    [InlineData("B77W", 26.70)]
    public void The_type_table_errs_short_by_a_few_metres_at_most(string icao, double real)
        => Assert.InRange(GsxNosewheel.TypeFallback(icao)!.Value - real, 0.0, 4.0);

    [Theory]
    [InlineData("A380", "A388")]   // what the FlyByWire A380X reports
    [InlineData("MD11F", "MD11")]  // what the TFDi MD-11 freighter reports
    [InlineData(" a359 ", "A359")]
    [InlineData("A359 ULR", "A359")]  // the A350-900 ULR's aircraft.cfg
    [InlineData(null, "")]
    public void Designators_the_simulator_spells_differently_are_mapped(string? reported, string expected)
        => Assert.Equal(expected, GsxNosewheel.CanonicalIcao(reported));

    [Fact]
    public void An_unknown_type_has_no_fallback()
    {
        // Types without a profile of their own among the measured ones, between their neighbours' figures.
        Assert.InRange(GsxNosewheel.TypeFallback("B78X")!.Value, 25.0, 28.88);
        Assert.InRange(GsxNosewheel.TypeFallback("BCS1")!.Value, 11.0, 13.1);
        Assert.InRange(GsxNosewheel.TypeFallback("BCS3")!.Value, 13.0, 15.3);
        Assert.InRange(GsxNosewheel.TypeFallback("CRJ7")!.Value, 12.5, 15.01);
        Assert.InRange(GsxNosewheel.TypeFallback("CRJX")!.Value, 16.5, 18.80);
        Assert.InRange(GsxNosewheel.TypeFallback("AT45")!.Value, 7.0, 8.78);
        Assert.InRange(GsxNosewheel.TypeFallback("B463")!.Value, 11.0, 12.52);
        Assert.Equal(GsxNosewheel.TypeFallback("A306"), GsxNosewheel.TypeFallback("A3ST"));   // the A300-600's landing gear
        Assert.Null(GsxNosewheel.TypeFallback("ZZZZ"));
        Assert.Null(GsxNosewheel.TypeFallback(null));
        Assert.Equal(GsxNosewheel.TypeFallback("A388"), GsxNosewheel.TypeFallback("A380"));
    }
}
