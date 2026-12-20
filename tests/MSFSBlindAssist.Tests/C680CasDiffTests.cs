using System.Globalization;
using MSFSBlindAssist.Aircraft.Citation680;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The Sovereign+ CAS: the agent's rows, the tracker's lines and the window text ([C680-51]). The replays use the
/// sequences heard live on 2026-12-10/11 (C680-BUGS: the anti-ice side changes and the takeoff and landing inhibits).
/// </summary>
public class C680CasDiffTests
{
    /// <summary>A shown message: "caution:A/I RATE FAIL:R" keys by severity and alert name, the side is the suffix.</summary>
    private static C680CasMessage M(string spec, bool isNew = false)
    {
        var p = spec.Split(':');
        string text = p.Length > 2 && p[2].Length > 0 ? p[1] + " " + p[2] : p[1];
        return new C680CasMessage(p[0], p[0] + ":" + p[1], text, isNew);
    }

    private static C680CasMessage Hidden(string spec, params string[] by) => M(spec) with { HiddenBy = by };

    private static C680CasSnapshot S(params C680CasMessage[] m) => new(m, Array.Empty<string>());
    private static C680CasSnapshot SI(string[] inhibits, params C680CasMessage[] m) => new(m, inhibits);

    private static List<string> Said(C680CasTracker t, C680CasSnapshot s)
        => t.Step(s).Select(c => C680CasDiff.Phrase(c.Message.Cls, c.Message.Text, c.Posted)).ToList();

    [Fact]
    public void PostedAndClearedAreTheSetDifferences()
    {
        var t = new C680CasTracker();
        t.Accept(S(M("caution:PARK BRAKE LOW PRESS"), M("advisory:NO TAKEOFF")));
        Assert.Equal(new[] { "Warning: ENGINE FIRE L", "Advisory cleared: NO TAKEOFF" },
            Said(t, S(M("caution:PARK BRAKE LOW PRESS"), M("warning:ENGINE FIRE:L"))));
    }

    // The CAS system keys a message by uuid, the screen fallback by text: a poll read from the other source is a new
    // baseline, never every standing message said cleared and then posted again.
    [Fact]
    public void AReadFromAnotherSourceReBaselinesSilently()
    {
        var t = new C680CasTracker();
        t.Accept(C680CasDiff.Parse(new[] { "caution|uuid-park|shown|PARK BRAKE LOW PRESS", "source|system" }));
        Assert.Empty(Said(t, C680CasDiff.Parse(new[] { "caution|PARK BRAKE LOW PRESS|shown|PARK BRAKE LOW PRESS", "source|screen" })));
        Assert.Empty(Said(t, C680CasDiff.Parse(new[] { "caution|uuid-park|shown|PARK BRAKE LOW PRESS", "source|system" })));
        Assert.Equal(new[] { "Caution cleared: PARK BRAKE LOW PRESS" }, Said(t, C680CasDiff.Parse(new[] { "source|system" })));
    }

    [Fact]
    public void TheSourceRowIsRead()
    {
        Assert.Equal("system", C680CasDiff.Parse(new[] { "warning|fire|new|ENGINE FIRE L", "source|system" }).Source);
        Assert.Equal("screen", C680CasDiff.Parse(new[] { "source|screen" }).Source);
        Assert.Null(C680CasDiff.Parse(new[] { "warning: ENGINE FIRE L" }).Source);
    }

    // Without the page's AnnunciationType no severity can be told: the read is unavailable, never every message "status".
    [Fact]
    public void AnUnavailableReadReadsNothing()
    {
        var snap = C680CasDiff.Parse(new[] { "state=unavailable", "why=no msfssdk AnnunciationType on the page" });
        Assert.True(snap.Unavailable);
        Assert.Empty(snap.Messages);
    }

    [Fact]
    public void AClassChangeOnTheSameAlertIsAPostAndAClear()
    {
        var t = new C680CasTracker();
        t.Accept(S(M("advisory:FUEL LEVEL LOW:L-R")));
        Assert.Equal(new[] { "Caution: FUEL LEVEL LOW L-R", "Advisory cleared: FUEL LEVEL LOW L-R" }, Said(t, S(M("caution:FUEL LEVEL LOW:L-R"))));
    }

    [Fact]
    public void ARateFailMovingSidesIsOneLinePerChangeAndOneClear()
    {
        // ESSA hold 2026-12-11 12:42:05-06: heard "Caution: A/I RATE FAIL R", "Caution cleared: A/I RATE FAIL L-R",
        // "Caution cleared: A/I RATE FAIL R" (one caution cleared twice).
        var t = new C680CasTracker();
        t.Accept(S(M("caution:A/I RATE FAIL:L-R")));
        Assert.Equal(new[] { "Caution: A/I RATE FAIL R" }, Said(t, S(M("caution:A/I RATE FAIL:R"))));
        Assert.Equal(new[] { "Caution cleared: A/I RATE FAIL R" }, Said(t, S()));
    }

