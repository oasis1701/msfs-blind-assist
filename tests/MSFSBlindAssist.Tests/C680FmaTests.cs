using System.Globalization;
using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Aircraft.Citation680;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The C680 FMA: the agent's rows → the PFD's slot texts (as the Sovereign PFD plugin draws them) →
/// what is spoken, and when (baseline-first, the 300 ms settle, a reconnect). The rows' first case is
/// the live agent's own reply on the ground, 2026-12-05 (MSFS 2020).
/// </summary>
public class C680FmaTests
{
    private static readonly string[] GroundRows =
    {
        "session=467979174", "state=ok", "lateralActive=NONE", "lateralArmed=NONE", "lateralModeFailed=0",
        "verticalActive=NONE", "verticalArmed=NONE", "verticalApproachArmed=NONE", "verticalAltitudeArmed=NONE",
        "altitudeCaptureArmed=0", "vnavState=OFF", "vnavPathMode=None", "atStatus=Off", "atActive=", "atArmed=", "cws=0",
    };

    private static C680FmaData Data(string lat = "NONE", string latArmed = "NONE", string vert = "NONE", string vertArmed = "NONE",
        string appr = "NONE", string alt = "NONE", bool cap = false, string vnav = "OFF", string path = "None",
        string at = "", string atArmed = "", bool cws = false, string session = "s1")
        => new(session, lat, latArmed, vert, vertArmed, appr, alt, cap, vnav, path, at, atArmed, true, cws);

    private static C680FmaReading R(string lat = "NONE", string latArmed = "NONE", string vert = "NONE", string vertArmed = "NONE",
        string appr = "NONE", string alt = "NONE", bool cap = false, string vnav = "OFF", string path = "None",
        string at = "", string atArmed = "", bool cws = false)
        => C680FmaText.Read(Data(lat, latArmed, vert, vertArmed, appr, alt, cap, vnav, path, at, atArmed, cws));

    // ---- parsing

    [Fact]
    public void TheLiveGroundReplyParsesToABlankFma()
    {
        var d = C680FmaData.Parse(GroundRows, out var why);
        Assert.Null(why);
        Assert.NotNull(d);
        Assert.Equal("467979174", d!.Session);
        Assert.Equal(C680FmaReading.Blank, C680FmaText.Read(d));
        Assert.True(d.AtAvailable);
    }

    [Fact]
    public void AnUnavailablePageGivesNoDataAndItsReason()
    {
        Assert.Null(C680FmaData.Parse(new[] { "session=1", "state=unavailable", "why=no autopilot" }, out var why));
        Assert.Equal("no autopilot", why);
        Assert.Null(C680FmaData.Parse(Array.Empty<string>(), out why));
        Assert.Equal("no reply", why);
    }

    [Fact]
    public void MissingAutothrottleDataReadsBlankAndIsFlagged()
    {
        var rows = GroundRows.Where(r => !r.StartsWith("at", StringComparison.Ordinal)).Append("atStatus=unavailable").ToArray();
        var d = C680FmaData.Parse(rows, out _)!;
        Assert.False(d.AtAvailable);
        Assert.Equal("", d.AtActive);
    }

    // ---- names: the PFD's words, derived from the page's enum names

    [Theory]
    [InlineData("GPSS", "FMS")]
    [InlineData("ROLL", "ROL")]
    [InlineData("LEVEL", "LVL")]
    [InlineData("HEADING", "HDG")]
    [InlineData("LOC", "LOC")]
    [InlineData("VOR", "VOR")]
    [InlineData("BC", "BC")]
    [InlineData("TO", "TO")]
    [InlineData("GA", "GA")]
    [InlineData("#899", "ROL")]
    [InlineData("NONE", "")]
    [InlineData("FMS_LOC", "FMS LOC")]   // a name the table does not know is the page's own name
    public void LateralModesReadAsThePfdDrawsThem(string name, string drawn)
        => Assert.Equal(drawn, R(lat: name).LateralActive);

    [Fact]
    public void TakeoffAndGoAroundAreNeverDrawnArmed()
    {
        Assert.Equal("", R(latArmed: "TO").LateralArmed);
        Assert.Equal("FMS", R(latArmed: "GPSS").LateralArmed);
    }

    [Theory]
    [InlineData("PITCH", "NONE", "PIT")]
    [InlineData("#898", "NONE", "PIT")]
    [InlineData("LEVEL", "NONE", "LVL")]
    [InlineData("VS", "NONE", "VS")]
    [InlineData("FLC", "NONE", "FLC")]
    [InlineData("CAP", "ALTS", "ALTS")]
    [InlineData("CAP", "ALTV", "ALTV")]
    [InlineData("CAP", "NONE", "ALT")]
    [InlineData("GP", "NONE", "GP")]
    public void VerticalModesReadAsThePfdDrawsThem(string mode, string altitude, string drawn)
        => Assert.Equal(drawn, R(vert: mode, alt: altitude).VerticalActive);

