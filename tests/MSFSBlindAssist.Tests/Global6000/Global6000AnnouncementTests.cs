using System.Globalization;
using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Services;
using MSFSBlindAssist.Settings;
using Xunit;

namespace MSFSBlindAssist.Tests.Global6000;

/// <summary>
/// The Global's switch announcements as MainForm delivers them: through the Ctrl+M mute wrap, with
/// the app's own echoes suppressed, and through the burst gate.
/// </summary>
public sealed class Global6000AnnouncementTests
{
    private static readonly DateTime T0 = new(2026, 12, 12, 12, 0, 0, DateTimeKind.Utc);

    private static (IniBuildsGlobal6000Definition Def, Func<DateTime, DateTime> Set) Clocked()
    {
        var def = new IniBuildsGlobal6000Definition();
        DateTime now = T0;
        def.Clock = () => now;
        return (def, t => now = t);
    }

    private static UserSettings Settings(params string[] muted)
    {
        var s = new UserSettings { Global6000DisabledMonitorVariables = muted.ToList() };
        s.RebuildDisabledMonitorVariableCaches();
        return s;
    }

    /// <summary>The cockpit as found: seeded silently, as MainForm's generic path does.</summary>
    private static void Seed(IniBuildsGlobal6000Definition def, double value, params string[] keys)
    {
        var quiet = new GatedSpeechCapture();
        foreach (var k in keys) def.ProcessSimVarUpdate(k, value, quiet);
        Assert.Empty(quiet.All);
    }

    private static List<string> Switches(IniBuildsGlobal6000Definition def, int count) =>
        def.GetPanelControls().SelectMany(p => p.Value)
            .Where(k => def.GetVariables()[k].IsAnnounced).Take(count).ToList();

    [Fact]
    public void FirstValue_AndUnchangedValue_AreSilent()
    {
        var (def, _) = Clocked();
        var speech = new GatedSpeechCapture();
        def.ProcessSimVarUpdate("TOGGLE_LX_BEACON", 1, speech);
        def.ProcessSimVarUpdate("TOGGLE_LX_BEACON", 1, speech);
        Assert.Empty(speech.All);
    }

    [Fact]
    public void OutsideChange_SpeaksNameAndValue()
    {
        var (def, _) = Clocked();
        var speech = new GatedSpeechCapture();
        Seed(def, 1, "TOGGLE_LX_BEACON");
        Assert.True(MuteWrap.Deliver(def, speech, Settings(), "TOGGLE_LX_BEACON", 2));
        Assert.Equal(new[] { "Beacon: Red" }, speech.All);
    }

    [Fact]
    public void MutedSwitch_IsSilent_AndNotCounted()
    {
        var (def, _) = Clocked();
        var speech = new GatedSpeechCapture();
        var settings = Settings("TOGGLE_LX_BEACON");
        var five = new[] { "SWITCH_L_PACK", "SWITCH_R_PACK", "SWITCH_AIR_TRM", "SWITCH_EXT_AC", "SWITCH_EXT_DC" };
        Seed(def, 0, five);
        Seed(def, 0, "TOGGLE_LX_BEACON");
        for (int i = 1; i <= 10; i++)
            MuteWrap.Deliver(def, speech, settings, "TOGGLE_LX_BEACON", i % 3);
        Assert.Empty(speech.All);
        // Nothing was counted, so the next five unmuted changes all speak.
        foreach (var key in five)
            MuteWrap.Deliver(def, speech, settings, key, 1);
        Assert.Equal(5, speech.All.Count);
    }

    [Fact]
    public void AppEcho_IsNeverCounted()
    {
        // Review Focus 1: an app write's echo (MainForm sets Suppressed) must not feed the burst.
        var (def, _) = Clocked();
        var speech = new GatedSpeechCapture();
        Seed(def, 0, "SWITCH_L_PACK", "SWITCH_R_PACK");
        speech.Suppressed = true;
        for (int i = 1; i <= 10; i++) def.ProcessSimVarUpdate("SWITCH_L_PACK", i % 2, speech);
        speech.Suppressed = false;
        Assert.True(def.ProcessSimVarUpdate("SWITCH_R_PACK", 1, speech));
        Assert.Equal(new[] { "Right Pack: Off" }, speech.All);
    }

    [Fact]
    public void PresetBurst_SpeaksFiveThenOneSummary()
    {
        // Review Focus 2: an EFB preset flips 30 or more switches at once.
        var (def, setNow) = Clocked();
        var speech = new GatedSpeechCapture();
        var settings = Settings();
        var keys = Switches(def, 34);
        Seed(def, -1, keys.ToArray());
        for (int i = 0; i < keys.Count; i++)
        {
            setNow(T0.AddMilliseconds(i * 50));
            MuteWrap.Deliver(def, speech, settings, keys[i], 1);
        }
        Assert.Equal(5, speech.All.Count);

        setNow(T0.AddMilliseconds(33 * 50 + 500));
        def.TickBurstSummary(speech);
        Assert.Equal(5, speech.All.Count);

        setNow(T0.AddMilliseconds(33 * 50 + 1600));
        def.TickBurstSummary(speech);
        Assert.Equal("34 cockpit switches changed", speech.All[^1]);
        def.TickBurstSummary(speech);
        Assert.Equal(6, speech.All.Count);
    }

