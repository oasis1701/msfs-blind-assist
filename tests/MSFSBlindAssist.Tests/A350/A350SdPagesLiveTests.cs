using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

// Every SD page picked through the ECP's page row and captured live. Each reads as drawn; these pin one value or symbol of each, so a
// later change to the SD reader that loses a page shows here. The values: 2.0.0's captures on the ground with both engines at idle
// (plan v2-05 Task 1, v2_sd_*_engines). The symbols: each page's own tests (plan v2-05 Tasks 6 to 8), the shared rules in
// A350SdSymbolsV2Tests. In the non-parallel collection of the reads that feed the symbols' shared unread count.
[Collection("A350SdSymbolsState")]
public class A350SdPagesLiveTests
{
    [Theory]
    [InlineData("eng", 1, "Engine page", "Engine 1 oil quantity: 17.1 QT, green")]
    [InlineData("hyd", 2, "Hyd page", "Green system pressure: 5000 PSI, green")]
    [InlineData("elac", 4, "Elec AC page", "AC 1 A 115, green")]
    [InlineData("press", 7, "Press page", "Cabin altitude mode: AUTO, green")]
    [InlineData("fuel", 8, "Fuel page", "Center tank: 100 KG, green")]
    public void Each_sd_page_on_the_ground_reads_its_values(string page, double number, string title, string line)
    {
        var lines = A350SdText.Build(A350SdPageTests.Unit($"{page}_engines"), number).Split("\r\n");
        Assert.Equal(title, lines[0]);
        Assert.Contains(line, lines);
    }

    // In cruise: the owner's A350-1000 at FL340 (2026-12-20), each page picked on the ECAM control panel (CRUISE drawn by itself).
    [Theory]
    [InlineData("engine", 1, "Engine page", "Engine 1 N2: 88.4 %, green")]
    [InlineData("press", 7, "Press page", "Delta P: 7.8 PSI, green")]
    [InlineData("fuel", 8, "Fuel page", "Left tank: 21720 KG, green")]
    [InlineData("wheel", 12, "Wheel page", "Brake 12 temperature: 15 °C, green")]
    [InlineData("cruise", 13, "Cruise page", "Cabin altitude: 6820 FT, green")]
    public void Each_sd_page_in_cruise_reads_as_drawn(string page, double number, string title, string start)
    {
        var lines = A350SdText.Build(A350SdPageTests.Unit($"{page}_air"), number).Split("\r\n");
        Assert.Equal(title, lines[0]);
        Assert.Contains(lines, l => l.StartsWith(start, StringComparison.Ordinal));
    }

    // The A350-1000's WHEEL page: six-wheel bogies, twelve brakes in three rows (1 to 4, 5 to 8, 9 to 12, left to right) where the
    // -900 draws eight in two (1.2.8 read each temperature as a bare number). 2.0.0: v2_sd_wheel_1000_engines, the page
    // at pressure; the whole page and the owner's live captures are A350SdWheel1000PageTests'.
    [Fact]
    public void The_a350_1000s_wheel_page_names_all_twelve_brakes()
    {
        var lines = A350SdText.Build(A350SdPageTests.Unit("wheel_1000_engines"), 12).Split("\r\n");
        Assert.Equal("Wheel page", lines[0]);
        var expected = new[] { 180, 170, 180, 180, 185, 185, 180, 180, 170, 170, 175, 180 }
            .Select((t, i) => $"Brake {i + 1} temperature: {t} °C, green").ToArray();
        Assert.Equal(expected, lines.Where(l => l.StartsWith("Brake ", StringComparison.Ordinal) && l.Contains(" temperature: ", StringComparison.Ordinal)).ToArray());
        Assert.DoesNotContain(lines, l => System.Text.RegularExpressions.Regex.IsMatch(l, @"^\d+, green$"));
    }

