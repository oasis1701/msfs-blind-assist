using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>Plan v2-04, Task 4b: the FMA read in flight from the captures of 2026-12-19: row 1 at y 44 (thrust x 105, vertical x 273, or for V/S and FPA the mode at x 205 with its cyan target at 207, lateral x 435,
/// "ap1" x 723), row 2 at y 78 (the armed modes in cyan at x 273; "1", "FD", "2" at x 685 to 761), row 3 "A/THR" at y 113. The table's
/// FMA column, each mode in its column, the engagement column read as AP1, 1 FD 2 and A/THR.</summary>
public class A350FmaFlightTests
{
    private static IReadOnlyList<string> Fma(string side, string state) =>
        A350PfdFlightTests.Read(side, state).Where(l => l.StartsWith("FMA ", StringComparison.Ordinal)).ToList();

    private const string Engaged = "FMA engagement: AP1; 1 FD 2; A/THR, white";

    [Theory]
    [InlineData("cpt", "level_8000", "SPEED, green", "ALT CRZ, green", "RWY TRK, green")]
    [InlineData("fo", "level_8000", "SPEED, green", "ALT CRZ, green", "RWY TRK, green")]
    [InlineData("cpt", "hdg_mode", "SPEED, green", "ALT CRZ, green", "HDG, green")]
    [InlineData("cpt", "op_climb", "THR DCLB, green", "OP CLB, green; ALT CRZ, cyan", "HDG, green")]
    [InlineData("fo", "op_climb_start", "THR DCLB, green", "OP CLB, green; ALT CRZ, cyan", "HDG, green")]
    [InlineData("cpt", "alt_star_10000", "SPEED, green", "ALT CRZ*, green", "HDG, green")]
    [InlineData("cpt", "level_10000", "SPEED, green", "ALT CRZ, green", "HDG, green")]
    [InlineData("cpt", "vs_descent", "SPEED, green", "V/S, green; -1500, cyan; ALT, cyan", "HDG, green")]
    [InlineData("cpt", "fpa_descent", "SPEED, green", "FPA, green; -3.0, cyan; ALT, cyan", "TRACK, green")]
    [InlineData("cpt", "mach_selected", "MACH, green", "V/S, green; -1300, cyan; ALT, cyan", "HDG, green")]
    [InlineData("cpt", "op_descent", "THR IDLE, green", "OP DES, green; ALT, cyan", "HDG, green")]
    [InlineData("cpt", "alt_star_2000", "SPEED, green", "ALT*, green", "HDG, green")]
    [InlineData("cpt", "level_2000", "SPEED, green", "ALT, green", "HDG, green")]
    [InlineData("fo", "level_2000", "SPEED, green", "ALT, green", "HDG, green")]
    public void Each_column_reads_its_modes_in_flight(string side, string state, string autothrust, string vertical, string lateral)
    {
        Assert.Equal(new[]
        {
            "FMA autothrust: " + autothrust,
            "FMA vertical: " + vertical,
            "FMA lateral: " + lateral,
            Engaged,   // "ap1" in the font's small capitals reads as AP1; no approach column without an approach
        }, Fma(side, state));
    }

    // The announcer fed the reader's lines as the monitor feeds them, two reads of each capture: the first agreed read is the baseline,
    // then each column that changes is said once, the others not.
    [Fact]
    public void The_announcer_says_each_column_that_changes_between_two_captures()
    {
        var a = new A350FmaAnnouncer();
        var level = A350PfdFlightTests.Read("cpt", "level_10000");
        Assert.Empty(a.Observe(level));
        Assert.Empty(a.Observe(level));
        var descent = A350PfdFlightTests.Read("cpt", "vs_descent");
        Assert.Empty(a.Observe(descent));
        Assert.Equal(new[] { (A350FmaAnnouncer.KeyFor("vertical"), "FMA vertical: V/S, green; -1500, cyan; ALT, cyan") }, a.Observe(descent));
        Assert.Empty(a.Observe(descent));

        // From level at 8000 ft (RWY TRK) into the open climb with HDG: three columns change, the engagement column does not.
        var b = new A350FmaAnnouncer();
        var cruise = A350PfdFlightTests.Read("cpt", "level_8000");
        b.Observe(cruise); b.Observe(cruise);
        var climb = A350PfdFlightTests.Read("cpt", "op_climb_start");
        Assert.Empty(b.Observe(climb));
        Assert.Equal(new[]
        {
            (A350FmaAnnouncer.KeyFor("autothrust"), "FMA autothrust: THR DCLB, green"),
            (A350FmaAnnouncer.KeyFor("vertical"), "FMA vertical: OP CLB, green; ALT CRZ, cyan"),
            (A350FmaAnnouncer.KeyFor("lateral"), "FMA lateral: HDG, green"),
        }, b.Observe(climb));

        // ALT CRZ* capturing, then ALT CRZ held.
        var c = new A350FmaAnnouncer();
        var star = A350PfdFlightTests.Read("cpt", "alt_star_10000");
        c.Observe(star); c.Observe(star);
        var held = A350PfdFlightTests.Read("cpt", "alt_captured_10000");
        c.Observe(held);
        Assert.Equal(new[] { (A350FmaAnnouncer.KeyFor("vertical"), "FMA vertical: ALT CRZ, green") }, c.Observe(held));
    }
}
