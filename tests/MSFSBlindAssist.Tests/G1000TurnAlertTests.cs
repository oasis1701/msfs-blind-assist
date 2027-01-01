using System.IO;
using MSFSBlindAssist.Aircraft.DA40;
using MSFSBlindAssist.Aircraft.G1000;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The G1000's waypoint alerter spoken once per turn (DA40G-44). Its texts and its eight seconds are Working Title's
/// (WaypointAlerter.tsx): "Next DTK 275° in 5 sec" counting down, then "Next DTK 275° now".
/// </summary>
public class G1000TurnAlertTests
{
    private readonly SpeechCapture _said = new();
    private DateTime _now = new(2026, 12, 30, 12, 0, 0, DateTimeKind.Utc);
    private bool _quiet, _on = true;
    private readonly G1000CasWatcher _watcher;

    public G1000TurnAlertTests()
    {
        _watcher = new G1000CasWatcher("test", () => _quiet, null, () => _on) { Now = () => _now };
        _watcher.Arm(_said);
        Read(null);     // the baseline
    }

    private static List<string> Rows(string? alert, string leg, string fma = "AP, GPS, ALT", string? track = null, params string[] cas)
    {
        var rows = new List<string> { cas.Length == 0 ? "CAS messages: none" : "CAS messages: " + cas.Length };
        rows.AddRange(cas.Select(c => "  " + c));
        rows.Add("Autopilot: " + fma);
        if (track != null) rows.Add(track);
        rows.Add($"Active waypoint: {leg}, bearing 274°, distance 0.2NM");
        if (alert != null) rows.Add("Waypoint alert: " + alert);
        return rows;
    }

    private void Read(string? alert, string leg = "ZIASE, from HEGMI", double after = 1.5, string fma = "AP, GPS, ALT", string? track = null)
    {
        _now = _now.AddSeconds(after);
        _watcher.ProcessRows(Rows(alert, leg, fma, track));
    }

    [Fact]
    public void TheCountdownIsSaidOnceWithTheSecondsFirstRead()
    {
        Read("Next DTK 275° in 5 sec");
        Read("Next DTK 275° in 3 sec");
        Read("Next DTK 275° in 2 sec");
        Read("Next DTK 275° now");
        Read(null);
        Assert.Equal(new[] { "Track 275 in 5 seconds." }, _said.All);
        Assert.Empty(_said.Interrupts);      // it waits for what is being said
    }

    /// <summary>Slower than the countdown, the G1000 starts it again after "now" for the same leg, or the text goes and comes back.</summary>
    [Fact]
    public void TheTextGoingAndComingBackForTheSameLegIsNotSaidAgain()
    {
        Read("Next DTK 275° in 4 sec");
        Read(null);
        Read("Next DTK 275° in 3 sec");
        Read("Next DTK 275° now");
        Read("Next DTK 276° in 1 sec");
        Read(null);
        Read("Next DTK 275° now");
        Assert.Single(_said.All);
    }

    /// <summary>The leg can change with the old countdown still up; that is not another turn, whatever track it shows then.</summary>
    [Fact]
    public void TheOldCountdownBesideTheNewLegIsNotAnotherTurn()
    {
        Read("Next DTK 275° in 5 sec");
        Read("Next DTK 275° in 2 sec", "FRIHO, from ZIASE");
        Read("Next DTK 310° in 1 sec", "FRIHO, from ZIASE");
        Read("Next DTK 310° now", "FRIHO, from ZIASE");
        Assert.Single(_said.All);
    }

    /// <summary>With no desired track to read: another leg, and legs without a name, which differ by their track.</summary>
    [Theory]
    [InlineData("FRIHO, from ZIASE", "Next DTK 280° in 5 sec", "Track 280 in 5 seconds.")]
    [InlineData("ZIASE, from HEGMI", "Next DTK 5° in 4 sec", "Track 005 in 4 seconds.")]
    public void TheNextTurnIsSaid(string leg, string alert, string expected)
    {
        Read("Next DTK 275° in 5 sec");
        Read("Next DTK 275° now", after: 5);
        Read(null, leg);
        Read(alert, leg, after: 10);
        Assert.Equal(new[] { "Track 275 in 5 seconds.", expected }, _said.All);
    }

