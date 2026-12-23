using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

// The PFD and ND the call-outs follow (plan v2-06 Task 1): the captain's while its PFD is shown on a unit, else the first officer's,
// else none; the sentence for a change, behind a filter that wants two agreeing reads. All pure; the monitor's own tests are in
// A350PfdMonitorTests.
public class A350MonitorSourceTests
{
    private static A350ScreenReading Shown(A350Screen screen) =>
        new(screen, new A350ShownDisplay(screen, A350UnitTables.HomeOf(screen), A350Half.Left,
            A350Fixtures.OwnOf("v2_pfd_cpt_ground.json", "PFD")!, 0, 0, 1), A350UnitState.On, false, null);

    private static A350ScreenReading Nowhere(A350Screen screen) => new(screen, null, A350UnitState.On, false, A350ScreenReading.NotShown);

    private const A350Screen Cpt = A350Screen.CaptainPfd, Fo = A350Screen.FirstOfficerPfd;

    [Fact]
    public void The_captains_pfd_is_the_source_while_shown()
    {
        Assert.Equal(Cpt, A350MonitorSource.Pick(Shown(Cpt), Shown(Fo)));
        Assert.Equal(Cpt, A350MonitorSource.Pick(Shown(Cpt), null));
        // Dark on a unit is still shown there.
        Assert.Equal(Cpt, A350MonitorSource.Pick(Shown(Cpt) with { Dark = true }, Shown(Fo)));
    }

    [Fact]
    public void The_first_officers_is_the_source_when_the_captains_is_shown_nowhere()
    {
        Assert.Equal(Fo, A350MonitorSource.Pick(Nowhere(Cpt), Shown(Fo)));
        Assert.Equal(Fo, A350MonitorSource.Pick(null, Shown(Fo)));
    }

    // A reading that could not be made is no evidence that the display is shown nowhere: it picks nothing, never the other side.
    [Fact]
    public void A_failed_captains_reading_picks_nothing()
    {
        Assert.Null(A350MonitorSource.Pick(A350PfdMonitorTests.Failed(Cpt), Shown(Fo)));
        Assert.Equal(Cpt, A350MonitorSource.Pick(Shown(Cpt), A350PfdMonitorTests.Failed(Fo)));
    }

    [Fact]
    public void Captain_none_first_officer_says_the_first_officers()
    {
        var filter = new A350SourceFilter();
        var said = new A350Screen?[] { Cpt, null, null, null, Fo, Fo }.Select(s => filter.Feed(s)).ToList();
        Assert.Equal(new[] { "Call-outs from the first officer's PFD." }, said.Where(l => l != null));
        Assert.Equal("Call-outs from the first officer's PFD.", said[^1]);
        Assert.Null(filter.Feed(Fo));
    }

    [Fact]
    public void Captain_none_captain_is_silent()
    {
        var filter = new A350SourceFilter();
        Assert.All(new A350Screen?[] { Cpt, null, null, null, Cpt, Cpt, Cpt }, s => Assert.Null(filter.Feed(s)));
    }

    [Fact]
    public void First_officer_none_captain_says_the_captains()
    {
        var filter = new A350SourceFilter();
        var said = new A350Screen?[] { Fo, Fo, null, null, Cpt, Cpt }.Select(s => filter.Feed(s)).ToList();
        Assert.Equal(new[] { "Call-outs from the captain's PFD." }, said.Where(l => l != null));
        Assert.Equal("Call-outs from the captain's PFD.", said[^1]);
    }

    [Fact]
    public void The_first_side_after_a_reset_is_silent_whichever_it_is()
    {
        var filter = new A350SourceFilter();
        Assert.All(new A350Screen?[] { null, null, Fo, Fo, Fo }, s => Assert.Null(filter.Feed(s)));
        filter.Reset();
        Assert.All(new A350Screen?[] { null, Cpt, Cpt, Cpt }, s => Assert.Null(filter.Feed(s)));
        filter.Reset();
        Assert.All(new A350Screen?[] { Fo, Fo }, s => Assert.Null(filter.Feed(s)));
        Assert.Equal("Call-outs from the captain's PFD.", new[] { Cpt, Cpt }.Select(s => filter.Feed(s)).ToList()[^1]);
    }

    [Fact]
    public void Neither_shown_is_silent()
    {
        Assert.Null(A350MonitorSource.Pick(Nowhere(Cpt), Nowhere(Fo)));
        Assert.Null(A350MonitorSource.Pick(null, null));
        Assert.Null(A350MonitorSource.Said(Cpt, null));
        Assert.Null(A350MonitorSource.Said(null, Fo));
        var filter = new A350SourceFilter();
        Assert.All(new A350Screen?[] { Cpt, null, null, null, null }, s => Assert.Null(filter.Feed(s)));   // while neither is shown
    }

    [Fact]
    public void The_two_sentences_are_said_for_a_change_of_side_only()
    {
        Assert.Equal("Call-outs from the first officer's PFD.", A350MonitorSource.Said(Cpt, Fo));
        Assert.Equal("Call-outs from the captain's PFD.", A350MonitorSource.Said(Fo, Cpt));
        Assert.Null(A350MonitorSource.Said(Cpt, Cpt));
        Assert.Null(A350MonitorSource.Said(Fo, Fo));
        // The ND's screens name the same sides.
        Assert.Equal("Call-outs from the first officer's PFD.", A350MonitorSource.Said(A350Screen.CaptainNd, A350Screen.FirstOfficerNd));
    }

    [Fact]
    public void The_first_read_says_nothing()
    {
        var filter = new A350SourceFilter();
        Assert.Null(filter.Feed(Fo));
        Assert.Null(filter.Feed(Fo));
        filter.Reset();
        Assert.Null(filter.Feed(Cpt));   // a load's first read is a baseline again
        Assert.Null(filter.Feed(Fo));
    }

    [Fact]
    public void The_first_officers_takes_over_and_it_is_said_once()
    {
        var filter = new A350SourceFilter();
        Assert.Null(filter.Feed(Cpt));
        Assert.Null(filter.Feed(Fo));
        Assert.Equal("Call-outs from the first officer's PFD.", filter.Feed(Fo));
        Assert.Null(filter.Feed(Fo));
        Assert.Null(filter.Feed(Fo));
    }

    [Fact]
    public void The_captains_returning_is_said_once()
    {
        var filter = new A350SourceFilter();
        filter.Feed(Fo);
        Assert.Null(filter.Feed(Fo));
        Assert.Null(filter.Feed(Cpt));
        Assert.Equal("Call-outs from the captain's PFD.", filter.Feed(Cpt));
        Assert.Null(filter.Feed(Cpt));
    }

    [Fact]
    public void A_flapping_source_is_said_once_it_settles()
    {
        var filter = new A350SourceFilter();
        Assert.Null(filter.Feed(Cpt));
        // Captain, first officer, captain, ...: no two agreeing reads of a change, nothing said.
        foreach (var s in new[] { Fo, Cpt, Fo, Cpt, Fo, Cpt })
            Assert.Null(filter.Feed(s));
        // A change through none is not a change of side until it settles, and the settled none says nothing itself.
        Assert.Null(filter.Feed(Fo));
        Assert.Null(filter.Feed(null));
        Assert.Null(filter.Feed(Fo));
        Assert.Equal("Call-outs from the first officer's PFD.", filter.Feed(Fo));
        Assert.Null(filter.Feed(Fo));
    }
}
