// The Landing Exit planner's pre-selected exit (KMEM 36L: the list opens with M3, an 18R RET that is a
// 130-degree turnaround for 36L at 1,400 ft — it must never be the default).

using MSFSBlindAssist.Navigation;

namespace MSFSBlindAssist.Tests;

public class LandingExitDefaultTests
{
    private static LandingExit E(double angle, bool vacates = true) => new() { ExitAngleDegrees = angle, VacatesRunway = vacates };

    [Fact]
    public void A_turnaround_is_skipped_for_the_first_takeable_exit()
        => Assert.Equal(2, LandingExitDefault.Index(new[] { E(130), E(130), E(73) }));

    [Fact]
    public void An_exit_that_does_not_get_clear_is_skipped()
        => Assert.Equal(1, LandingExitDefault.Index(new[] { E(90, vacates: false), E(30) }));

    [Fact]
    public void With_only_turnarounds_the_first_that_gets_clear_is_used()
        => Assert.Equal(1, LandingExitDefault.Index(new[] { E(130, vacates: false), E(130) }));

    [Fact]
    public void With_nothing_getting_clear_the_first_forward_exit_is_used()
        => Assert.Equal(1, LandingExitDefault.Index(new[] { E(130, vacates: false), E(90, vacates: false) }));

    [Fact]
    public void A_turnaround_that_gets_clear_never_beats_a_forward_exit()
        // M3 (a 130-degree turnaround that vacates) ahead of M5 (forward, flagged): the re-plan would guide
        // to M5, never to M3, so the planner does not pre-select M3 either.
        => Assert.Equal(1, LandingExitDefault.Index(new[] { E(130), E(90, vacates: false) }));

    [Fact]
    public void With_only_flagged_turnarounds_the_first_is_used()
        => Assert.Equal(0, LandingExitDefault.Index(new[] { E(130, vacates: false), E(130, vacates: false) }));

    private static LandingExit X(string name, int node, double distFt, double angle)
        => new() { TaxiwayName = name, NodeId = node, DistanceFromThresholdFeet = distFt, ExitAngleDegrees = angle };

    [Fact]
    public void The_pick_is_restored_by_its_place_and_name()
    {
        var pick = X("C", 30, 3281, 90);
        var rebuilt = new[] { X("B", 10, 1312, 90), X("C", 20, 2231, 130), X("C", 30, 3281, 90) };
        Assert.Equal(2, LandingExitDefault.RestoreIndex(rebuilt, pick));
        Assert.Equal("", LandingExitDefault.DescribeMovedPick(pick, rebuilt[2]));
    }

    [Fact]
    public void A_node_number_that_now_names_another_exit_is_not_followed()
    {
        // WSSS 20C: the added taxiways numbered the nodes anew, and the pick of T9 stood on T8.
        var pick = X("T9", 30, 5200, 30);
        var rebuilt = new[] { X("T8", 30, 4300, 30), X("T9", 44, 5201, 30) };
        Assert.Equal(1, LandingExitDefault.RestoreIndex(rebuilt, pick));
        Assert.Equal(1, LandingExitDefault.SameExitIndex(rebuilt, pick));
    }

    [Fact]
    public void An_unnamed_pick_is_found_by_its_place_when_it_has_got_a_name()
    {
        var rebuilt = new[] { X("A", 1, 4300, 30), X("B", 2, 5210, 90) };
        Assert.Equal(1, LandingExitDefault.RestoreIndex(rebuilt, X("", 1, 5200, 90)));
        Assert.Equal(-1, LandingExitDefault.RestoreIndex(rebuilt, X("", 1, 6200, 90)));

        var neighbour = new[] { X("B", 2, 5201, 90), X("", 3, 5300, 90) };                       // B at its own place, another one still without a name 100 ft on
        Assert.Equal(0, LandingExitDefault.SameExitIndex(neighbour, X("", 1, 5200, 90)));
        Assert.Equal(0, LandingExitDefault.RestoreIndex(neighbour, X("", 1, 5200, 90)));
    }

