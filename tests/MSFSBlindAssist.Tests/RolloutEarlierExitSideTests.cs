using System.Text.RegularExpressions;
using MSFSBlindAssist.Navigation;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// An earlier exit taken because the aircraft slowed down sooner than planned stays on the planned exit's side of the runway
/// (OMDB 30L, 2026-12-26: K8 on the left was planned, M11 on the right, 128 ft before it, was taken instead, and the way to the
/// stand then led back across the runway just landed on).
/// </summary>
public class RolloutEarlierExitSideTests
{
    private static LandingExit Exit(string name, string side) => new() { TaxiwayName = name, ExitSide = side };

    [Theory]
    [InlineData("Right", "Left", false)]
    [InlineData("Left", "Right", false)]
    [InlineData("Left", "Left", true)]
    [InlineData("left", "Left", true)]
    [InlineData("", "Left", true)]
    [InlineData("Right", "", true)]
    public void An_earlier_exit_is_offered_only_on_the_planned_side_or_where_a_side_is_unknown(
        string earlier, string planned, bool offered)
        => Assert.Equal(offered, RolloutExitGate.IsOnThePlannedSide(Exit("M11", earlier), Exit("K8", planned)));

    // The wiring, from the source text: the scan sits in the rollout frame, which no unit test builds.
    [Fact]
    public void The_undershoot_scan_asks_for_the_side()
    {
        string source = Source("Services", "TaxiGuidanceManager.Rollout.cs");
        Assert.Matches(new Regex(
            @"ROLLOUT_UNDERSHOOT_ENTRY_GS_KTS && cooldownOk\)[\s\S]{0,3000}?IsOnThePlannedSide\(e, _rolloutExit\)\s*&& !Navigation\.RolloutExitGate\.IsOnThePlannedSide\(e, _rolloutChosenExit \?\? _rolloutExit\)\)\s*continue;[\s\S]{0,3000}?UNDERSHOOT: retargeting"),
            source);

        // The pilot's choice: both ways a rollout begins, and a re-pick on the roll.
        Assert.Equal(2, Regex.Matches(source, @"_rolloutExit = exit;\s*_rolloutChosenExit = exit;").Count);
        Assert.Matches(new Regex(@"_rolloutChosenExit = candidate;\s*AnnounceInstruction\(overrideAnnouncement\);"), source);
    }

    // K10, the earlier exit chosen, has no route: the next one tried is not M11 across the runway but the planned K8, where
    // the fall-forward stops. After a MISSED exit either side is taken.
    [Fact]
    public void The_fall_forward_of_an_earlier_exit_stays_on_the_planned_side()
    {
        LandingExit planned = At("K8", "Left", 8041);
        LandingExit[] exits = [At("K10", "Left", 7000), At("M11", "Right", 7913), planned];

        Assert.Equal("K8", RolloutExitGate.FirstSuitableDownfieldExit(exits, 7100, onTheSideOf: planned)?.TaxiwayName);
        Assert.Equal("M11", RolloutExitGate.FirstSuitableDownfieldExit(exits, 7100)?.TaxiwayName);
    }

    [Fact]
    public void Only_an_earlier_retarget_falls_forward_by_the_side()
        => Assert.Matches(new Regex(
            @"NextDownfieldExit\(candidate,\s*onTheSideOf: reason == Navigation\.RetargetReason\.Earlier \? plannedExit : null\)"),
            Source("Services", "TaxiGuidanceManager.Rollout.cs"));

    private static LandingExit At(string name, string side, double feet)
        => new() { TaxiwayName = name, ExitSide = side, DistanceFromThresholdFeet = feet };

    private static string Source(params string[] path)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "MSFSBlindAssist.sln")))
                return File.ReadAllText(Path.Combine([dir.FullName, "MSFSBlindAssist", .. path]));
        throw new InvalidOperationException($"MSFSBlindAssist.sln was not found above {AppContext.BaseDirectory}");
    }
}