    [Theory]
    [InlineData("Next DTK 275° in 1 sec", "Track 275 in 1 second.")]
    [InlineData("Next DTK 275° now", "Track 275 now.")]
    [InlineData("Next DTK 360° in 5 sec", "Track 360 in 5 seconds.")]
    [InlineData("Next DTK 0° in 5 sec", null)]      // the G1000's "no next track": the plan ends or stops sequencing
    [InlineData("Next DTK 0° now", null)]
    [InlineData("Arriving at waypoint", null)]
    public void ItSaysWhatIsShown(string alert, string? expected)
    {
        Read(alert);
        Assert.Equal(expected == null ? Array.Empty<string>() : new[] { expected }, _said.All);
    }

    /// <summary>Said only when the track changes, against the desired track on the leg flown now. The first five were seen in flight.</summary>
    [Theory]
    [InlineData("260", "260", false)]
    [InlineData("082", "83", false)]
    [InlineData("079", "82", false)]
    [InlineData("191", "186", true)]
    [InlineData("191", "260", true)]
    [InlineData("100", "104", true)]
    [InlineData("359", "2", false)]
    [InlineData("360", "4", true)]
    [InlineData("002", "358", true)]
    public void OnlyAChangeOfTrackIsSaid(string flown, string next, bool said)
    {
        Read(null, track: $"Desired track: {flown}°");
        Read($"Next DTK {next}° in 5 sec", track: $"Desired track: {flown}°");
        Read($"Next DTK {next}° in 4 sec", track: $"Desired track: {flown}°");
        Read($"Next DTK {next}° now", track: $"Desired track: {flown}°");
        Assert.Equal(said ? new[] { $"Track {int.Parse(next):000} in 5 seconds." } : Array.Empty<string>(), _said.All);
    }

    /// <summary>Once the turn begins the desired track is the next leg's, with the old leg still named. An alert first read then is still a turn.</summary>
    [Fact]
    public void TheDesiredTrackOfATurnBegunDoesNotHideIt()
    {
        Read(null, track: "Desired track: 191°");
        Read("Next DTK 260° now", after: 6, track: "Desired track: 260°");
        Assert.Equal(new[] { "Track 260 now." }, _said.All);
    }

    /// <summary>On LOC the box is the course the pilot set, never compared: the track read before the switch holds for its leg,
    /// and the next leg is flown on the track its own alert gave.</summary>
    [Fact]
    public void OnTheLocalizerTheTrackIsRemembered()
    {
        const string course = "Selected course: 082°";
        Read(null, "CMSTR, from SOXOM", track: "Desired track: 079°");
        Read(null, "CMSTR, from SOXOM", track: course);
        Read("Next DTK 82° in 5 sec", "CMSTR, from SOXOM", track: course);
        Read("Next DTK 82° now", "CMSTR, from SOXOM", after: 5, track: course);
        Read(null, "JETUN, from CMSTR", after: 5, track: course);
        Read("Next DTK 83° in 5 sec", "JETUN, from CMSTR", after: 60, track: course);
        Assert.Empty(_said.All);
        Read("Next DTK 83° now", "JETUN, from CMSTR", after: 5, track: course);
        Read(null, "RW08, from JETUN", after: 5, track: course);
        Read("Next DTK 171° in 4 sec", "RW08, from JETUN", after: 60, track: course);
        Assert.Equal(new[] { "Track 171 in 4 seconds." }, _said.All);
    }

    /// <summary>A course is not a track: with no desired track ever read for the leg, the turn is said as before.</summary>
    [Fact]
    public void ACourseAloneDoesNotSilenceATurn()
    {
        Read(null, track: "Selected course: 082°");
        Read("Next DTK 82° in 5 sec", track: "Selected course: 082°");
        Assert.Equal(new[] { "Track 082 in 5 seconds." }, _said.All);
    }

    /// <summary>At the runway the G1000 says "Next DTK 0°"; going around then gives a real one, for the same leg.</summary>
    [Fact]
    public void AfterNoNextTrackTheRealOneIsSaid()
    {
        Read(null, "RW08, from JETUN", track: "Desired track: 083°");
        Read("Next DTK 0° in 4 sec", "RW08, from JETUN", track: "Desired track: 083°");
        Read("Next DTK 0° now", "RW08, from JETUN", after: 4, track: "Desired track: 083°");
        Assert.Empty(_said.All);
        Read("Next DTK 171° in 5 sec", "RW08, from JETUN", after: 5, track: "Desired track: 083°");
        Assert.Equal(new[] { "Track 171 in 5 seconds." }, _said.All);
    }