    [Fact]
    public void TheArmedAltitudeCaptureIsAltsOrAltv()
    {
        Assert.Equal("ALTS", R(vert: "VS", alt: "ALTS", cap: true).VerticalArmed);
        Assert.Equal("ALTV", R(vert: "PATH", alt: "ALTV").VerticalArmed);   // while PATH flies, the capture is armed
        Assert.Equal("", R(vert: "VS").VerticalArmed);
    }

    [Fact]
    public void PathIsArmedOnlyWhileVnavSaysSo()
    {
        Assert.Equal("PATH", R(vert: "ALT", vertArmed: "PATH", path: "PathArmed").VerticalArmed);
        Assert.Equal("", R(vert: "ALT", vertArmed: "PATH", path: "None").VerticalArmed);
    }

    [Fact]
    public void VnavsVReadsWithItsVerticalSlot()
    {
        Assert.Equal("VPATH", R(vert: "PATH", vnav: "ACTIVE").VerticalActive);
        Assert.Equal("VPATH", R(vert: "ALT", vertArmed: "PATH", path: "PathArmed", vnav: "ARMED").VerticalArmed);
        Assert.Equal("ALT", R(vert: "ALT", vertArmed: "PATH", path: "PathArmed", vnav: "ARMED").VerticalActive);
    }

    [Fact]
    public void TheApproachSlotShowsGsOrGpAndThePathBehindACapture()
    {
        Assert.Equal("GS", R(appr: "GS").ApproachArmed);
        Assert.Equal("GP/V", R(appr: "GP", vertArmed: "PATH", cap: true, alt: "ALTV").ApproachArmed);
        Assert.Equal("PATH", R(vertArmed: "PATH", cap: true, alt: "ALTV").ApproachArmed);
    }

    // ---- what is said

    [Fact]
    public void ArmedThenCapturedSaysEachOnce()
    {
        var hdg = R(lat: "HEADING");
        var locArmed = R(lat: "HEADING", latArmed: "LOC");
        var loc = R(lat: "LOC");
        Assert.Equal("LOC armed", C680FmaSpeech.Change(hdg, locArmed));
        Assert.Equal("LOC", C680FmaSpeech.Change(locArmed, loc));
    }

    // The PFD draws VNAV's V alone when VNAV is armed with no vertical mode armed (PFD.js vnavArmedText): spoken "VNAV".
    [Fact]
    public void ALoneVnavVReadsVnav()
    {
        var alt = R(vert: "ALT", lat: "LOC");
        var vArmed = R(vert: "ALT", lat: "LOC", vnav: "ARMED");
        Assert.Equal("V", vArmed.VerticalArmed);
        Assert.Equal("VNAV armed", C680FmaSpeech.Change(alt, vArmed));
        Assert.Equal("VNAV disarmed", C680FmaSpeech.Change(vArmed, alt));
        Assert.Contains("Vertical: ALT, VNAV armed", C680FmaSpeech.Rows(vArmed));
    }

    [Fact]
    public void ChangesThatLandTogetherAreOneLine()
        => Assert.Equal("LOC, GS armed", C680FmaSpeech.Change(R(lat: "HEADING", latArmed: "LOC", vert: "ALT"), R(lat: "LOC", vert: "ALT", appr: "GS")));

    [Fact]
    public void GlideslopeCaptureSaysGsAlone()
        => Assert.Equal("GS", C680FmaSpeech.Change(R(lat: "LOC", vert: "ALT", appr: "GS"), R(lat: "LOC", vert: "GS")));

    [Fact]
    public void AltitudeCaptureGoesAltsArmedThenAltsThenAlt()
    {
        var vs = R(vert: "VS");
        var armed = R(vert: "VS", alt: "ALTS", cap: true);
        var capturing = R(vert: "CAP", alt: "ALTS");
        var holding = R(vert: "ALT");
        Assert.Equal("ALTS armed", C680FmaSpeech.Change(vs, armed));
        Assert.Equal("ALTS", C680FmaSpeech.Change(armed, capturing));
        Assert.Equal("ALT", C680FmaSpeech.Change(capturing, holding));
    }

