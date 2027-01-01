using MSFSBlindAssist.Services;

namespace MSFSBlindAssist.Tests;

public class HandFlyAutoEndTests
{
    [Fact]
    public void Ends_once_the_autopilot_has_flown_for_two_readings()
    {
        var end = new HandFlyAutoEnd();
        end.Started();
        Assert.False(end.Update(true, () => false));
        Assert.False(end.Update(true, () => true));
        Assert.True(end.Update(true, () => true));
        Assert.False(end.Update(true, () => true));   // once
    }

    [Fact]
    public void A_refused_press_or_an_unknown_state_never_ends_it()
    {
        var end = new HandFlyAutoEnd();
        end.Started();
        foreach (bool? read in new bool?[] { true, false, true, null, true, null, null }) Assert.False(end.Update(true, () => read));
    }

    [Fact]
    public void A_mode_the_pilot_turned_on_is_left_alone()
    {
        var end = new HandFlyAutoEnd();
        for (int i = 0; i < 5; i++) Assert.False(end.Update(true, () => true));
        end.Started();
        Assert.False(end.Update(false, () => true));   // the pilot turned ours off...
        for (int i = 0; i < 5; i++) Assert.False(end.Update(true, () => true));   // ...and later theirs on
    }

    // Off and on again between two of the once-a-second readings: no reading ever saw it off, and the pilot's own mode was ended.
    [Fact]
    public void A_mode_turned_off_and_on_between_two_readings_is_the_pilots()
    {
        var end = new HandFlyAutoEnd();
        end.Started();
        Assert.False(end.Update(true, () => false));
        end.Stopped();
        for (int i = 0; i < 5; i++) Assert.False(end.Update(true, () => true));
        end.Started();   // the next take-off's is ours again
        Assert.False(end.Update(true, () => true));
        Assert.True(end.Update(true, () => true));
    }
}