    /// <summary>Passed over as no turn is still seen: the rest of its countdown says nothing, whatever the box shows by then.</summary>
    [Fact]
    public void NoTurnIsNotSaidLate()
    {
        Read(null, track: "Desired track: 260°");
        Read("Next DTK 260° in 5 sec", track: "Desired track: 260°");
        Read("Next DTK 260° in 2 sec", track: "Desired track: 191°");
        Read("Next DTK 260° now", "FRIHO, from ZIASE", track: "Desired track: 191°");
        Assert.Empty(_said.All);
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void TheWordsAreTheSameOnAnyPc(string culture)
    {
        var before = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo(culture);
            Read(null, track: "Desired track: 191°");
            Read("Next DTK 5° in 5 sec", track: "Desired track: 191°");
            Assert.Equal(new[] { "Track 005 in 5 seconds." }, _said.All);
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = before; }
    }

    /// <summary>Muted, on the ground, or in the settle after a load: not said, and not said late either.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ATurnNotSaidIsNotSaidLate(bool settling)
    {
        _quiet = settling;
        _on = settling;
        Read("Next DTK 275° in 5 sec");
        (_quiet, _on) = (false, true);
        Read("Next DTK 275° in 3 sec");
        Read("Next DTK 275° now");
        Assert.Empty(_said.All);
    }

    /// <summary>The PFD window takes the display and feeds the same watcher, so opening or closing it mid-count changes nothing.</summary>
    [Fact]
    public void ItIsSaidOnceWithThePfdWindowOpeningAndClosing()
    {
        _watcher.Suspend(true, _ => Task.FromResult(""));
        Read("Next DTK 275° in 5 sec");
        Assert.Single(_said.All);
        _watcher.Suspend(false);
        Read("Next DTK 275° in 3 sec");
        Assert.Single(_said.All);
    }

    /// <summary>One read with a caution, a turn and a mode change is one sentence, so none cuts another off.</summary>
    [Fact]
    public void ACautionInTheSameReadDoesNotCutItOff()
    {
        _now = _now.AddSeconds(1.5);
        _watcher.ProcessRows(Rows("Next DTK 275° in 5 sec", "ZIASE, from HEGMI", "AP, HDG, ALT", null, "Caution: L FUEL LOW"));
        Assert.Equal(new[] { "Caution: L FUEL LOW. Track 275 in 5 seconds. Autopilot HDG." }, _said.All);
    }

    [Theory]
    [InlineData(null, false, true)]
    [InlineData(false, false, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    public void TheDa40SaysItInTheAirUnlessMuted(bool? onGround, bool muted, bool said)
        => Assert.Equal(said, CowsDA40Definition.TurnAlertIsSaid(onGround,
            muted ? new HashSet<string> { CowsDA40Definition.TurnAlertKey } : new HashSet<string>()));

    [Theory]
    [InlineData(DA40Variant.NG)]
    [InlineData(DA40Variant.XLS)]
    public void ItHasItsOwnMonitorManagerRow(DA40Variant variant)
    {
        var row = Assert.Single(MSFSBlindAssist.Services.MonitorRowBuilder.Build(new CowsDA40Definition(variant).GetVariables()),
            r => r.Key == CowsDA40Definition.TurnAlertKey);
        Assert.Equal("Turn Alert", row.Label);
        // Its variable is only there to carry the row: it never speaks for itself.
        Assert.Contains(CowsDA40Definition.TurnAlertKey, CowsDA40Definition.SilentCachedReadoutKeys);
    }

    [Fact]
    public void TheAgentWritesTheRowsItReads()
    {
        string agent = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Resources", "coherent-da40-g1000-agent.js"));
        Assert.Contains($"out.push(\"{G1000TurnAlert.Row}\" + at)", agent, StringComparison.Ordinal);
        Assert.Contains($"\"{G1000TurnAlert.TrackRow}\"", agent, StringComparison.Ordinal);
        Assert.Contains($"out.push(\"{G1000TurnAlert.LegRow}\" + bits.join(\", \"))", agent, StringComparison.Ordinal);
    }
}