    [Fact]
    public void VnavPathActivatingSaysVpath()
        => Assert.Equal("VPATH, ALTV armed", C680FmaSpeech.Change(
            R(vert: "ALT", vertArmed: "PATH", path: "PathArmed", vnav: "ARMED"),
            R(vert: "PATH", alt: "ALTV", vnav: "ACTIVE")));

    [Fact]
    public void AnArmedModeThatClearsWithoutCaptureIsDisarmed()
        => Assert.Equal("LOC disarmed", C680FmaSpeech.Change(R(lat: "HEADING", latArmed: "LOC"), R(lat: "HEADING")));

    [Fact]
    public void AModeThatGoesBlankIsOff()
        => Assert.Equal("ROL off, PIT off", C680FmaSpeech.Change(R(lat: "ROLL", vert: "PITCH"), C680FmaReading.Blank));

    [Fact]
    public void AutothrottleModesUseTheirDisplayedText()
    {
        Assert.Equal("SPD", C680FmaSpeech.Change(C680FmaReading.Blank, R(at: "SPD")));
        Assert.Equal("TO", C680FmaSpeech.Change(R(at: "SPD"), R(at: "TO")));
    }

    [Fact]
    public void CwsIsSaidOnAndOff()
    {
        Assert.Equal("CWS", C680FmaSpeech.Change(R(lat: "ROLL"), R(lat: "ROLL", cws: true)));
        Assert.Equal("CWS off", C680FmaSpeech.Change(R(lat: "ROLL", cws: true), R(lat: "ROLL")));
    }

    [Fact]
    public void NothingHeardChangedSaysNothing()
        => Assert.Null(C680FmaSpeech.Change(R(lat: "GPSS"), R(lat: "GPSS")));

    [Fact]
    public void TheReadableRowHoldsTheWholeFma()
    {
        Assert.Equal("Autothrottle: SPD. Lateral: FMS, LOC armed. Vertical: VPATH, ALTV armed, GS armed",
            C680FmaSpeech.Line(R(lat: "GPSS", latArmed: "LOC", vert: "PATH", alt: "ALTV", appr: "GS", vnav: "ACTIVE", at: "SPD")));
        Assert.Equal("Autothrottle: none. Lateral: none. Vertical: none", C680FmaSpeech.Line(C680FmaReading.Blank));
    }

    [Fact]
    public void TheWindowListsOneRowPerSlot()
    {
        Assert.Equal(new[] { "Autothrottle: none", "Lateral: HDG", "Vertical: PIT, ALTS armed" },
            C680FmaSpeech.Rows(R(lat: "HEADING", vert: "PITCH", alt: "ALTS", cap: true)));
        Assert.Equal("CWS", C680FmaSpeech.Rows(R(lat: "ROLL", cws: true)).Last());
    }

    // ---- a press in the Ctrl+P window: the button's name change confirms it, the FMA adds only the rest

    [Fact]
    public void APressedModeIsNotRepeatedByTheFma()
    {
        Assert.Null(C680FmaSpeech.Change(R(lat: "ROLL"), R(lat: "HEADING"), "HDG", out bool removed));
        Assert.True(removed);
        Assert.Equal("ALTS disarmed", C680FmaSpeech.Change(R(vert: "VS", alt: "ALTS", cap: true), R(vert: "ALT"), "ALT", out _));
    }

    [Fact]
    public void WhatTheButtonCannotSayStillSpeaks()
    {
        Assert.Equal("ROL", C680FmaSpeech.Change(R(lat: "HEADING"), R(lat: "ROLL"), "HDG", out bool removed));   // HDG off
        Assert.False(removed);
        Assert.Equal("FMS armed", C680FmaSpeech.Change(R(lat: "ROLL"), R(lat: "ROLL", latArmed: "GPSS"), "NAV", out _));
    }

    private static string? ChangeAfterPress(C680FmaReading before, C680FmaReading after, string label, bool turnedOn)
        => C680FmaSpeech.Change(before, after, new[] { label }, out _, turnedOn ? new[] { label } : Array.Empty<string>());

    // 2026-12-17 13:16:37, in flight: APR pressed, "LOC armed, GS armed" said, then the reader read the button's new name,
    // "APR: LOC armed, GS armed". The button's name holds the FMA's words, so they are the press's echo.
    [Fact]
    public void AnApproachPressTurnedOnIsNotRepeatedInTheFmasWords()
    {
        var before = R(lat: "HEADING", vert: "ALT");
        var armed = R(lat: "HEADING", latArmed: "LOC", vert: "ALT", appr: "GS");
        Assert.Equal("LOC armed, GS armed", C680FmaSpeech.Change(before, armed));              // by itself: said
        Assert.Null(ChangeAfterPress(before, armed, "APR", turnedOn: true));                   // pressed: the button said it
        Assert.Equal(new[] { "LOC armed", "GS armed" }, C680ModeButtons.EchoParts("APR", armed));
        // The localizer captured at once: "LOC" active and "GS armed" are both in the button's name.
        Assert.Null(ChangeAfterPress(before, R(lat: "LOC", vert: "ALT", appr: "GS"), "APR", turnedOn: true));
        // The capture later is the FMA's to say: no press is waiting by then.
        Assert.Equal("LOC", C680FmaSpeech.Change(armed, R(lat: "LOC", vert: "ALT", appr: "GS")));
    }

