using System.Globalization;
using MSFSBlindAssist.Aircraft.DA40;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The GMA 1347 keys and the VOL settings on the Audio panel (measured live on the NG,
/// 2026-10-06): every key has a push node in the model, a placard name, an input event
/// that takes a value, and a stock event that moves the same simvar.
/// </summary>
public class CowsDA40AudioPanelTests
{
    [Theory]
    [InlineData(DA40Variant.NG)]
    [InlineData(DA40Variant.XLS)]
    public void EveryKeyIsAButtonOnTheAudioPanelThatShowsItsLight(DA40Variant variant)
    {
        var def = new CowsDA40Definition(variant);
        var vars = def.GetVariables();
        var audio = def.GetPanelControls()["Audio"];

        foreach (var key in CowsDA40Definition.GmaKeys)
        {
            Assert.Contains(key.VarKey, audio);
            var v = vars[key.VarKey];
            Assert.Equal(key.Placard, v.DisplayName);
            Assert.True(v.IsAnnounced, key.VarKey);
            Assert.True(v.RenderAsButton && !v.SuppressRestingButtonState, key.VarKey);
            Assert.Equal(new[] { "Off", "On" }, v.ValueDescriptions.OrderBy(p => p.Key).Select(p => p.Value));
            Assert.StartsWith("AS1000_MID_", key.InputEvent);
        }

        // The red Display Backup push under the same panel latches too.
        Assert.True(vars["DA40_STBY_DISPLAY_BACKUP"].RenderAsButton);
    }

    [Theory]
    [InlineData("DA40_AUDIO_COM1_MIC", 1, "On")]
    [InlineData("DA40_AUDIO_COM2_MIC", 1, "Off")]
    [InlineData("DA40_AUDIO_COM2_MIC", 2, "On")]
    [InlineData("DA40_AUDIO_COM1_MIC", 0, "")]   // not read yet
    [InlineData("DA40_AUDIO_NAV1_IDENT", 1, "")]
    public void TheMicKeysShowWhichRadioTransmits(string key, int transmitRadio, string shown)
        => Assert.Equal(shown, CowsDA40Definition.MicKeyState(key, transmitRadio));

    [Fact]
    public void TheMicKeysAreNamedFromTheNewTransmitReadingNotTheOneBefore()
    {
        // MainForm renames a row's buttons before the definition sees the row, so the definition
        // renames them itself once it has it (seen live: both stayed one change behind).
        var def = new CowsDA40Definition(DA40Variant.NG);
        var named = new List<string>();
        def.RelabelControl = key => named.Add(def.TryDescribeControlState(key, out string s) ? key[^8..] + " " + s : key);
        def.ProcessSimVarUpdate("DA40_AUDIO_TRANSMIT", 0, null!);
        def.ProcessSimVarUpdate("DA40_AUDIO_TRANSMIT", 0, null!);
        def.ProcessSimVarUpdate("DA40_AUDIO_TRANSMIT", 1, null!);
        Assert.Equal(new[] { "COM1_MIC On", "COM2_MIC Off", "COM1_MIC Off", "COM2_MIC On" }, named);
    }

    [Fact]
    public void TheMicKeysFollowTheTransmitRowWhichIsOnNoPanel()
    {
        var def = new CowsDA40Definition(DA40Variant.NG);
        var vars = def.GetVariables();
        foreach (string mic in new[] { "DA40_AUDIO_COM1_MIC", "DA40_AUDIO_COM2_MIC" })
            Assert.Equal(new[] { "DA40_AUDIO_TRANSMIT" }, vars[mic].StateVariables);
        Assert.True(vars["DA40_AUDIO_TRANSMIT"].IsAnnounced);
        Assert.DoesNotContain(def.GetPanelControls(), p => p.Value.Contains("DA40_AUDIO_TRANSMIT"));
    }

    [Theory]
    [InlineData(0, null, 0, 1)]
    [InlineData(1, null, 0, 0)]
    [InlineData(null, null, 0, 1)]
    // The first press's On is not back yet: the second asks for Off.
    [InlineData(0, 1, 400, 0)]
    // Long answered: the row is what counts.
    [InlineData(0, 1, 4000, 1)]
    public void APressAsksForTheOtherState(int? row, int? lastTarget, int msSince, int target)
    {
        var now = new DateTime(2026, 12, 30, 12, 0, 0, DateTimeKind.Utc);
        (double, DateTime)? last = lastTarget is int l ? (l, now.AddMilliseconds(-msSince)) : null;
        Assert.Equal(target, CowsDA40Definition.KeyPressTarget(row, last, now));
    }

    [Theory]
    [InlineData("DA40_AUDIO_COM1_VOL_SET", 62.4, "62 (>K:COM1_VOLUME_SET)")]
    [InlineData("DA40_AUDIO_COM2_VOL_SET", 100, "100 (>K:COM2_VOLUME_SET)")]
    [InlineData("DA40_AUDIO_NAV1_VOL_SET", -5, "0 (>K:NAV1_VOLUME_SET_EX1)")]
    [InlineData("DA40_AUDIO_NAV2_VOL_SET", 140, "100 (>K:NAV2_VOLUME_SET_EX1)")]
    public void AVolumeIsAWholePercentage(string key, double value, string rpn)
    {
        var prior = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            Assert.Equal(rpn, CowsDA40Definition.VolumeWrite(key, value));
        }
        finally { CultureInfo.CurrentCulture = prior; }
    }

    [Fact]
    public void AToggleFallbackOnlyFiresWhenTheKeyIsNotAlreadyThere()
    {
        var nav1 = CowsDA40Definition.GmaKeys.Single(k => k.VarKey == "DA40_AUDIO_NAV1_IDENT");
        Assert.Equal("(A:NAV SOUND:1, Bool) 1 != if{ 1 (>K:RADIO_VOR1_IDENT_TOGGLE) }",
            CowsDA40Definition.GmaFallbackWrite(nav1, 1));

        var mkr = CowsDA40Definition.GmaKeys.Single(k => k.VarKey == "DA40_AUDIO_MKR_MUTE");
        Assert.Equal("0 (>K:MARKER_BEACON_TEST_MUTE)", CowsDA40Definition.GmaFallbackWrite(mkr, 0));
    }

    [Theory]
    // MSFSBA pressed a MIC key; the receive flags moved with it - not news.
    [InlineData("DA40_AUDIO_COM1_RECEIVE", "DA40_AUDIO_TRANSMIT", 900, true)]
    [InlineData("DA40_AUDIO_COM2_RECEIVE", "DA40_AUDIO_TRANSMIT", 1800, true)]
    // The key MSFSBA pressed is MainForm's own echo, not this one's.
    [InlineData("DA40_AUDIO_COM2_RECEIVE", "DA40_AUDIO_COM2_RECEIVE", 500, false)]
    // After the grace, or with no write of ours, a change is somebody else's and speaks.
    [InlineData("DA40_AUDIO_COM2_RECEIVE", "DA40_AUDIO_TRANSMIT", 3000, false)]
    [InlineData("DA40_AUDIO_COM2_RECEIVE", "", 100, false)]
    // Only the COM audio keys are coupled.
    [InlineData("DA40_AUDIO_NAV1_IDENT", "DA40_AUDIO_COM2_RECEIVE", 100, false)]
    public void AKnockOnChangeFromOurOwnWriteIsSilent(string changed, string ownKey, int msSince, bool silent)
        => Assert.Equal(silent,
            CowsDA40Definition.IsComAudioSideEffect(changed, ownKey, TimeSpan.FromMilliseconds(msSince)));

    [Fact]
    public void AKnockOnChangeStillRenamesItsButton()
    {
        var vars = new CowsDA40Definition(DA40Variant.NG).GetVariables();
        foreach (var key in CowsDA40Definition.ComAudioKeys)
            Assert.True(vars[key].RefreshesControlWhenDefHandled(1) && vars[key].RefreshesControlWhenDefHandled(0), key);
    }

    [Fact]
    public void OnlyPageSnapshotAircraftPauseTheStatusRefreshForACombo()
    {
        // SIM-29: the DA40 keeps its list live; an aircraft whose status box is a page
        // snapshot behind a page combo keeps the full pause.
        Assert.False(new CowsDA40Definition(DA40Variant.NG).StatusRefreshPausesWhileComboFocused);
        Assert.True(new MSFSBlindAssist.Aircraft.FlyByWireA380Definition().StatusRefreshPausesWhileComboFocused);
        Assert.True(new MSFSBlindAssist.Aircraft.FlyByWireA320Definition().StatusRefreshPausesWhileComboFocused);
        Assert.True(new MSFSBlindAssist.Aircraft.PMDG777Definition().StatusRefreshPausesWhileComboFocused);
        // No page snapshot on the Fenix: its list stays live like the DA40's.
        Assert.False(new MSFSBlindAssist.Aircraft.FenixA320Definition().StatusRefreshPausesWhileComboFocused);
    }

    [Theory]
    [InlineData("DA40_AUDIO_COM1_RECEIVE", 1)]
    [InlineData("DA40_AUDIO_COM2_RECEIVE", 2)]
    [InlineData("DA40_AUDIO_NAV1_IDENT", 0)]
    public void OnlyTheComReceiveKeysNameARadio(string key, int radio)
        // The transmitting radio is always heard; only these two can be refused for it.
        => Assert.Equal(radio, CowsDA40Definition.ReceiveKeyRadio(key));

    // ---------- A press overtaken before its answer is back ----------

    private static readonly SimConnectManager Sim = new(IntPtr.Zero);

    /// <summary>COM1 lit, COM2 MIC and then COM1 MIC within one batch: "COM2 MIC: no change" was said of a press already undone.</summary>
    [Fact]
    public void AMicPressTakenBackIsNoLongerWaitedFor()
    {
        var def = new CowsDA40Definition(DA40Variant.NG);
        var said = new SpeechCapture();
        def.ProcessSimVarUpdate("DA40_AUDIO_TRANSMIT", 0, said);
        try
        {
            Press(def, "DA40_AUDIO_COM2_MIC", said);
            Assert.Equal(1, def.AwaitedKeyPress("DA40_AUDIO_TRANSMIT"));
            Press(def, "DA40_AUDIO_COM1_MIC", said);
            Assert.Equal(0, def.AwaitedKeyPress("DA40_AUDIO_TRANSMIT"));
            Assert.Equal(new[] { "COM1 MIC: On" }, said.All);
        }
        finally { def.StopBackgroundWork(); }
    }

    /// <summary>With nothing under way a lit MIC pressed again is not waited for: nothing is to change.</summary>
    [Fact]
    public void ALitMicPressedAgainWaitsForNothing()
    {
        var def = new CowsDA40Definition(DA40Variant.NG);
        var said = new SpeechCapture();
        def.ProcessSimVarUpdate("DA40_AUDIO_TRANSMIT", 0, said);
        Press(def, "DA40_AUDIO_COM1_MIC", said);
        Assert.Null(def.AwaitedKeyPress("DA40_AUDIO_TRANSMIT"));
        Assert.Equal(new[] { "COM1 MIC: On" }, said.All);
    }

    /// <summary>A MIC moves the receive keys itself, so an earlier press of theirs can no longer be judged.</summary>
    [Fact]
    public void AMicPressEndsTheWaitForAReceiveKey()
    {
        var def = new CowsDA40Definition(DA40Variant.NG);
        var said = new SpeechCapture();
        def.ProcessSimVarUpdate("DA40_AUDIO_TRANSMIT", 0, said);
        try
        {
            Press(def, "DA40_AUDIO_COM2_RECEIVE", said);
            Assert.Equal(1, def.AwaitedKeyPress("DA40_AUDIO_COM2_RECEIVE"));
            Press(def, "DA40_AUDIO_COM2_MIC", said);
            Assert.Null(def.AwaitedKeyPress("DA40_AUDIO_COM2_RECEIVE"));
        }
        finally { def.StopBackgroundWork(); }
    }

    private static void Press(CowsDA40Definition def, string key, SpeechCapture said)
        => def.HandleUIVariableSet(key, 1, def.GetVariables()[key], Sim, said);
}
