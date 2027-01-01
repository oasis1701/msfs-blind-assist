using System.Text.Json;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

// The ECAM Control Panel's status display reads the SD page shown, as the A380's does: the page's name,
// then its values named (A350SdPage), then the permanent data line. Fixtures: the center upper unit captured
// whole on 2.0.0 (plan v2-05 Task 1), its two displays paired as the windows read them (A350SdPageTests.Unit). In the non-parallel
// collection of the reads that feed the symbols' shared unread count.
[Collection("A350SdSymbolsState")]
public class A350SdTextTests
{
    // 2.0.0 draws its labels itself, a "{" where the label breaks its line ("BAT{EMER{1" over two lines).
    [Fact]
    public void A_brace_in_a_label_reads_as_a_space()
    {
        Assert.Equal("BAT EMER 1", A350SdText.Clean("BAT{EMER{1"));
        Assert.Equal("(FOB + FU) - BLOCK =", A350SdText.Clean("(FOB{+{FU){-{BLOCK{="));
        Assert.Equal("AC 1 A", A350SdText.Clean(" AC{1{{A  "));
        Assert.Contains("BAT EMER 1, white", A350SdPage.Read(A350SdPageTests.Rows("eldc_apu"), 3));
    }

    [Fact]
    public void The_page_reads_its_name_then_its_rows_with_colours()
    {
        var lines = A350SdText.Build(A350SdPageTests.Unit("eldc_apu"), 3).Split("\r\n");
        Assert.Equal("Elec DC page", lines[0]);
        Assert.Contains("BAT EMER 1, white", lines);
        Assert.Contains("BAT 1 voltage: 27 V, green", lines);
        Assert.Contains("Permanent data:", lines);
        Assert.DoesNotContain("ELEC DC, white", lines);   // the title is the page's name, said first
    }

    [Fact]
    public void The_fuel_page_reads_its_quantities()
    {
        var text = A350SdText.Build(A350SdPageTests.Unit("fuel_apu"), 8);
        Assert.StartsWith("Fuel page\r\n", text);
        Assert.Contains("Left tank: 5940 KG, green\r\nCenter tank: 100 KG, green\r\nRight tank: 5960 KG, green", text);
    }

    // The symbols come after every value of the page and before the permanent data (1.2.8's order). On the first pages with symbol tables
    // (plan v2-05 Task 6): BLEED and APU with the APU's bleed open.
    [Fact]
    public void The_page_reads_its_symbols_after_its_values()
    {
        var lines = A350SdText.Build(A350SdPageTests.Unit("bleed_apu"), 5).Split("\r\n").ToList();
        int lastValue = lines.IndexOf("HP, white", lines.IndexOf("HP, white") + 1);
        int firstSymbol = lines.IndexOf("Pack 1 outlet: flow, green");
        int valve = lines.IndexOf("APU bleed valve: open, green");
        Assert.True(lines.IndexOf("Engine 2 bleed temperature: 0 °C, green") > 0 && lastValue > 0);
        Assert.True(firstSymbol > lastValue && valve > firstSymbol);
        Assert.True(lines.IndexOf("Engine 2 HP valve: closed, amber") < lines.IndexOf("Permanent data:"));
        var apu = A350SdText.Build(A350SdPageTests.Unit("apu_apu"), 9).Split("\r\n").ToList();
        Assert.True(apu.IndexOf("APU bleed valve: open, green") > apu.IndexOf("APU EGT: 505 °C, green"));
    }

    [Fact]
    public void No_draw_and_no_power_are_said_after_the_page_name()
    {
        Assert.Equal("Fuel page\r\nThe A350 displays are not available yet.", A350SdText.Build(null, 8));
        var dark = new A350DrawCapture("CTR", Array.Empty<DrawnText>(), Array.Empty<DrawnFrame>(), Array.Empty<DrawnElement>(), null, 1);
        Assert.Equal("Fuel page\r\nDark: its screen is off or has no power.", A350SdText.Build(dark, 8));   // the one dark sentence (item 10)
    }
}
