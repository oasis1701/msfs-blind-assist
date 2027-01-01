using MSFSBlindAssist.Aircraft.Citation680;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The fixes from the live check of the lights and readouts announce (C680-FINDINGS/live-check-announce-2026-12-06.md,
/// announce-fixes.md): each test names the live-check item it pins.
/// </summary>
public class C680AnnounceFixTests
{
    private static readonly SkywardC680Definition Def = new();
    private static readonly Dictionary<string, SimVarDefinition> Vars = Def.GetVariables();

    // ---- 1-3: a touchscreen read-back covers a settled value only when it said that value ([C680-45])

    [Theory]
    [InlineData("STBY 118.305", "118.305")]           // a COM knob turn: the window said the new standby
    [InlineData("118.280", "118.280")]
    [InlineData("Squawk 4521", "4521")]
    [InlineData("BARO 1020 HPA", "1020")]
    [InlineData("STBY 118.300.", "118.300")]          // a sentence's full stop is not a decimal
    public void AReadBackThatSaidTheValueCoversIt(string readBack, string settled)
        => Assert.True(SkywardC680Definition.ReadBackSaid(readBack, settled));

    [Theory]
    [InlineData("COM1 Freq, push: COM 1 or 2, hold: swap, hold", "118.280")]   // 5b: the hold names the knob, not the swap
    [InlineData("COM1 Freq, push: COM 1 or 2, hold: swap, hold", "121.500")]
    [InlineData("COM1 Freq, push 1–2, hold swap, hold", "118.280")]             // the wording before 2026-12-16
    [InlineData("PFD Home", "118.300")]                                // 5c: Enter on the typed standby
    [InlineData("Initialization", "4521")]                             // 7b: Enter on the typed squawk
    [InlineData("STBY 118.30", "118.300")]                             // another value that starts alike
    [InlineData("STBY 118.3005", "118.300")]
    [InlineData("14521", "4521")]
    [InlineData("", "4521")]
    public void AReadBackThatDidNotSayTheValueLeavesItToTheSettle(string readBack, string settled)
        => Assert.False(SkywardC680Definition.ReadBackSaid(readBack, settled));

    // ---- 4: both PFDs on their FMS share the GPS course: said once, naming neither side

    [Fact]
    public void BothCoursesMovingToOneValueAreSaidOnce()
    {
        var merged = SkywardC680Definition.MergeSharedCourse(new[] { ("C680_TRIM_AIL", "0.1"), ("C680_CRS2", "009"), ("C680_CRS1", "009") });
        Assert.Equal(new[] { ("C680_TRIM_AIL", "0.1"), ("C680_CRS_BOTH", "009") }, merged);
        Assert.Equal("Both PFD Courses: 009",
            SkywardC680Definition.ComposeSettled(merged.Skip(1), _ => true, k => k == "C680_CRS_BOTH" ? "Both PFD Courses" : Vars[k].DisplayName));
    }

    [Theory]
    [InlineData("009", "120")]   // each PFD on its own NAV: each says its own course
    public void CoursesThatDifferStayApart(string left, string right)
        => Assert.Equal(2, SkywardC680Definition.MergeSharedCourse(new[] { ("C680_CRS1", left), ("C680_CRS2", right) }).Count);

    // ---- 5: the standby baro in the unit the standby shows, and a click the display does not show says "pressed"

    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    [InlineData("en-US")]
    public void TheStandbyBaroReadsAsTheStandbyDrawsIt(string culture)
    {
        var before = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo(culture);
            Assert.Equal("1015 hPa", SkywardC680Definition.StandbyBaroWords(1014.5, inHg: false));      // toFixed(0) rounds half up
            Assert.Equal("1014 hPa", SkywardC680Definition.StandbyBaroWords(1014.1875, inHg: false));
            Assert.Equal("29.92 inHg", SkywardC680Definition.StandbyBaroWords(1013.25, inHg: true));
            Assert.Equal("29.96 inHg", SkywardC680Definition.StandbyBaroWords(1014.5, inHg: true));
            var def = new SkywardC680Definition();
            def.SetLiveForTest(SkywardC680Definition.StandbyBaroUnitsKey, 1);
            Assert.Equal("29.92 inHg", def.SettledText("C680_SAI_BARO", 1013.25));
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = before; }
    }

    [Fact]
    public void TheStandbyBaroUnitsSpeakWithTheirOwnCtrlMRow()
    {
        var units = Vars[SkywardC680Definition.StandbyBaroUnitsKey];
        Assert.Equal("SW_SOV_GH3900_QNH", units.Name);
        Assert.True(units.IsAnnounced && units.UpdateFrequency == UpdateFrequency.Continuous);
    }

    [Fact]
    public void AStandbyClickTheDisplayDoesNotShowSaysPressed()
    {
        // The live sequence (10a): 1014.5 said as "1015 hPa"; the next click to 1014.8125 still reads "1015 hPa".
        var settle = new C680Settle();
        var await_ = new C680PressAwait();
        settle.Stage("C680_SAI_BARO", "1014 hPa", 0);                                  // baseline
        long first = await_.Await("C680_SAI_BARO", "Standby Knob, one step right pressed");
        settle.Stage("C680_SAI_BARO", "1015 hPa", 500);
        await_.Delivered("C680_SAI_BARO", settle.IsPending("C680_SAI_BARO"));          // the settle will say it
        Assert.Null(await_.Expire("C680_SAI_BARO", first));
        settle.Flush(2000);
        long second = await_.Await("C680_SAI_BARO", "Standby Knob, one step right pressed");
        settle.Stage("C680_SAI_BARO", "1015 hPa", 3000);                               // moved, same words
        await_.Delivered("C680_SAI_BARO", settle.IsPending("C680_SAI_BARO"));
        Assert.Equal("Standby Knob, one step right pressed", await_.Expire("C680_SAI_BARO", second));   // at the deadline
        Assert.Null(await_.Expire("C680_SAI_BARO", second));                           // said once
    }

    /// <summary>
    /// Live 2026-12-06 18:12 (feature/c680 b89b9d9): every COURSE press said "… pressed" and then "Both PFD Courses: 011".
    /// The course comes through the 1 Hz switch mirror, so the first delivery after the press still has the old course.
    /// </summary>
    [Fact]
    public void AStaleDeliveryBeforeTheMirrorCatchesUpDoesNotSayPressed()
    {
        var settle = new C680Settle();
        var await_ = new C680PressAwait();
        settle.Stage("C680_CRS2", "010", 0);                                           // baseline
        long press = await_.Await("C680_CRS2", "Right COURSE Knob, one degree right pressed");
        settle.Stage("C680_CRS2", "010", 400);                                         // stale: the mirror has not run since the press
        await_.Delivered("C680_CRS2", settle.IsPending("C680_CRS2"));
        settle.Stage("C680_CRS2", "011", 1400);                                        // the mirror's next run
        await_.Delivered("C680_CRS2", settle.IsPending("C680_CRS2"));
        Assert.Null(await_.Expire("C680_CRS2", press));                                // only the course line speaks
        Assert.Equal(new[] { ("C680_CRS2", "011") }, settle.Flush(2600));
    }

    [Fact]
    public void ASyncOntoTheSameCourseStillSaysPressedAtTheDeadline()
    {
        var settle = new C680Settle();
        var await_ = new C680PressAwait();
        settle.Stage("C680_CRS1", "012", 0);
        long press = await_.Await("C680_CRS1", "Left COURSE Knob Push (sync) pressed");
        settle.Stage("C680_CRS1", "012", 900);                                         // delivered, same course
        await_.Delivered("C680_CRS1", settle.IsPending("C680_CRS1"));
        settle.Stage("C680_CRS1", "012", 1900);
        await_.Delivered("C680_CRS1", settle.IsPending("C680_CRS1"));
        Assert.Equal("Left COURSE Knob Push (sync) pressed", await_.Expire("C680_CRS1", press));
    }

    [Fact]
    public void APressWithNoDeliverySaysPressedOnceAtItsDeadline()
    {
        var await_ = new C680PressAwait();
        long first = await_.Await("C680_CRS1", "Left COURSE Knob Push (sync) pressed");
        long second = await_.Await("C680_CRS1", "Left COURSE Knob Push (sync) pressed");   // a burst waits as one
        Assert.Null(await_.Expire("C680_CRS1", first));
        Assert.Equal("Left COURSE Knob Push (sync) pressed", await_.Expire("C680_CRS1", second));
        Assert.Null(await_.Expire("C680_CRS1", second));
    }

    // ---- 7: a fire light's Lit after a cycle the CAS voiced is said when the CAS cannot say it

    [Fact]
    public void TheLiveFireTestSequenceSaysLitAndOutWithTheCasOff()
    {
        var voice = new C680CasLampVoice();
        const string L = "C680_FIRE_L_LIT";
        Assert.Empty(voice.Deliver(L, false, C680CasView.Shows, 0));                 // the first reading, Out
        // 21a: Engine Fire test with the CAS reading: the CAS line is the one voice.
        Assert.Empty(voice.Deliver(L, true, C680CasView.Shows, 1000));
        Assert.Empty(voice.Deliver(L, false, C680CasView.Shows, 15000));
        // 21b: Ctrl+E off, the same test: the light says Lit (it was lost) and Out.
        Assert.Equal(new[] { C680LampSay.Lit },voice.Deliver(L, true, C680CasView.CannotSpeak, 60000));
        Assert.Equal(new[] { C680LampSay.Out },voice.Deliver(L, false, C680CasView.CannotSpeak, 70000));
        // An unchanged delivery says nothing.
        Assert.Empty(voice.Deliver(L, false, C680CasView.CannotSpeak, 71000));
    }

    [Fact]
    public void TheVoiceThatSaidLitSaysOut()
    {
        var voice = new C680CasLampVoice();
        Assert.Equal(new[] { C680LampSay.Lit },voice.Deliver("K", true, C680CasView.CannotSpeak, 0));   // Ctrl+E off at Lit
        Assert.Equal(new[] { C680LampSay.Out },voice.Deliver("K", false, C680CasView.Shows, 1000));    // back on at Out: the light said Lit, it says Out
        Assert.Empty(voice.Deliver("K", true, C680CasView.Shows, 2000));
        Assert.Equal(new[] { C680LampSay.Out },voice.Deliver("K", false, C680CasView.CannotSpeak, 3000)); // the CAS cannot say the clear now
    }

    // ---- 10: a light the CAS reads but posts no message for (the APU fire-detect self-test) speaks after its wait

    [Fact]
    public void TheApuFireSelfTestSaysLitAndOut()
    {
        // Live 21d: APU knob On lights APU FIRE about 2.5 s; the CAS reads and posts nothing.
        var voice = new C680CasLampVoice();
        const string Apu = "C680_FIRE_APU_LIT";
        Assert.Empty(voice.Deliver(Apu, true, C680CasView.DoesNotShow, 0));
        Assert.Empty(voice.Tick(1000, _ => C680CasView.DoesNotShow));
        Assert.Equal(new[] { C680LampSay.Flashed }, voice.Deliver(Apu, false, C680CasView.DoesNotShow, 2500));   // out inside its wait: one line
        Assert.False(voice.HasWaiting);
    }

    [Fact]
    public void TheBusTieAtBatteryOnBeforeTheCasIsReadIsOneLine()
    {
        // Live 2026-12-09: BUS TIE lit at battery on and went out 1.9 s later, before the CAS list was first read.
        var voice = new C680CasLampVoice();
        Assert.Empty(voice.Deliver("K", true, C680CasView.NotYetRead, 0));
        Assert.Empty(voice.Tick(1000, _ => C680CasView.NotYetRead));
        Assert.Equal(new[] { C680LampSay.Flashed }, voice.Deliver("K", false, C680CasView.NotYetRead, 1900));
        // Lit longer than the wait with the CAS still unread: said Lit, then Out.
        Assert.Empty(voice.Deliver("K", true, C680CasView.NotYetRead, 10000));
        Assert.Equal(new[] { "K" }, voice.Tick(10000 + C680CasLampVoice.WaitMs, _ => C680CasView.NotYetRead));
    }

    [Fact]
    public void ALitLightWithNoCasMessageSpeaksWhenItsWaitRunsOut()
    {
        var voice = new C680CasLampVoice();
        Assert.Empty(voice.Deliver("K", true, C680CasView.DoesNotShow, 0));
        Assert.Empty(voice.Tick(C680CasLampVoice.WaitMs - 1, _ => C680CasView.DoesNotShow));
        Assert.Equal(new[] { "K" }, voice.Tick(C680CasLampVoice.WaitMs, _ => C680CasView.DoesNotShow));
        Assert.Equal(new[] { C680LampSay.Out },voice.Deliver("K", false, C680CasView.DoesNotShow, 10000));        // it said Lit: it says Out
    }

    [Fact]
    public void ALightWhoseMessageComesInItsWaitIsLeftToTheCas()
    {
        // A real fire: the light first, the CAS line after its 1 s debounce and the 1 Hz poll.
        var voice = new C680CasLampVoice();
        Assert.Empty(voice.Deliver("K", true, C680CasView.DoesNotShow, 0));
        Assert.Empty(voice.Tick(1800, _ => C680CasView.Shows));
        Assert.False(voice.HasWaiting);
        Assert.Empty(voice.Tick(10000, _ => C680CasView.DoesNotShow));
        Assert.Empty(voice.Deliver("K", false, C680CasView.Shows, 20000));                              // the CAS says the clear
    }

    [Fact]
    public void ALightWaitingWhenTheCasTurnsOffSpeaksAtOnce()
    {
        var voice = new C680CasLampVoice();
        Assert.Empty(voice.Deliver("K", true, C680CasView.DoesNotShow, 0));
        Assert.Equal(new[] { "K" }, voice.Tick(300, _ => C680CasView.CannotSpeak));
    }

    [Theory]
    [InlineData("ENGINE FIRE L", "ENGINE FIRE", "L", true)]
    [InlineData("ENGINE FIRE L-R", "ENGINE FIRE", "R", true)]
    [InlineData("ENGINE FIRE R", "ENGINE FIRE", "L", false)]
    [InlineData("FIRE DETECT FAIL L-R", "ENGINE FIRE", "L", false)]
    [InlineData("APU FIRE", "APU FIRE", null, true)]
    [InlineData("APU FIRE DETECT FAIL", "APU FIRE", null, false)]
    [InlineData("SEC BAG BOTTLE", "SEC BAG BOTTLE", null, true)]
    public void ACasLineMatchesItsLightsMessageAndSide(string text, string message, string? suffix, bool matches)
        => Assert.Equal(matches, C680CasLampVoice.Matches(text, message, suffix));

    [Fact]
    public void ACasVoicedLightNeverTakesTheGenericPath()
    {
        // The generic path's baseline is the bug: the definition must consume every update of these lights.
        // No CAS monitor in the suite: the CAS cannot speak, so the light says both, in its row's words.
        foreach (var key in SkywardC680Definition.CasVoicedLampKeys.Keys)
        {
            var def = new SkywardC680Definition();
            var speech = new SpeechCapture();
            Assert.True(def.ProcessSimVarUpdate(key, 1, speech), $"{key} fell through to the generic path");
            Assert.True(def.ProcessSimVarUpdate(key, 0, speech));
            var words = Vars[key].ValueDescriptions;
            Assert.Equal(new[] { $"{Vars[key].DisplayName}: {words[1]}", $"{Vars[key].DisplayName}: {words[0]}" }, speech.All);
        }
    }

    // ---- 9: the APU knob's Start springs back to On by BA's own delayed write; the row is re-read after it

    [Theory]
    [InlineData(C680Sim.Fs2020)]
    [InlineData(C680Sim.Fs2024)]
    public void TheApuKnobStartIsReReadAfterItsReturnToOn(C680Sim sim)
    {
        string lvar = Vars["C680_APU_KNOB"].Name;
        var start = C680Commands.For("C680_APU_KNOB", 2, sim, k => Vars.TryGetValue(k, out var d) && d.Type == SimVarType.LVar ? d.Name : null);
        Assert.Equal(C680Commands.ApuStartReturnMs, C680CommandTiming.SpringBackMs(start, lvar));
        // On and Off stay where they are put: nothing to re-read.
        Assert.Null(C680CommandTiming.SpringBackMs(C680Commands.For("C680_APU_KNOB", 1, sim), lvar));
        Assert.Null(C680CommandTiming.SpringBackMs(C680Commands.For("C680_APU_KNOB", 0, sim), lvar));
        Assert.Null(C680CommandTiming.SpringBackMs(start, null));
    }

    [Fact]
    public void ASpringBackIsReadFromTheLastDelayedWriteToTheRowsOwnVariable()
    {
        var commands = new[] { new C680Command("2 (>L:X)"), new C680Command("(>K:Y)"), new C680Command("1 (>L:X)", 1000), new C680Command("0 (>L:Z)", 3000) };
        Assert.Equal(1000, C680CommandTiming.SpringBackMs(commands, "X"));
        Assert.Equal(3000, C680CommandTiming.SpringBackMs(commands, "Z"));
        Assert.Null(C680CommandTiming.SpringBackMs(commands, "Y"));
    }

    [Fact]
    public void OneCourseAloneKeepsItsSide()
        => Assert.Equal(("C680_CRS2", "045"), Assert.Single(SkywardC680Definition.MergeSharedCourse(new[] { ("C680_CRS2", "045") })));
}