    [Fact]
    public void SwitchAway_DropsAPendingSummary()
    {
        // Review Focus 4: nothing pending may reach the next aircraft.
        var (def, setNow) = Clocked();
        var speech = new GatedSpeechCapture();
        var keys = Switches(def, 10);
        Seed(def, -1, keys.ToArray());
        foreach (var k in keys) def.ProcessSimVarUpdate(k, 1, speech);
        def.OnSwitchedAway();
        setNow(T0.AddSeconds(10));
        def.TickBurstSummary(speech);
        Assert.Equal(5, speech.All.Count);
    }

    [Fact]
    public void Buttons_AreNotSelfAnnounced()
    {
        var (def, _) = Clocked();
        var speech = new GatedSpeechCapture();
        Assert.False(def.ProcessSimVarUpdate("BUTTON_CVR_TEST", 1, speech));
        Assert.Empty(speech.All);
    }

    [Fact]
    public void OpenCombo_FollowsAnOutsideChange()
    {
        // The definition speaks the change itself (returns true), so MainForm refreshes an open
        // combo only through RefreshControlWhenDefHandled.
        var v = new IniBuildsGlobal6000Definition().GetVariables();
        Assert.True(v["TOGGLE_LX_BEACON"].RefreshesControlWhenDefHandled(2));
        Assert.False(v["TOGGLE_LX_BEACON"].RefreshesControlWhenDefHandled(7));
        Assert.True(v["LIGHT_NAV"].RefreshesControlWhenDefHandled(1));
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void UnknownValue_IsSpokenInvariant(string culture)
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            var (def, _) = Clocked();
            var speech = new GatedSpeechCapture();
            Seed(def, 50, "KNOB_COCKPIT_TEMP");
            def.ProcessSimVarUpdate("KNOB_COCKPIT_TEMP", 37.5, speech);
            Assert.Equal(new[] { "Cockpit Temperature: 37.5" }, speech.All);
        }
        finally { CultureInfo.CurrentCulture = previous; }
    }

    [Fact]
    public void ReleaseOfOwnWrite_IsSilent_AndNotCounted()
    {
        // Review Focus 3: MainForm's echo is used up by the press's delivery; the release is the
        // definition's own write, and its read-back must not speak as an outside change.
        var (def, setNow) = Clocked();
        var speech = new GatedSpeechCapture();
        Seed(def, 1, "TOGGLE_L_TEMP");
        def.NoteOwnWrite("TOGGLE_L_TEMP");
        setNow(T0.AddMilliseconds(IniBuildsGlobal6000Definition.OwnWriteEchoMs - 100));
        def.ProcessSimVarUpdate("TOGGLE_L_TEMP", 0, speech);
        Assert.Empty(speech.All);

        setNow(T0.AddMilliseconds(IniBuildsGlobal6000Definition.OwnWriteEchoMs + 100));
        def.ProcessSimVarUpdate("TOGGLE_L_TEMP", 1, speech);
        Assert.Single(speech.All);
    }

    [Fact]
    public void AutopilotState_SpeaksWithoutTheBurstGate()
    {
        var (def, _) = Clocked();
        var speech = new GatedSpeechCapture();
        var keys = Switches(def, 6);
        Seed(def, -1, keys.ToArray());
        Seed(def, 0, "AP_MASTER_STATE");
        foreach (var k in keys) def.ProcessSimVarUpdate(k, 1, speech);
        Assert.Equal(5, speech.All.Count);
        def.ProcessSimVarUpdate("AP_MASTER_STATE", 1, speech);
        Assert.Equal("Autopilot: Engaged", speech.All[^1]);
    }

    [Fact]
    public void Vnav_UnmeasuredValue_IsSilent()
    {
        var (def, _) = Clocked();
        var speech = new GatedSpeechCapture();
        Seed(def, 0, "AP_VNAV_STATE");
        def.ProcessSimVarUpdate("AP_VNAV_STATE", 1, speech);
        def.ProcessSimVarUpdate("AP_VNAV_STATE", 2, speech);
        Assert.Equal(new[] { "VNAV: On" }, speech.All);
    }

    [Fact]
    public void MuteList_IsTheGlobals()
    {
        var s = Settings("x");
        Assert.Same(s.Global6000DisabledMonitorVariablesSet, DefAnnounceMuteSets.For(IniBuildsGlobal6000Definition.Code, s));
    }
}
