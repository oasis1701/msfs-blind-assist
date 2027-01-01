// Characterization tests for LandingExitPlannerPreset — what the Landing Exit Planner opens with
// (PR #236 review, finding F11: with no ILS destination set, the runway box fell back to the
// airport's first runway although the loaded flight plan names the arrival runway, and a plan made
// against that default is how issue #234 began).

using MSFSBlindAssist.Services;

namespace MSFSBlindAssist.Tests;

public class LandingExitPlannerPresetTests
{
    private static readonly LandingExitPlannerPresetResult Nothing = new(null, null);

    [Fact]
    public void The_aircrafts_own_flight_plan_comes_after_the_ils_and_before_a_loaded_plan()
    {
        Assert.Equal(new("OEJN", "34L"), LandingExitPlannerPreset.Resolve(null, null, "OMDB", "12L", "oejn", " 34L "));
        Assert.Equal(new("OMDB", "30L"), LandingExitPlannerPreset.Resolve("OMDB", "30L", null, null, "OEJN", "34L"));
        Assert.Equal(new("OMDB", "12L"), LandingExitPlannerPreset.Resolve(null, null, "OMDB", "12L", null, null));
    }

    // An arrival with no runway yet in the FMS: its airport is where the aircraft goes, whatever plan is loaded.
    [Theory]
    [InlineData(null, null, null)]
    [InlineData("OMDB", "12L", null)]     // another airport's runway is no answer
    [InlineData("OEJN", "34L", "34L")]
    [InlineData("OEJN", " ", null)]
    public void The_aircrafts_airport_counts_without_its_runway(string? planIcao, string? planRunway, string? runway)
        => Assert.Equal(new("OEJN", runway), LandingExitPlannerPreset.Resolve(null, null, planIcao, planRunway, "oejn ", null));

    [Fact]
    public void The_ils_destination_wins_over_the_flight_plan()
        => Assert.Equal(new LandingExitPlannerPresetResult("OMDB", "12R"),
            LandingExitPlannerPreset.Resolve("omdb", "12R", "OMAA", "31L"));

    [Fact]
    public void Without_an_ils_destination_the_flight_plan_arrival_is_used()
        => Assert.Equal(new LandingExitPlannerPresetResult("OMDB", "30L"),
            LandingExitPlannerPreset.Resolve(null, null, " omdb ", " 30L "));

    [Fact]
    public void Blank_ils_values_are_ignored()
        => Assert.Equal(new LandingExitPlannerPresetResult("OMDB", "30L"),
            LandingExitPlannerPreset.Resolve("", "  ", "OMDB", "30L"));

    // ---------------------------------------------------------------------------------
    // PR #236 follow-up: say so when the runway you planned for is not in the list.
    //
    // The whole point of pre-filling the runway box is that issue #234 began with it quietly
    // defaulting to the airport's first runway. It still did exactly that whenever the pre-filled
    // runway could not be found — and the box now tells the pilot it is "pre-filled from your ILS
    // destination or flight plan", so they have MORE reason to trust what they see.
    //
    // Two ways a database makes that happen: the runway list leaves out runways the database marks
    // closed, and a runway renamed for magnetic drift is spelled one way in the flight plan and
    // another in the database.
    // ---------------------------------------------------------------------------------

    private static readonly string[] Runways = { "12L", "12R", "30L", "30R" };

    [Fact]
    public void The_runway_you_planned_for_is_selected_and_nothing_is_said()
    {
        var s = LandingExitPlannerPreset.SelectRunway(Runways, "30L");

        Assert.Equal(2, s.Index);
        Assert.True(s.PresetApplied);
        Assert.Null(s.Notice);
    }

    [Fact]
    public void Spelling_differences_still_count_as_the_same_runway()
    {
        Assert.Equal(0, LandingExitPlannerPreset.SelectRunway(new[] { "09", "27" }, "9").Index);
        Assert.Equal(1, LandingExitPlannerPreset.SelectRunway(Runways, "12r").Index);
    }

    [Fact]
    public void With_nothing_pre_filled_the_first_runway_is_shown_as_before_and_nothing_is_said()
    {
        var s = LandingExitPlannerPreset.SelectRunway(Runways, null);

        Assert.Equal(0, s.Index);
        Assert.False(s.PresetApplied);
        Assert.Null(s.Notice);
    }

    [Fact]
    public void A_runway_missing_from_the_list_falls_back_to_the_first_one_and_says_so()
    {
        var s = LandingExitPlannerPreset.SelectRunway(Runways, "16C");

        Assert.Equal(0, s.Index);
        Assert.False(s.PresetApplied);
        Assert.NotNull(s.Notice);
        Assert.Contains("16C", s.Notice);
        Assert.Contains("12L", s.Notice);   // what is actually showing instead
    }

    [Fact]
    public void An_airport_with_no_runways_loaded_selects_nothing()
    {
        var s = LandingExitPlannerPreset.SelectRunway(Array.Empty<string>(), "30L");

        Assert.Equal(-1, s.Index);
        Assert.Null(s.Notice);
    }

    [Theory]
    [InlineData("OMDB", "")]
    [InlineData("OMDB", null)]
    [InlineData("", "30L")]
    [InlineData("   ", "30L")]
    [InlineData(null, "30L")]
    public void A_flight_plan_needs_both_its_arrival_airport_and_runway(string? icao, string? runway)
        => Assert.Equal(Nothing, LandingExitPlannerPreset.Resolve(null, null, icao, runway));

    [Fact]
    public void Nothing_known_opens_the_planner_empty()
        => Assert.Equal(Nothing, LandingExitPlannerPreset.Resolve(null, null, null, null));

    [Theory]
    [InlineData("09", "9")]
    [InlineData("30L", "30l")]
    [InlineData(" 30L ", "30L")]
    public void Designators_match_after_normalisation(string a, string b)
        => Assert.True(LandingExitPlannerPreset.DesignatorsMatch(a, b));

    [Theory]
    [InlineData("30L", "30R")]
    [InlineData("12L", "30R")]
    [InlineData("09", "")]
    [InlineData("09", null)]
    [InlineData(null, null)]
    public void Different_or_missing_designators_do_not_match(string? a, string? b)
        => Assert.False(LandingExitPlannerPreset.DesignatorsMatch(a, b));
}
