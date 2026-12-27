using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>
/// The POSITION pages and the leftover PROG page: how the pages the A350 keeps its progress on read (opened from the POSITION
/// button's list, as in the cockpit, or the "Go to MFD page" list), and why no key opens "PROG". 1.2.8 measured them on the first
/// officer's MFD in cruise (2026-11-27, CON to KBOS); the 2.0.0 captures are the captain's MFD on the stand at EDHI (to LFBO), aligned,
/// the first officer's beside it on ACTIVE/F-PLN.
/// </summary>
public class A350MfdPositionPagesTests
{
    private static IReadOnlyList<string> Captain(string fixture) => A350MfdFixtures.Spoken(fixture, 0);

    [Fact]
    public void Position_report_reads_as_the_page_shows_it()
    {
        var lines = Captain("v2_mfd_position_report");
        Assert.Contains("POSITION/REPORT", lines);
        Assert.Contains("POSITION none: TIME none, ALT none, white", lines);
        Assert.Contains("ESTIMATING none: TIME none, ALT none, white", lines);
        Assert.Contains("NEXT IDEKO: TIME none, ALT none, white", lines);
        Assert.Contains("FOB: 16.7 T, green", lines);
        Assert.Contains("DEST: LFBO, green", lines);
        Assert.Contains("DIST: none NM, green", lines);
        Assert.Contains("EFOB: none T, green", lines);
    }

    // The font draws its degree sign as "d": a grey unit "dC" beside its value read "-51 dC" (2026-11-27), where a unit of its
    // own on INIT's CRZ TEMP already read "°C".
    [Fact]
    public void A_grey_unit_beside_its_value_reads_as_degrees_celsius()
    {
        var lines = Captain("v2_mfd_position_report");
        Assert.Contains("SAT: 4 °C, green", lines);
        Assert.DoesNotContain(lines, l => l.Contains("dC", StringComparison.Ordinal));
    }

    // The wind's direction and speed stand either side of a white slash: the slash read as the speed's label
    // ("T.WIND: 224°; /: 080 KT", 2026-11-27). It joins them, as the WIND page's own "none° / none KT" reads.
    [Fact]
    public void A_white_slash_between_two_values_joins_them()
    {
        var lines = Captain("v2_mfd_position_report");
        Assert.Contains("T.WIND: 100° / 002 KT, green", lines);
        Assert.DoesNotContain(lines, l => l.Contains("/:", StringComparison.Ordinal));
    }

    [Fact]
    public void Position_monitor_reads_its_accuracy_and_positions()
    {
        var lines = Captain("v2_mfd_position_monitor");
        Assert.Contains("POSITION/MONITOR", lines);
        Assert.Contains("RNP: 2.00 NM, cyan", lines);
        Assert.Contains("NAV PRIMARY, green", lines);
        Assert.Contains("EPU: 0.02 NM, green", lines);
        Assert.Contains("POS1: 53°32.3N/009°49.4E, (IRS/GNSS), green", lines);
        Assert.Contains("IRS1: 0.1 NM, green", lines);
        Assert.Contains("BRG / DIST TO: none, cyan", lines);   // a field's own label keeps its slash
        Assert.Contains("DISPLAY POS SENSORS button", lines);
    }

    // What the aircraft's leftover PROG variable shows (INI_MCDU1_PROG; no cockpit key writes it): the header and nothing else, no
    // title among it. The window has no key for it.
    [Fact]
    public void The_leftover_prog_page_draws_its_header_and_nothing_else()
    {
        var lines = A350MfdFixtures.Lines("v2_mfd_prog");
        Assert.DoesNotContain(lines, l => l.Kind == "title");
        Assert.Equal(new[] { "FMS 1 menu, cyan", "D-ATIS RECEIVED, white", "Flight number: UAE8MK, white", "ACTIVE button", "POSITION button", "SEC INDEX button",
            "DATA button", "CLEAR INFO button", "Scratchpad: A/C POSITION INVALID, amber" }, lines.Select(l => l.Spoken));
    }
}