    // With no gear door data (1.2.8: the stand, powered, on both variants) WHEEL drew an amber XX in each door's place: it read "XX XX,
    // amber", "XX, amber", "XX, amber", no door named, where every other page names its XX by its field.
    [Fact(Skip = "needs a 2.0.0 capture: WHEEL with no gear door data")]
    public void The_wheel_pages_gear_doors_without_data_are_named()
    {
        var lines = A350SdText.Build(A350SdPageTests.Unit("wheel_no_door_data"), 12).Split("\r\n");
        foreach (var door in new[] { "Nose gear door, left", "Nose gear door, right", "Left main gear door", "Right main gear door" })
            Assert.Contains($"{door}: XX, amber", lines);
        Assert.DoesNotContain(lines, l => l.StartsWith("XX", StringComparison.Ordinal));
    }

    // In flight the door page also draws CAB V/S (1.2.8: its label and unit in white and cyan, the value in green): it read as a bare "400".
    // 2.0.0 read its label alone (OTHH arrival, 2026-12-24). The page was captured at 0 only; a figure ends where 0 does, as on CRUISE.
    [Theory]
    [InlineData("0")]
    [InlineData("1700")]
    [InlineData("-400")]
    public void The_door_page_in_flight_names_the_cabin_vertical_speed(string figure)
    {
        var unit = A350SdPageTests.Unit("door_air");
        var drawn = unit with { Texts = unit.Texts.Select(t => t.Text == "0" && Math.Abs(t.Y - 713) < 1 ? t with { Text = figure } : t).ToList() };
        var lines = A350SdText.Build(drawn, 11).Split("\r\n");
        Assert.Contains($"Cabin vertical speed: {figure} FT/MIN, green", lines);
        Assert.DoesNotContain(lines, l => l.StartsWith("CAB V/S", StringComparison.Ordinal) || l.StartsWith($"{figure},", StringComparison.Ordinal));
    }

    // The page variable at STATUS while the draw shows another page (the variable reaching MSFSBA before the draw, or STATUS with nothing
    // to show: on 2.0.0 the key then leaves the page as it was): said as shown, and read as that page.
    [Fact]
    public void A_status_key_showing_another_page_reads_that_page()
    {
        var lines = A350SdText.Build(A350SdPageTests.Unit("wheel_engines"), 14).Split("\r\n");
        Assert.Equal("Status page, showing the Wheel page", lines[0]);
        Assert.Contains("Brake 1 temperature: 20 °C, green", lines);
    }

    // STATUS pressed in cruise with nothing to show (the owner's A350-1000 at FL340, 2026-12-20, captured every 3 s): the page drew
    // STATUS with NORMAL for one capture (status_normal_air), then CRUISE again, the page variable back at 13 by itself. While the
    // variable still says STATUS over the CRUISE draw (status_air, a capture after the press), it is said as shown and read as CRUISE.
    [Fact]
    public void A_status_key_in_cruise_reads_the_cruise_page()
    {
        var lines = A350SdText.Build(A350SdPageTests.Unit("status_air"), 14).Split("\r\n");
        Assert.Equal("Status page, showing the Cruise page", lines[0]);
        Assert.Contains("Cabin altitude: 6800 FT, green", lines);
    }

    [Fact]
    public void A_status_key_in_cruise_with_nothing_to_show_reads_normal()
    {
        var lines = A350SdText.Build(A350SdPageTests.Unit("status_normal_air"), 14).Split("\r\n");
        Assert.Equal(new[] { "Status page", "STATUS, white", "NORMAL, green", "Permanent data:" }, lines.Take(4));
    }

    [Fact]
    public void A_status_page_with_its_title_reads_as_status()
    {
        var lines = A350SdText.Build(A350SdPageTests.Unit("status_gen1a"), 14).Split("\r\n");
        Assert.Equal("Status page", lines[0]);
        Assert.Equal("STATUS, white", lines[1]);
    }

    // The brakes hot after a landing (the owner's A350-1000 at KDEN on 2026-12-20, all twelve at 310 to 325 degrees; 1.2.8's were hot
    // from a slide on the parking brake): the temperatures read amber, as drawn.
    [Fact]
    public void Hot_brakes_read_amber_on_the_wheel_page()
    {
        var lines = A350SdText.Build(A350SdPageTests.Unit("wheel_1000_hot"), 12).Split("\r\n");
        Assert.Equal(12, lines.Count(l => l.StartsWith("Brake ", StringComparison.Ordinal) && l.EndsWith("°C, amber", StringComparison.Ordinal)));
    }
}