    [Fact]
    public void ANavOrAltPressTurnedOnIsNotRepeatedInTheFmasWordsEither()
    {
        Assert.Null(ChangeAfterPress(R(lat: "ROLL"), R(lat: "ROLL", latArmed: "GPSS"), "NAV", turnedOn: true));      // "NAV: FMS armed"
        Assert.Null(ChangeAfterPress(R(lat: "ROLL"), R(lat: "GPSS"), "NAV", turnedOn: true));                        // "NAV: FMS"
        // What else changed with the press still speaks.
        Assert.Equal("ALTS disarmed", ChangeAfterPress(R(lat: "ROLL", vert: "VS", alt: "ALTS", cap: true), R(lat: "ROLL", latArmed: "GPSS", vert: "VS"), "NAV", turnedOn: true));
    }

    [Fact]
    public void AModePressedOffStillLetsTheFmaSayWhatTookItsPlace()
    {
        // NAV off: the button reads "NAV: Off"; "ROL" is news.
        Assert.Equal("ROL", ChangeAfterPress(R(lat: "GPSS"), R(lat: "ROLL"), "NAV", turnedOn: false));
        // APR off: the button reads "APR: Off"; the disarms are the FMA's.
        Assert.Equal("LOC disarmed, GS disarmed",
            ChangeAfterPress(R(lat: "HEADING", latArmed: "LOC", vert: "ALT", appr: "GS"), R(lat: "HEADING", vert: "ALT"), "APR", turnedOn: false));
    }

    [Fact]
    public void TheAnnouncerLeavesOutAnApproachPressTurnedOn()
    {
        var a = new C680FmaAnnouncer();
        var before = R(lat: "HEADING", vert: "ALT");
        var armed = R(lat: "HEADING", latArmed: "LOC", vert: "ALT", appr: "GS");
        a.Sample(before, "s1", 0, false);
        a.NotePress("APR", 100, turnedOn: true);
        a.Sample(armed, "s1", 600, false);
        Assert.Null(a.Sample(armed, "s1", 900, false));
        // The capture, later: said.
        var captured = R(lat: "LOC", vert: "ALT", appr: "GS");
        a.Sample(captured, "s1", 5000, false);
        Assert.Equal("LOC", a.Sample(captured, "s1", 5300, false));
    }

    [Fact]
    public void AButtonThatWordsNothingFromTheFmaHasNoEchoParts()
    {
        Assert.Empty(C680ModeButtons.EchoParts("HDG", R(lat: "HEADING")));
        Assert.Empty(C680ModeButtons.EchoParts("AP", R(lat: "HEADING")));
        Assert.Empty(C680ModeButtons.EchoParts("no such button", R(lat: "HEADING")));
    }

    // A line held through the flare is put together again at release from what the pilot last heard. A mode pressed in
    // the Ctrl+P window meanwhile was said by its button, and was said again in that line.
    [Fact]
    public void AModePressedDuringTheFlareHoldIsNotSaidAgainAtRelease()
    {
        var a = new C680FmaAnnouncer();
        var heard = R(lat: "ROLL", vert: "VS");
        a.Sample(heard, "s1", 0, false);
        // 1.0 s: the vertical mode changes by itself; its line is held by the flare window from here.
        var held = R(lat: "ROLL", vert: "ALT");
        a.Sample(held, "s1", 700, false);
        Assert.Equal("ALT", a.Sample(held, "s1", 1000, false));
        // 2.0 s: the pilot presses HDG; the button says it, the FMA leaves it out.
        a.NotePress("HDG", 2000);
        var now = R(lat: "HEADING", vert: "ALT");
        a.Sample(now, "s1", 2300, false);
        Assert.Null(a.Sample(now, "s1", 2600, false));
        Assert.Equal(new[] { "HDG" }, a.EchoedSince(1000));
        // At release the held line is every slot that differs from what was heard, less what the button said.
        Assert.Equal("HDG, ALT", C680FmaSpeech.Change(heard, now));
        Assert.Equal("ALT", C680FmaSpeech.ChangeWithout(heard, now, a.EchoedSince(1000)));
    }

