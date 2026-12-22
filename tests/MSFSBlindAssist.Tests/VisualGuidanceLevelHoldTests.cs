using MSFSBlindAssist.Services;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// When a joining aircraft counts as level (<see cref="VisualGuidanceLevelHold"/>): under 200 fpm for
/// 5 s holds that altitude; a pitch more than 1.5° from both the cue and the learned level attitude, or
/// leaving the altitude for 5 s while not on the cue, ends the hold. Updates at 10 Hz; the level attitude (trim) is 2.0° unless a test says otherwise.
/// </summary>
public class VisualGuidanceLevelHoldTests
{
    private static readonly DateTime T0 = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    private static VisualGuidanceLevelHold Held(double alt = 3000)
    {
        var hold = new VisualGuidanceLevelHold(VisualGuidanceVerticalTuning.Default);
        for (int i = 0; i <= 50; i++) hold.Update(T0.AddSeconds(i * 0.1), alt, -100, 2.0, 2.0, 2.0);
        Assert.Equal(alt, hold.HeldAltitudeFt);
        return hold;
    }

    [Fact]
    public void Holds_after_five_seconds_level()
    {
        var hold = new VisualGuidanceLevelHold(VisualGuidanceVerticalTuning.Default);
        for (int i = 0; i <= 49; i++) hold.Update(T0.AddSeconds(i * 0.1), 3000 - i * 0.1, -100, 2.0, 2.0, 2.0);
        Assert.Null(hold.HeldAltitudeFt);
        hold.Update(T0.AddSeconds(5.0), 2995.0, -100, 2.0, 2.0, 2.0);
        Assert.Equal(2995.0, hold.HeldAltitudeFt);
    }

    [Fact]
    public void A_deliberate_pitch_ends_it()
    {
        var hold = Held();
        hold.Update(T0.AddSeconds(6.0), 3000, -100, 2.0 - 1.4, 2.0, 2.0);
        Assert.Equal(3000.0, hold.HeldAltitudeFt);
        hold.Update(T0.AddSeconds(6.1), 3000, -100, 2.0 - 1.6, 2.0, 2.0);
        Assert.Null(hold.HeldAltitudeFt);
    }

    // The pilot has not moved: the pitch is at the level attitude while the cue, asking back from a drift,
    // is 1.6° away. The air moved the aircraft, so the hold stays (the final review's finding 2).
    [Fact]
    public void The_cue_walking_away_from_a_steady_pilot_does_not_end_it()
    {
        var hold = Held();
        hold.Update(T0.AddSeconds(6.0), 3000, -100, 2.0, 2.0 - 1.6, 2.0);
        Assert.Equal(3000.0, hold.HeldAltitudeFt);
    }

    // Following the cue far from the level attitude (a 1.6° climb back) does not end it either.
    [Fact]
    public void Following_the_cue_does_not_end_it()
    {
        var hold = Held();
        hold.Update(T0.AddSeconds(6.0), 3000, -100, 2.0 + 1.6, 2.0 + 1.6, 2.0);
        Assert.Equal(3000.0, hold.HeldAltitudeFt);
    }

    [Fact]
    public void Climbing_or_descending_is_not_level()
    {
        var hold = new VisualGuidanceLevelHold(VisualGuidanceVerticalTuning.Default);
        for (int i = 0; i <= 300; i++) hold.Update(T0.AddSeconds(i * 0.1), 3000 - i * 0.4, -250, 2.0, 2.0, 2.0);
        Assert.Null(hold.HeldAltitudeFt);
    }

    // A gentle descent or climb, 1.0° off the cue and the level attitude (under the 1.5° break): let go after
    // 5 s of it.
    [Theory]
    [InlineData(-1)]
    [InlineData(+1)]
    public void Leaving_the_altitude_for_five_seconds_ends_it(int direction)
    {
        var hold = Held();
        for (int i = 0; i <= 49; i++)
            hold.Update(T0.AddSeconds(6 + i * 0.1), 3000 + direction * (1 + i * 0.5), direction * 300, 2.0 + direction, 2.0, 2.0);
        Assert.Equal(3000.0, hold.HeldAltitudeFt);
        hold.Update(T0.AddSeconds(11.0), 3000 + direction * 26, direction * 300, 2.0 + direction, 2.0, 2.0);
        Assert.Null(hold.HeldAltitudeFt);
    }

    // Under 200 fpm for one update every 4.5 s: the count starts again each time.
    [Fact]
    public void A_short_dip_does_not_end_it()
    {
        var hold = Held();
        for (int i = 0; i <= 200; i++)
            hold.Update(T0.AddSeconds(6 + i * 0.1), 2990, i % 45 == 44 ? -150 : -300, 1.0, 2.0, 2.0);
        Assert.Equal(3000.0, hold.HeldAltitudeFt);
    }

    // On the cue and sinking all the same (a turn, a flap step): the pilot is doing what is asked, so it stays.
    [Fact]
    public void Sinking_while_following_the_cue_does_not_end_it()
    {
        var hold = Held();
        for (int i = 0; i <= 200; i++) hold.Update(T0.AddSeconds(6 + i * 0.1), 2990 - i * 0.5, -300, 2.0 - 0.4, 2.0, 2.0);
        Assert.Equal(3000.0, hold.HeldAltitudeFt);
    }

    // Above it and coming back down, as the cue asks, is not leaving it.
    [Fact]
    public void Coming_back_down_to_it_does_not_end_it()
    {
        var hold = Held();
        for (int i = 0; i <= 100; i++) hold.Update(T0.AddSeconds(6 + i * 0.1), 3100 - i * 0.5, -300, 1.2, 2.0, 2.0);
        Assert.Equal(3000.0, hold.HeldAltitudeFt);
    }

    [Fact]
    public void Reset_forgets_the_hold()
    {
        var hold = Held();
        hold.Reset();
        Assert.Null(hold.HeldAltitudeFt);
    }
}
