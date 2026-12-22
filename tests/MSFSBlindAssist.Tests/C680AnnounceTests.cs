using System.Globalization;
using MSFSBlindAssist.Aircraft.Citation680;
using MSFSBlindAssist.Services;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// Queue item 5, "Lights and announcements" (C680-FINDINGS/announce-gaps.md): what now speaks, that each has its own
/// Ctrl+M row, the settle ([C680-45]), the gear line ([C680-46]), the fire said once ([C680-47]) and the reversers ([C680-48]).
/// </summary>
public class C680AnnounceTests
{
    private static readonly SkywardC680Definition Def = new();
    private static readonly Dictionary<string, SimVarDefinition> Vars = Def.GetVariables();

    private static HashSet<string> CtrlMRows(string sim)
    {
        var def = new SkywardC680Definition();
        def.AttachSimVersion(() => sim);
        return MonitorRowBuilder.Build(def.MonitorVariables()).Select(r => r.Key).ToHashSet();
    }

    // The report's SHOULD ANNOUNCE and UNSURE keys, the FADEC RESET and emergency lights, each by its key.
    public static IEnumerable<object[]> NewlyAnnounced() => new[]
    {
        "C680_COM1_ACT", "C680_COM1_STBY", "C680_COM2_ACT", "C680_COM2_STBY", "C680_NAV1_ACT", "C680_NAV2_ACT",
        "C680_XPDR_CODE", "C680_XPDR_STATE", "C680_REV_L_DOOR", "C680_REV_R_DOOR", "C680_CRS1", "C680_CRS2",
        "C680_SAI_BARO", "C680_SAI_STD", "C680_AP_GS_ARMED", "C680_AP_GS", "C680_FADEC_RESET_L_LIGHT", "C680_FADEC_RESET_R_LIGHT",
        "C680_BARO_1", "C680_BARO_2", "C680_AP_ALT_SEL", "C680_AP_HDG_BUG", "C680_AP_VS_TGT", "C680_AP_SPD_TGT", "C680_AP_MACH_TGT",
        "C680_AP_SPD_IS_MACH", "C680_APU_RPM", "C680_TRIM_AIL", "C680_TRIM_RUD", "C680_AIL_DISC", "C680_ELEV_DISC",
        "C680_SAI_UNITS", "C680_OXY_FLOW", "C680_EMER_LTS_ON"
    }.Select(k => new object[] { k });

    [Theory]
    [MemberData(nameof(NewlyAnnounced))]
    public void EachNewReadingSpeaksAndHasItsOwnCtrlMRow(string key)
    {
        var def = Vars[key];
        Assert.True(def.UpdateFrequency == UpdateFrequency.Continuous && def.IsAnnounced, $"{key} does not speak");
        Assert.DoesNotContain(key, SkywardC680Definition.SilentCachedReadoutKeys);
        Assert.Contains(key, CtrlMRows("FS2020"));
        Assert.Contains(key, CtrlMRows("FS2024"));
    }

    [Theory]
    [InlineData("C680_GEN_L_ON", "FS2024")]
    [InlineData("C680_GEN_R_ON", "FS2024")]
    [InlineData("C680_APU_GEN_ON", "FS2024")]
    public void The2024GeneratorLinesSpeakOn2024Only(string key, string sim)
    {
        Assert.True(Vars[key].IsAnnounced && Vars[key].UpdateFrequency == UpdateFrequency.Continuous);
        Assert.True(Vars[key].ExcludeFromBatch, "LINE CONNECTION ON is unknown to 2020: never in the shared batch ([C680-38])");
        Assert.Contains(key, CtrlMRows(sim));
        Assert.DoesNotContain(key, CtrlMRows("FS2020"));
        Assert.False(C680ElectricalSources.IsShownIn(key, C680Sim.Fs2020));
    }

    /// <summary>Generated from the definition: every settled reading is in the batch, has its Ctrl+M row and is never cached silent.</summary>
    [Fact]
    public void EverySettledReadingHasItsOwnCtrlMRow()
    {
        var rows = CtrlMRows("FS2020");
        var settled = SkywardC680Definition.SettledReadoutKeys;
        Assert.NotEmpty(settled);
        foreach (var key in settled)
        {
            Assert.True(Vars.TryGetValue(key, out var d), key);
            Assert.True(d!.UpdateFrequency == UpdateFrequency.Continuous && d.IsAnnounced && !d.ExcludeFromMonitorManager, key);
            Assert.DoesNotContain(key, SkywardC680Definition.SilentCachedReadoutKeys);
            Assert.Contains(key, rows);
        }
    }