    [Fact]
    public void AnEngineColdAdvisorySpreadingAndWarmingSaysEachSideOnceAndClearsOnce()
    {
        // ESSA hold 2026-12-11 12:47:16-29: L, then L-R with "cleared L", then R with "cleared L-R", then "cleared R".
        var t = new C680CasTracker();
        t.Accept(S());
        var heard = new List<string>();
        foreach (var side in new[] { "L", "L-R", "R" }) heard.AddRange(Said(t, S(M("advisory:A/I ENGINE COLD:" + side))));
        heard.AddRange(Said(t, S()));
        Assert.Equal(new[] { "Advisory: A/I ENGINE COLD L", "Advisory: A/I ENGINE COLD L-R", "Advisory: A/I ENGINE COLD R", "Advisory cleared: A/I ENGINE COLD R" }, heard);
        Assert.Single(heard, h => h.Contains("cleared", StringComparison.Ordinal));
    }

    [Fact]
    public void TheTakeoffInhibitHidingMessagesSaysNothingAndTheirReturnSaysNothing()
    {
        // ESGG circuit 2026-12-10 15:31:25: at 80 kt six "cleared" lines, then 15:31:43 the same as new.
        string[] topi = { "takeoff-op-inhibit" };
        var before = new[] { M("caution:P/S HEAT ON"), M("caution:PRI STAB TRIM FAIL"), M("advisory:ANTI-ICE ON:ENG/STAB"), M("advisory:FUEL CROSSFEED") };
        var t = new C680CasTracker();
        t.Accept(S(before));
        Assert.Empty(Said(t, SI(topi, before.Select(m => m with { HiddenBy = topi }).ToArray())));
        Assert.Empty(Said(t, SI(topi, before.Select(m => m with { HiddenBy = topi }).ToArray())));
        Assert.Empty(Said(t, S(before)));
    }

    [Fact]
    public void WhatReallyChangedUnderTheInhibitIsSaidOnceWhenItEnds()
    {
        string[] lopi = { "landing-op-inhibit" };
        var t = new C680CasTracker();
        t.Accept(S(M("caution:HYD AUX PUMP ON"), M("advisory:ANTI-ICE ON:ALL")));
        // Short final: both hidden. Then the pump goes off and an engine-cold caution comes, both under the inhibit.
        Assert.Empty(Said(t, SI(lopi, Hidden("caution:HYD AUX PUMP ON", lopi), Hidden("advisory:ANTI-ICE ON:ALL", lopi))));
        Assert.Empty(Said(t, SI(lopi, Hidden("advisory:ANTI-ICE ON:ALL", lopi), Hidden("caution:A/I ENGINE COLD:L-R", lopi))));
        Assert.Empty(Said(t, SI(lopi, Hidden("advisory:ANTI-ICE ON:ALL", lopi), Hidden("caution:A/I ENGINE COLD:L-R", lopi))));
        // Rollout at 45 kt: the inhibit ends.
        Assert.Equal(new[] { "Caution: A/I ENGINE COLD L-R", "Caution cleared: HYD AUX PUMP ON" },
            Said(t, S(M("advisory:ANTI-ICE ON:ALL"), M("caution:A/I ENGINE COLD:L-R"))));
        Assert.Empty(Said(t, S(M("advisory:ANTI-ICE ON:ALL"), M("caution:A/I ENGINE COLD:L-R"))));
    }

    [Fact]
    public void AMessageTheInhibitDoesNotHideIsSaidAtOnce()
    {
        string[] topi = { "takeoff-op-inhibit" };
        var t = new C680CasTracker();
        t.Accept(S(M("caution:P/S HEAT ON")));
        Assert.Equal(new[] { "Warning: ENGINE FIRE L" }, Said(t, SI(topi, Hidden("caution:P/S HEAT ON", topi), M("warning:ENGINE FIRE:L"))));
        Assert.Equal(new[] { "Warning cleared: ENGINE FIRE L" }, Said(t, SI(topi, Hidden("caution:P/S HEAT ON", topi))));
    }

    [Fact]
    public void AMessageThatCameAndWentUnderTheInhibitIsNeverSaid()
    {
        string[] topi = { "takeoff-op-inhibit" };
        var t = new C680CasTracker();
        t.Accept(S());
        Assert.Empty(Said(t, SI(topi, Hidden("caution:FUEL BST PUMP ON:L", topi))));
        Assert.Empty(Said(t, SI(topi)));
        Assert.Empty(Said(t, S()));
    }

    [Fact]
    public void AgentRowsParseWithKeysStatesAndInhibits()
    {
        var snap = C680CasDiff.Parse(new[]
        {
            "caution|uuid-7|new|A/I RATE FAIL R",
            "advisory|uuid-9|hidden:takeoff-op-inhibit+landing-op-inhibit|FUEL CROSSFEED",
            "inhibit|takeoff-op-inhibit",
            "warning: ENGINE FIRE L",
        });
        Assert.Equal(new[] { "takeoff-op-inhibit" }, snap.ActiveInhibits);
        Assert.Equal(new C680CasMessage("caution", "caution:uuid-7", "A/I RATE FAIL R", New: true), snap.Messages[0]);
        Assert.Equal(new[] { "takeoff-op-inhibit", "landing-op-inhibit" }, snap.Messages[1].HiddenBy);
        Assert.Equal(("warning", "warning:ENGINE FIRE L", "ENGINE FIRE L"), (snap.Messages[2].Cls, snap.Messages[2].Key, snap.Messages[2].Text));
        Assert.Equal(2, snap.Shown.Count);
    }