    [Fact]
    public void WhatAPressedButtonSaidIsKeptOnlyForLinesHeldSinceAndNotForLong()
    {
        var a = new C680FmaAnnouncer();
        a.Sample(R(lat: "ROLL"), "s1", 0, false);
        a.NotePress("HDG", 100);
        a.Sample(R(lat: "HEADING"), "s1", 300, false);
        Assert.Null(a.Sample(R(lat: "HEADING"), "s1", 600, false));
        Assert.Equal(new[] { "HDG" }, a.EchoedSince(0));
        Assert.Empty(a.EchoedSince(601));    // a line held after the press does not leave the mode out
        // Past the memory the entry goes with the next echo.
        long later = 600 + C680FmaAnnouncer.EchoMemoryMs + 1000;
        a.NotePress("VS", later);
        a.Sample(R(lat: "HEADING", vert: "VS"), "s1", later + 100, false);
        Assert.Null(a.Sample(R(lat: "HEADING", vert: "VS"), "s1", later + 400, false));
        Assert.Equal(new[] { "VS" }, a.EchoedSince(0));
    }

    [Fact]
    public void AHeldLineStillSaysAModeThatReadsOtherwiseNow()
    {
        // APR pressed during the hold said "LOC armed, GS armed"; the localizer then captured by itself: "LOC" is news.
        var heard = R(lat: "HEADING", vert: "ALT");
        var now = R(lat: "LOC", vert: "ALT", appr: "GS");
        Assert.Equal("LOC", C680FmaSpeech.ChangeWithout(heard, now, new[] { "LOC armed", "GS armed" }));
        Assert.Null(C680FmaSpeech.ChangeWithout(heard, heard, new[] { "HDG" }));
    }

    [Theory]
    [InlineData("C680_AP_HDG", "HEADING", "lat")]
    [InlineData("C680_AP_BC", "BC", "lat")]
    [InlineData("C680_AP_ALT", "ALT", "vert")]
    [InlineData("C680_AP_VS", "VS", "vert")]
    [InlineData("C680_AP_FLC", "FLC", "vert")]
    public void APanelOrWindowSetEchoesByTheModeThePfdShows(string row, string mode, string axis)
    {
        // The label a set of this row notes (panel combo or Ctrl+P) is the PFD's word for the mode it engages,
        // so the FMA's repeat of the pick is what leaves; NAV and APR engage modes with other names and stay spoken.
        string label = SkywardC680Definition.FmaEchoLabel(new SkywardC680Definition().GetVariables()[row]);
        var after = axis == "lat" ? R(lat: mode) : R(vert: mode);
        Assert.Equal(axis == "lat" ? after.LateralActive : after.VerticalActive, label);
        Assert.Null(C680FmaSpeech.Change(C680FmaReading.Blank, after, label, out _));
    }

    [Fact]
    public void TheAnnouncerHoldsAPressEchoOnceAndOnlyBriefly()
    {
        var a = new C680FmaAnnouncer();
        a.Sample(R(lat: "ROLL"), "s1", 0, false);
        a.NotePress("HDG", 100);
        a.Sample(R(lat: "HEADING"), "s1", 600, false);
        Assert.Null(a.Sample(R(lat: "HEADING"), "s1", 900, false));    // the echo: the button already said "HDG: On"
        a.Sample(R(lat: "ROLL"), "s1", 1000, false);
        Assert.Equal("ROL", a.Sample(R(lat: "ROLL"), "s1", 1300, false));
        a.Sample(R(lat: "HEADING"), "s1", 1400, false);
        Assert.Equal("HDG", a.Sample(R(lat: "HEADING"), "s1", 1700, false));   // consumed: a later HDG speaks
        a.NotePress("VS", 2000);
        a.Sample(R(lat: "HEADING", vert: "VS"), "s1", 2000 + C680FmaAnnouncer.PressEchoMs + 100, false);
        Assert.Equal("VS", a.Sample(R(lat: "HEADING", vert: "VS"), "s1", 2000 + C680FmaAnnouncer.PressEchoMs + 400, false));   // expired
    }

    // The Ctrl+P window closed before the HDG button showed "HDG: On": the reader never read it, so the FMA says it.
    [Fact]
    public void AForgottenPressIsSaidInFull()
    {
        var a = new C680FmaAnnouncer();
        a.Sample(R(lat: "ROLL"), "s1", 0, false);
        a.NotePress("HDG", 100);
        a.ForgetPress("HDG");
        a.Sample(R(lat: "HEADING"), "s1", 600, false);
        Assert.Equal("HDG", a.Sample(R(lat: "HEADING"), "s1", 900, false));
    }

