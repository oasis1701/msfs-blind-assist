using MSFSBlindAssist.Aircraft.A220;
using Xunit;

namespace MSFSBlindAssist.Tests;

public class A220LocalizerCueTests
{
    // An intercept flown level at 3,500 ft radio height: above the old 2,500 ft window, which never called it.
    [Fact]
    public void A_vectored_intercept_above_2500_feet_calls_alive_then_one_dot()
    {
        var cue = new A220LocalizerCue();
        Assert.Null(cue.Step(false, true, 127, 3500, 0));
        Assert.Equal("Localizer alive", cue.Step(false, true, 110, 3500, 0));
        Assert.Null(cue.Step(false, true, 80, 3500, 0));
        Assert.Equal("Localizer within one dot", cue.Step(false, true, 50, 3500, 0));
        Assert.Null(cue.Step(false, true, 10, 3400, -700));
    }

    [Fact]
    public void Coming_off_the_peg_straight_inside_one_dot_is_one_line()
    {
        var cue = new A220LocalizerCue();
        cue.Step(false, true, -127, 3000, 0);
        Assert.Equal("Localizer alive, within one dot", cue.Step(false, true, -40, 3000, 0));
    }

    [Fact]
    public void A_departure_with_the_needle_centred_says_nothing()
    {
        var cue = new A220LocalizerCue();
        Assert.Null(cue.Step(true, true, 3, 0, 0));
        Assert.Null(cue.Step(false, true, 5, 400, 2500));
        Assert.Null(cue.Step(false, true, 8, 3000, 0));   // level-off: never seen on the peg
    }

    [Fact]
    public void Climbing_or_too_high_or_no_localizer_says_nothing()
    {
        var cue = new A220LocalizerCue();
        cue.Step(false, true, 127, 3000, 0);
        Assert.Null(cue.Step(false, true, 100, 3000, 1500));
        cue = new A220LocalizerCue();
        cue.Step(false, true, 127, 9000, 0);
        Assert.Null(cue.Step(false, true, 100, 9000, 0));
        cue = new A220LocalizerCue();
        cue.Step(false, false, 127, 3000, 0);
        Assert.Null(cue.Step(false, false, 100, 3000, 0));
    }

    [Fact]
    public void Back_on_the_peg_re_arms_both_calls_for_the_next_intercept()
    {
        var cue = new A220LocalizerCue();
        cue.Step(false, true, 127, 3000, 0);
        cue.Step(false, true, 110, 3000, 0);
        cue.Step(false, true, 40, 3000, 0);
        Assert.Null(cue.Step(false, true, 127, 3000, 0));   // go-around and new vectors
        Assert.Equal("Localizer alive", cue.Step(false, true, 115, 3000, 0));
    }

    [Fact]
    public void One_tick_at_the_peg_threshold_does_not_flap()
    {
        var cue = new A220LocalizerCue();
        cue.Step(false, true, 127, 3000, 0);
        Assert.Equal("Localizer alive", cue.Step(false, true, 119, 3000, 0));
        Assert.Null(cue.Step(false, true, 122, 3000, 0));   // between alive and pegged: no re-arm
        Assert.Null(cue.Step(false, true, 118, 3000, 0));
    }
}