    [Fact]
    public void EveryMessageIsReadPastTheTwelveTheScreenShows()
    {
        var rows = Enumerable.Range(1, 15).Select(i => "advisory|u" + i + "|shown|MESSAGE " + i).ToList();
        Assert.Equal(15, C680CasDiff.Parse(rows).Shown.Count);
    }

    [Fact]
    public void PhrasesLeadWithTheClass()
    {
        Assert.Equal("Warning: ENGINE FIRE L", C680CasDiff.Phrase("warning", "ENGINE FIRE L", posted: true));
        Assert.Equal("Caution cleared: PARK BRAKE ON", C680CasDiff.Phrase("caution", "PARK BRAKE ON", posted: false));
        Assert.Equal("Advisory: NO TAKEOFF", C680CasDiff.Phrase("advisory", "NO TAKEOFF", posted: true));
    }

    [Fact]
    public void DuplicatesInOneSnapshotCountOnce()
    {
        var t = new C680CasTracker();
        t.Accept(S());
        Assert.Single(Said(t, S(M("status:P/S HEAT ON"), M("status:P/S HEAT ON"))));
    }

    [Fact]
    public void ABaselineSaysItsWarningsThenCautionsOnce()
    {
        var said = C680CasDiff.BaselineAlerts(new[] { M("advisory:NO TAKEOFF"), M("caution:PRI STAB TRIM FAIL"), M("status:P/S HEAT ON"),
            M("warning:ENGINE FIRE:L"), M("caution:PARK BRAKE LOW PRESS"), M("caution:PRI STAB TRIM FAIL") });
        Assert.Equal(new[] { "ENGINE FIRE L", "PRI STAB TRIM FAIL", "PARK BRAKE LOW PRESS" }, said.Select(m => m.Text));
    }

    [Fact]
    public void ABaselineOfAdvisoriesAndStatusSaysNothing()
    {
        Assert.Empty(C680CasDiff.BaselineAlerts(new[] { M("advisory:NO TAKEOFF"), M("status:P/S HEAT ON") }));
        Assert.Empty(C680CasDiff.BaselineAlerts(Array.Empty<C680CasMessage>()));
    }

    [Fact]
    public void WindowLinesOrderBySeverityAndMarkUnacknowledged()
    {
        Assert.Equal(("caution", "FUEL IMBALANCE"), C680CasDiff.ParseRow("caution: FUEL IMBALANCE"));
        Assert.Equal(("status", "CHECK CAS"), C680CasDiff.ParseRow("CHECK CAS"));
        var lines = C680CasDiff.Lines(new[] { M("advisory:NO TAKEOFF"), M("warning:ENGINE FIRE:L", isNew: true), M("caution:FUEL IMBALANCE") });
        Assert.Equal(new[] { "Warning: ENGINE FIRE L, new", "Caution: FUEL IMBALANCE", "Advisory: NO TAKEOFF" }, lines);
        Assert.Equal(new[] { "No CAS messages" }, C680CasDiff.Lines(Array.Empty<C680CasMessage>()));
    }

    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void TheEisTrimRowSpeaksTheStabilizerAsTheCallOutInAnyCulture(string culture)
    {
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = new CultureInfo(culture);
            Assert.Equal("TRIM: stabilizer 4.0 nose up, takeoff band; aileron 2.5, takeoff band; rudder 0.0, takeoff band", C680Trim.EisRow(4.04, 2.5, -0.01, onGround: true));
            Assert.Equal("TRIM: stabilizer 1.0 nose up, amber; aileron -31.0, amber; rudder 40.0, amber", C680Trim.EisRow(1.0, -31, 40, onGround: true));
            Assert.Equal("TRIM: stabilizer 0.5 nose down; aileron 0.0; rudder 1.2", C680Trim.EisRow(-0.5, 0, 1.2, onGround: false));
        }
        finally { CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = saved; }
    }

    [Fact]
    public void TheTrimRowReplacesThePagesSignedStabilizer()
    {
        var rows = new List<string> { "N1% 85.2 85.3", "TRIM: stabilizer -4.0", "FUEL QTY: total 9900 LBS" };
        var withTrim = SkywardC680Definition.WithTrimRow(rows, (4.0, 0, 0), onGround: false);
        Assert.Equal("TRIM: stabilizer 4.0 nose up; aileron 0.0; rudder 0.0", withTrim[1]);
        Assert.Equal(rows, SkywardC680Definition.WithTrimRow(rows, null, onGround: false));
    }
}