    [Fact]
    public void TheGearIsOneCtrlMRowAndItsLegsHaveNone()
    {
        var rows = CtrlMRows("FS2020");
        Assert.Contains("C680_GEAR_IND", rows);
        Assert.Equal("Gear", Vars["C680_GEAR_IND"].DisplayName);
        foreach (var leg in new[] { "C680_GEAR_C", "C680_GEAR_L", "C680_GEAR_R" })
        {
            Assert.DoesNotContain(leg, rows);
            Assert.True(Def.IsMuteWrapExempt(leg), $"{leg} speaks the Gear row's line ([VAR-8])");
        }
        Assert.Contains("C680_GEAR_STATE", Def.GetPanelDisplayVariables()["Landing Gear"]);
    }

    // ---- the settle ([C680-45])

    [Fact]
    public void AFirstReadingIsASilentBaseline()
    {
        var s = new C680Settle();
        Assert.Null(s.Stage("COM", "118.300", 0));
        Assert.False(s.HasPending);
        Assert.Empty(s.Flush(5000));
    }

    // A flight load or a reconnect: the new flight's reading is adopted unspoken, and a value the load did not
    // deliver keeps its baseline, so its next change still speaks.
    [Fact]
    public void AnAdoptedReadingIsTheNewBaselineAndTheOthersStay()
    {
        var s = new C680Settle();
        s.Stage("COM", "118.300", 0);
        s.Stage("NAV", "110.500", 0);
        s.Stage("COM", "121.800", 100);                  // waiting when the flight loads
        s.CancelPending();
        Assert.False(s.HasPending);
        s.Adopt("COM", "124.350");                        // the new flight's frequency
        Assert.Empty(s.Flush(5000));
        Assert.Null(s.Stage("COM", "124.350", 6000));     // back at the adopted words: nothing
        s.Stage("NAV", "111.900", 6000);                  // never re-delivered by the load: its baseline stayed
        Assert.Equal(new[] { ("NAV", "111.900") }, s.Flush(6000 + C680Settle.SettleMs));
    }

    [Fact]
    public void AKnobSweepSpeaksOnlyWhereItComesToRest()
    {
        var s = new C680Settle();
        s.Stage("COM", "118.000", 0);
        s.Stage("COM", "118.025", 1000);
        Assert.Empty(s.Flush(1500));                  // still moving: 500 ms held
        s.Stage("COM", "118.050", 2000);
        Assert.Empty(s.Flush(2200));
        Assert.Equal(new[] { ("COM", "118.050") }, s.Flush(2000 + C680Settle.SettleMs));
        Assert.False(s.HasPending);
    }

    [Fact]
    public void AValueTurnedBackToWhatWasSaidSaysNothing()
    {
        var s = new C680Settle();
        s.Stage("BARO", "1013", 0);
        s.Stage("BARO", "1014", 100);
        s.Stage("BARO", "1013", 600);
        Assert.Empty(s.Flush(5000));
    }

    [Fact]
    public void ASwapIsOneLineInTheOrderTheValuesMoved()
    {
        var s = new C680Settle();
        s.Stage("C680_COM1_ACT", "118.300", 0);
        s.Stage("C680_COM1_STBY", "121.800", 0);
        s.Stage("C680_COM1_ACT", "121.800", 1000);
        s.Stage("C680_COM1_STBY", "118.300", 1000);
        var due = s.Flush(3000);
        string said = SkywardC680Definition.ComposeSettled(due, _ => true, k => Vars[k].DisplayName);
        Assert.Equal("COM 1 Active: 121.800. COM 1 Standby: 118.300", said);
    }

    [Fact]
    public void AMutedOrJustSaidValueIsLeftOutOfTheLine()
    {
        var due = new[] { ("C680_COM1_ACT", "121.800"), ("C680_COM1_STBY", "118.300") };
        Assert.Equal("COM 1 Standby: 118.300",
            SkywardC680Definition.ComposeSettled(due, k => k != "C680_COM1_ACT", k => Vars[k].DisplayName));
    }