    [Fact]
    public void A_pick_on_the_roll_is_found_in_the_older_list_by_its_very_point_when_its_name_came_later()
    {
        // LIPZ 04L: planned before the online names came, D was "(unnamed)" at touchdown. EDDF's W3 had another name.
        LandingExit At(string name, double feet, double lat, string side = "Right")
        {
            var x = X(name, 5, feet, 30);
            (x.Latitude, x.ExitSide) = (lat, side);
            return x;
        }
        var pick = At("D", 4068, 45.5);
        Assert.Equal(1, LandingExitDefault.IndexInOlderList(new[] { At("", 4000, 45.4998), At("", 4068, 45.5) }, pick));
        Assert.Equal(0, LandingExitDefault.IndexInOlderList(new[] { At("W3", 4068, 45.5) }, pick));
        Assert.Equal(-1, LandingExitDefault.IndexInOlderList(new[] { At("", 4000, 45.4998) }, pick));               // another turnoff, 22 m before
        Assert.Equal(-1, LandingExitDefault.IndexInOlderList(new[] { At("", 4068, 45.5, "Left") }, pick));
        Assert.Equal(-1, LandingExitDefault.RestoreIndex(new[] { At("", 4068, 45.5) }, pick));                      // in a newer list a name that is gone is told
    }

    [Fact]
    public void An_exit_of_the_name_to_the_other_side_is_another_exit()
    {
        // KMSY 11: G8 to the left at 8,248 ft and G8 to the right at 7,713 ft.
        var left = X("G8", 1, 8248, 45);
        left.ExitSide = "Left";
        var right = X("G8", 2, 8200, 45);
        right.ExitSide = "Right";
        Assert.Equal(-1, LandingExitDefault.RestoreIndex(new[] { right }, left));
        Assert.Equal(1, LandingExitDefault.RestoreIndex(new[] { right, left }, left));
    }

    [Fact]
    public void A_pick_that_is_gone_or_moved_is_told()
    {
        var b = X("B", 10, 1312, 90);
        Assert.Equal($"Exit C is no longer there. Now selected: {b}.", LandingExitDefault.DescribeMovedPick(X("C", 30, 3281, 90), b));
        Assert.StartsWith("The chosen exit is no longer there.", LandingExitDefault.DescribeMovedPick(X("", 30, 3281, 90), b));
        Assert.StartsWith("Exit C is no longer there.", LandingExitDefault.DescribeMovedPick(X("C", 30, 3281, 90), X("C", 31, 5281, 90)));
        Assert.Equal("", LandingExitDefault.DescribeMovedPick(null, b));
    }

    [Fact]
    public void Without_its_node_the_pick_goes_to_the_nearest_same_named_exit_of_its_kind()
    {
        // The forward C was picked; the rebuilt list lists the C turnaround first. The first entry of the name
        // used to win, and moved the pick onto the turnaround with nothing said.
        var pick = X("C", 30, 3281, 90);
        var rebuilt = new[] { X("B", 10, 1312, 90), X("C", 20, 2231, 130), X("C", 31, 3300, 90) };
        Assert.Equal(2, LandingExitDefault.RestoreIndex(rebuilt, pick));
    }

    [Fact]
    public void A_pick_no_longer_offered_is_not_restored()
    {
        var pick = X("C", 30, 3281, 90);
        var rebuilt = new[] { X("B", 10, 1312, 90), X("C", 20, 2231, 130) };
        Assert.Equal(-1, LandingExitDefault.RestoreIndex(rebuilt, pick));
        Assert.Equal(-1, LandingExitDefault.RestoreIndex(rebuilt, null));
    }

    [Fact]
    public void An_empty_list_has_no_default()
        => Assert.Equal(-1, LandingExitDefault.Index(Array.Empty<LandingExit>()));
}