    [Fact]
    public void TwoQuickPressesEachLeaveOutTheirOwnEcho()
    {
        // HDG then ALT pressed before the FMA settled: the one settled line repeats both, so neither is said again.
        var a = new C680FmaAnnouncer();
        a.Sample(R(lat: "ROLL", vert: "PITCH"), "s1", 0, false);
        a.NotePress("HDG", 100);
        a.NotePress("ALT", 200);
        a.Sample(R(lat: "HEADING", vert: "ALT"), "s1", 500, false);
        Assert.Null(a.Sample(R(lat: "HEADING", vert: "ALT"), "s1", 800, false));
        // Both were consumed: a later change back to HDG speaks.
        a.Sample(R(lat: "ROLL", vert: "ALT"), "s1", 900, false);
        Assert.Equal("ROL", a.Sample(R(lat: "ROLL", vert: "ALT"), "s1", 1200, false));
        a.Sample(R(lat: "HEADING", vert: "ALT"), "s1", 1300, false);
        Assert.Equal("HDG", a.Sample(R(lat: "HEADING", vert: "ALT"), "s1", 1600, false));
    }

    [Fact]
    public void AnEchoThatTookNothingWaitsForItsChange()
    {
        // ALT is pressed, but the FMA's next change is HDG (from elsewhere): HDG speaks, and ALT's echo waits.
        var a = new C680FmaAnnouncer();
        a.Sample(R(lat: "ROLL", vert: "PITCH"), "s1", 0, false);
        a.NotePress("ALT", 100);
        a.Sample(R(lat: "HEADING", vert: "PITCH"), "s1", 200, false);
        Assert.Equal("HDG", a.Sample(R(lat: "HEADING", vert: "PITCH"), "s1", 500, false));
        a.Sample(R(lat: "HEADING", vert: "ALT"), "s1", 600, false);
        Assert.Null(a.Sample(R(lat: "HEADING", vert: "ALT"), "s1", 900, false));
    }