    [Theory]
    [InlineData("C680_AP_SPD_TGT", false, true)]
    [InlineData("C680_AP_SPD_TGT", true, false)]
    [InlineData("C680_AP_MACH_TGT", true, true)]
    [InlineData("C680_AP_MACH_TGT", false, false)]
    [InlineData("C680_AP_ALT_SEL", true, true)]
    public void OnlyTheSpeedTargetInUseSpeaks(string key, bool isMach, bool speaks)
        => Assert.Equal(speaks, SkywardC680Definition.SpeedTargetInUse(key, isMach));

    /// <summary>CORE-21: a frequency, baro or trim reads with a point on a comma-decimal Windows.</summary>
    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void SettledValuesReadTheSameOnAnyCulture(string culture)
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            Assert.Equal("118.300", Def.SettledText("C680_COM1_ACT", 118.3));
            Assert.Equal("121.825", Def.SettledText("C680_COM2_STBY", 121.825));
            Assert.Equal("110.30", Def.SettledText("C680_NAV1_ACT", 110.3));
            Assert.Equal("4521", Def.SettledText("C680_XPDR_CODE", 0x4521));
            Assert.Equal("005", Def.SettledText("C680_CRS1", 5));
            Assert.Equal("095", Def.SettledText("C680_AP_HDG_BUG", 95.2));
            Assert.Equal("-2.5", Def.SettledText("C680_TRIM_AIL", -2.5));
            Assert.Equal("0.72", Def.SettledText("C680_AP_MACH_TGT", 0.72));
            Assert.Equal("1013 hPa", Def.SettledText("C680_SAI_BARO", 1013.25));   // the standby's own words (announce-fixes 5)
        }
        finally { CultureInfo.CurrentCulture = before; }
    }

    // ---- the reversers ([C680-48])

    [Theory]
    [InlineData(-1, "Stowed")]     // overstowed, on the way to stowed
    [InlineData(0, "Stowed")]
    [InlineData(0.4, "Stowed")]
    [InlineData(50, "In transit")]
    [InlineData(99.6, "Deployed")]
    [InlineData(100, "Deployed")]
    public void AReverserReadsAsTheEisShowsIt(double position, string words)
    {
        Assert.Equal(words, SkywardC680Definition.ReverserWords(position));
        Assert.Equal(words, Def.SettledText("C680_REV_L_DOOR", position));
    }

    [Fact]
    public void AStowThroughOverstowSaysStowedOnce()
    {
        var s = new C680Settle();
        s.Stage("REV", SkywardC680Definition.ReverserWords(0), 0);
        s.Stage("REV", SkywardC680Definition.ReverserWords(100), 1000);
        Assert.Equal(new[] { ("REV", "Deployed") }, s.Flush(2200));
        s.Stage("REV", SkywardC680Definition.ReverserWords(40), 5000);
        s.Stage("REV", SkywardC680Definition.ReverserWords(-1), 6000);
        s.Stage("REV", SkywardC680Definition.ReverserWords(0), 7000);
        Assert.Equal(new[] { ("REV", "Stowed") }, s.Flush(8200));
        Assert.Empty(s.Flush(20000));
    }

    [Fact]
    public void TheReverserRowsReadTheVendorsDoors()
    {
        Assert.Equal("SW_SOV_LH_THRUST_REV_ASSY", Vars["C680_REV_L_DOOR"].Name);
        Assert.Equal("SW_SOV_RH_THRUST_REV_ASSY", Vars["C680_REV_R_DOOR"].Name);
        Assert.Equal("Left Reverser", Vars["C680_REV_L_DOOR"].DisplayName);
        // The pilot's own lever stays silent, as decided.
        Assert.False(Vars["C680_REV_L"].IsAnnounced);
    }

    // ---- the gear gauge ([C680-46])

    [Theory]
    [InlineData(100, "Down")]
    [InlineData(99.96, "Down")]
    [InlineData(99.9, "Transit")]
    [InlineData(50, "Transit")]
    [InlineData(0.06, "Transit")]
    [InlineData(0, "Up")]
    public void ALegReadsAsTheGaugeDrawsIt(double percent, string state)
        => Assert.Equal(state, C680GearIndication.State(percent).ToString());

    [Fact]
    public void AGearCycleSaysInTransitOnceAndTheEndStateOnce()
    {
        var s = new C680Settle();
        var said = new List<string>();
        void Feed(double n, double l, double r, long t) { if (C680GearIndication.Feed(s, "G", n, l, r, t) is { } x) said.Add(x); }
        void Flush(long t) => said.AddRange(s.Flush(t).Select(d => d.text));

        Feed(100, 100, 100, 0);                         // baseline: nothing
        Feed(80, 100, 100, 1000);                       // the nose leaves: in transit, at once
        Feed(60, 85, 85, 2000); Flush(2500);
        Feed(0, 50, 50, 3000); Flush(3500);             // nose up first, mains still moving: not said
        Feed(0, 10, 10, 4000); Flush(4500);
        Feed(0, 0, 0, 5000); Flush(5000 + C680Settle.SettleMs);
        Assert.Equal(new[] { "Gear in transit", "Gear up" }, said);
    }

    [Fact]
    public void ALegThatStopsShortIsSaidPerLeg()
    {
        var s = new C680Settle();
        C680GearIndication.Feed(s, "G", 0, 0, 0, 0);
        Assert.Equal("Gear in transit", C680GearIndication.Feed(s, "G", 40, 40, 40, 1000));
        C680GearIndication.Feed(s, "G", 100, 70, 100, 2000);
        Assert.Equal(new[] { ("G", "Gear: nose down, left in transit, right down") }, s.Flush(2000 + C680Settle.SettleMs));
    }

    [Fact]
    public void TheGearLineIsTheGauges()
    {
        Assert.Equal("Gear down", C680GearIndication.Compose(100, 100, 100));
        Assert.Equal("Gear up", C680GearIndication.Compose(0, 0, 0));
        Assert.Equal("Gear in transit", C680GearIndication.Compose(30, 40, 50));
        Assert.Equal("Gear: nose up, left down, right down", C680GearIndication.Compose(0, 100, 100));
    }

    // ---- the fire said once ([C680-47])

    [Fact]
    public void TheEngineApuAndBaggageFireLightsLeaveTheirFireToTheCas()
    {
        var lamps = SkywardC680Definition.CasVoicedLampKeys;
        Assert.Equal(("ENGINE FIRE", "L"), lamps["C680_FIRE_L_LIT"]);
        Assert.Equal(("ENGINE FIRE", "R"), lamps["C680_FIRE_R_LIT"]);
        Assert.Equal(("APU FIRE", (string?)null), lamps["C680_FIRE_APU_LIT"]);
        Assert.Equal(("BAGGAGE FIRE", (string?)null), lamps["C680_BAG_FIRE_LIT"]);
        foreach (var key in lamps.Keys)
            Assert.True(Vars[key].IsAnnounced, $"{key} must keep its Ctrl+M row and speak when the CAS cannot");
        // The bottle lights have no CAS message: they always speak.
        Assert.DoesNotContain("C680_BOTTLE_L_LIT", lamps.Keys);
    }

    [Theory]
    [InlineData("warning", "ENGINE FIRE L-R", false, C680CasView.Shows)]          // the CAS reads and speaks: the CAS line is the one voice
    [InlineData("warning", "ENGINE FIRE L-R", true, C680CasView.CannotSpeak)]     // CAS Warnings muted in Ctrl+M
    [InlineData("caution", "FIRE DETECT FAIL L-R", false, C680CasView.DoesNotShow)]
    public void AFireLightReadsTheCasLineForItsMessage(string cls, string text, bool muted, C680CasView view)
        => Assert.Equal(view, SkywardC680Definition.CasViewOf(new[] { (cls, text) }, "ENGINE FIRE", "L", _ => muted));

    // ---- presses the new readings confirm ([C680-25])

    [Fact]
    public void EveryModeReadBackRowSpeaks()
    {
        int marked = 0;
        foreach (var key in Vars.Where(kv => kv.Value.IsMomentary).Select(kv => kv.Key))
        {
            if (SkywardC680Definition.PressReadBackModeOf(key) is not { } mode) continue;
            marked++;
            Assert.True(Vars.ContainsKey(mode.modeKey), $"{key}: mode {mode.modeKey} does not exist");
            if (mode.row is { } row)
                Assert.True(Vars[row].IsAnnounced && Vars[row].UpdateFrequency == UpdateFrequency.Continuous, $"{key}: {row} does not speak");
        }
        Assert.True(marked > 0);
    }
}