    [Fact]
    public void TheWordsDoNotDependOnTheCulture()
    {
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            Assert.Equal("Autothrottle: none. Lateral: FMS. Vertical: VPATH, ALTV armed",
                C680FmaSpeech.Line(R(lat: "GPSS", vert: "PATH", alt: "ALTV", vnav: "ACTIVE")));
        }
        finally { CultureInfo.CurrentCulture = saved; }
    }

    // ---- when it is said

    [Fact]
    public void TheFirstReadIsASilentBaseline()
    {
        var a = new C680FmaAnnouncer();
        Assert.Null(a.Sample(R(lat: "HEADING", vert: "ALT"), "s1", 0, muted: false));
        Assert.Null(a.Sample(R(lat: "HEADING", vert: "ALT"), "s1", 1000, muted: false));
        Assert.Equal(R(lat: "HEADING", vert: "ALT"), a.Current);
    }

    [Fact]
    public void AChangeSpeaksOnceItHasHeld300Ms()
    {
        var a = new C680FmaAnnouncer();
        a.Sample(R(lat: "HEADING"), "s1", 0, false);
        Assert.Null(a.Sample(R(lat: "HEADING", latArmed: "LOC"), "s1", 100, false));
        Assert.Null(a.Sample(R(lat: "HEADING", latArmed: "LOC"), "s1", 300, false));
        Assert.Equal("LOC armed", a.Sample(R(lat: "HEADING", latArmed: "LOC"), "s1", 400, false));
        Assert.Null(a.Sample(R(lat: "HEADING", latArmed: "LOC"), "s1", 900, false));   // said once
    }

    [Fact]
    public void ChangesInsideOneSettleComeOutAsOneLine()
    {
        var a = new C680FmaAnnouncer();
        a.Sample(R(lat: "HEADING", latArmed: "LOC", vert: "ALT"), "s1", 0, false);
        Assert.Null(a.Sample(R(lat: "LOC", vert: "ALT"), "s1", 100, false));
        Assert.Null(a.Sample(R(lat: "LOC", vert: "ALT", appr: "GS"), "s1", 200, false));
        Assert.Null(a.Sample(R(lat: "LOC", vert: "ALT", appr: "GS"), "s1", 400, false));
        Assert.Equal("LOC, GS armed", a.Sample(R(lat: "LOC", vert: "ALT", appr: "GS"), "s1", 500, false));
    }

    [Fact]
    public void AChangeThatRevertsInsideTheSettleSaysNothing()
    {
        var a = new C680FmaAnnouncer();
        a.Sample(R(lat: "HEADING"), "s1", 0, false);
        Assert.Null(a.Sample(R(lat: "ROLL"), "s1", 100, false));
        Assert.Null(a.Sample(R(lat: "HEADING"), "s1", 200, false));
        Assert.Null(a.Sample(R(lat: "HEADING"), "s1", 800, false));
    }

    [Fact]
    public void AReconnectIsANewSilentBaseline()
    {
        var a = new C680FmaAnnouncer();
        a.Sample(R(lat: "HEADING"), "s1", 0, false);
        Assert.Null(a.Sample(R(lat: "LOC"), "s2", 100, false));   // new agent session: baseline, not a change
        Assert.Null(a.Sample(R(lat: "LOC"), "s2", 600, false));
        Assert.Equal(R(lat: "LOC"), a.Current);
    }

    [Fact]
    public void AnUnreadableFmaForgetsAndReBaselines()
    {
        var a = new C680FmaAnnouncer();
        a.Sample(R(lat: "HEADING"), "s1", 0, false);
        Assert.Null(a.Sample(null, "s1", 100, false));
        Assert.Null(a.Current);
        Assert.Null(a.Sample(R(lat: "LOC"), "s1", 200, false));
        Assert.Null(a.Sample(R(lat: "LOC"), "s1", 700, false));
    }

    [Fact]
    public void AMutedAnnouncerTracksButSaysNothing()
    {
        var a = new C680FmaAnnouncer();
        a.Sample(R(lat: "HEADING"), "s1", 0, false);
        a.Sample(R(lat: "LOC"), "s1", 100, muted: true);
        Assert.Null(a.Sample(R(lat: "LOC"), "s1", 500, muted: true));
        Assert.Null(a.Sample(R(lat: "LOC"), "s1", 900, muted: false));   // already taken in while muted
        Assert.Equal(R(lat: "LOC"), a.Current);
    }

    // ---- the monitor's feed

    private static string[] Rows(string lateral, string session = "s1", string vnav = "OFF", string path = "None")
        => GroundRows.Select(r => r.StartsWith("session=", StringComparison.Ordinal) ? "session=" + session
            : r.StartsWith("lateralActive=", StringComparison.Ordinal) ? "lateralActive=" + lateral
            : r.StartsWith("vnavState=", StringComparison.Ordinal) ? "vnavState=" + vnav
            : r.StartsWith("vnavPathMode=", StringComparison.Ordinal) ? "vnavPathMode=" + path : r).ToArray();

    [Fact]
    public void RowsTheClientHeldBeforeTheMonitorStartedAreTheBaseline()
    {
        // The monitor hands the feed the client's CurrentRows at construction: the first sample then reads them.
        var feed = new C680FmaFeed(_ => { });
        feed.Rows(Rows("HEADING"));
        Assert.Null(feed.Sample(connected: true, 0, muted: false));
        Assert.Equal("Autothrottle: none. Lateral: HDG. Vertical: none", feed.StateLine);
        feed.Rows(Rows("LOC"));
        feed.Sample(true, 100, false);
        Assert.Equal("LOC", feed.Sample(true, 400, false));   // the next change is spoken, not swallowed as a baseline
    }

    [Fact]
    public void AnUnconnectedClientReadsAsNoFmaAndSaysNothing()
    {
        var feed = new C680FmaFeed(_ => { });
        feed.Rows(Rows("HEADING"));
        Assert.Null(feed.Sample(connected: false, 0, false));
        Assert.Equal("FMA not available", feed.StateLine);
        Assert.Null(feed.Sample(true, 100, false));   // reconnected: a silent baseline again
        Assert.Null(feed.Sample(true, 900, false));
    }

    [Fact]
    public void UnnamedVnavStatesAreLoggedOnce()
    {
        var log = new List<string>();
        var feed = new C680FmaFeed(log.Add);
        feed.Rows(Rows("HEADING", vnav: "#2", path: "#1"));
        feed.Rows(Rows("LOC", vnav: "#2", path: "#1"));
        Assert.Equal(2, log.Count);
        Assert.Contains(log, m => m.Contains("FmaVNavState", StringComparison.Ordinal));
        Assert.Contains(log, m => m.Contains("VNavPathMode", StringComparison.Ordinal));
    }

    [Fact]
    public void AnUnavailablePageIsLoggedOnceWithItsReason()
    {
        var log = new List<string>();
        var feed = new C680FmaFeed(log.Add);
        feed.Rows(new[] { "session=1", "state=unavailable", "why=no autopilot" });
        feed.Rows(new[] { "session=1", "state=unavailable", "why=no autopilot" });
        Assert.Contains("no autopilot", Assert.Single(log), StringComparison.Ordinal);
        Assert.Null(feed.Sample(true, 0, false));
    }

    // ---- the rows

    [Fact]
    public void TheModeRowsReadWhatTheG3000Writes()
    {
        var v = new SkywardC680Definition().GetVariables();
        Assert.Equal("WTAP_Garmin_Nav_Mode_On", v["C680_AP_NAV"].Name);
        Assert.Equal("WTAP_Garmin_Approach_Mode_On", v["C680_AP_APR"].Name);
        Assert.Equal("WTAP_VNav_State", v["C680_AP_VNAV_STATE"].Name);
        Assert.Equal("AUTOPILOT GLIDESLOPE ARM", v["C680_AP_GS_ARMED"].Name);
        Assert.False(v.ContainsKey("C680_AP_APR_ARMED"));   // APPROACH ARM: never written by the G3000
        Assert.DoesNotContain(v.Values, d => d.Name is "AUTOPILOT APPROACH HOLD" or "AUTOPILOT APPROACH ARM" or "AUTOPILOT NAV1 LOCK");
    }

    [Fact]
    public void AutothrottleAndVnavStateSpeakWithTheirOwnCtrlMRows()
    {
        var v = new SkywardC680Definition().GetVariables();
        foreach (var key in new[] { "C680_AT_STATUS", "C680_AP_VNAV_STATE", "C680_FMA" })
        {
            Assert.Equal(UpdateFrequency.Continuous, v[key].UpdateFrequency);
            Assert.True(v[key].IsAnnounced);
            Assert.False(v[key].ExcludeFromMonitorManager);
        }
        Assert.DoesNotContain("C680_AT_STATUS", SkywardC680Definition.SilentCachedReadoutKeys);
        Assert.Equal("FMA Changes", v["C680_FMA"].DisplayName);
    }

    [Fact]
    public void TheFmaRowIsOnTheAutopilotPanel()
    {
        var def = new SkywardC680Definition();
        Assert.Contains("C680_FMA_STATE", def.GetPanelDisplayVariables()["Autopilot and Flight Director"]);
        Assert.True(def.TryGetDisplayOverride("C680_FMA_STATE", 0, out var text));
        Assert.Equal("FMA not available", text);   // no MFD client before Start
    }

    [Theory]
    [InlineData("C680_AP_HDG", true, false, false)]    // the FMA is read and on: it says the mode, the row is silent
    [InlineData("C680_AP_ALT", true, false, false)]
    [InlineData("C680_AP_VNAV_STATE", true, false, false)]
    [InlineData("C680_AP_HDG", true, true, true)]      // "FMA Changes" off: the row speaks again
    [InlineData("C680_AP_HDG", false, false, true)]    // the FMA not readable: the row speaks
    [InlineData("C680_AP_MASTER", true, false, true)]  // AP, YD, FD and the autothrottle are never the FMA's
    [InlineData("C680_AP_YD", true, false, true)]
    [InlineData("C680_AP_FD_L", true, false, true)]
    [InlineData("C680_AT_STATUS", true, false, true)]
    public void TheFmaIsTheOneVoiceForModesWhileItSpeaks(string key, bool fmaReading, bool fmaMuted, bool rowAnnounces)
        => Assert.Equal(rowAnnounces, SkywardC680Definition.RowAnnounces(new SkywardC680Definition().FmaModeRows, key, fmaReading, fmaMuted));

    [Fact]
    public void TheModeRowsAreTheMarkedVariablesAndStayReadable()
    {
        var def = new SkywardC680Definition();
        var v = def.GetVariables();
        Assert.NotEmpty(def.FmaModeRows);
        Assert.All(def.FmaModeRows, key => Assert.True(v.ContainsKey(key), key));
        // A silent mode row still rides the batch, so the panel and Ctrl+P read its live value.
        foreach (var key in def.FmaModeRows.Where(k => v[k].UpdateFrequency == UpdateFrequency.Continuous))
            Assert.True(v[key].IsAnnounced, key);
    }

    [Theory]
    [InlineData(true, "(L:WTAP_Garmin_Nav_Mode_On) 0 == if{ 1 (>K:AP_NAV1_HOLD) }")]
    [InlineData(false, "(L:WTAP_Garmin_Nav_Mode_On) 0 != if{ 1 (>K:AP_NAV1_HOLD) }")]
    public void NavTogglesOnTheFlagItsRowReads(bool on, string code)
        => Assert.Equal(code, C680Commands.For("C680_AP_NAV", on ? 1 : 0, C680Sim.Fs2024).Single().Code);
}
