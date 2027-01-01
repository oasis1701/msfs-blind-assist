using System.Globalization;
using MSFSBlindAssist.Aircraft.Citation680;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The autopilot mode rows with the FMA muted or unread (C680-BUGS "Glideslope capture is not spoken when FMA changes
/// are muted", EDDF 25L 2026-12-11): the definition speaks them from its own baseline, since MainForm's monitor never
/// saw a mode row while the FMA spoke for it, and took each row's first change after the mute as its silent initial
/// value. No FMA monitor in the suite: the FMA reads as unread, so the rows speak.
/// </summary>
public sealed class C680ModeRowTests
{
    private static readonly Dictionary<string, MSFSBlindAssist.SimConnect.SimVarDefinition> Vars = new SkywardC680Definition().GetVariables();

    [Fact]
    public void TheGlideslopeCaptureIsSaid()
    {
        var def = new SkywardC680Definition();
        var speech = new SpeechCapture();
        UnderCulture("de-DE", () =>
        {
            Assert.True(def.ProcessSimVarUpdate(SkywardC680Definition.GsActiveKey, 0, speech));   // the baseline: silent
            Assert.Empty(speech.All);
            Assert.True(def.ProcessSimVarUpdate(SkywardC680Definition.GsActiveKey, 1, speech));
        });
        Assert.Equal(new[] { "Glideslope or Glidepath Capture: Captured" }, speech.All);
    }

    [Fact]
    public void TheApproachArmingIsSaid()
    {
        var def = new SkywardC680Definition();
        var speech = new SpeechCapture();
        def.ProcessSimVarUpdate(SkywardC680Definition.GsArmedKey, 0, speech);
        def.ProcessSimVarUpdate(SkywardC680Definition.GsArmedKey, 1, speech);
        Assert.Equal(new[] { "Glideslope or Glidepath: Armed" }, speech.All);
    }

    // Going off waits for a capture, which says it instead: never "Not armed" on the capture's own update.
    [Fact]
    public void TheArmedRowGoingOffIsNotSaidAtOnce()
    {
        var def = new SkywardC680Definition();
        var speech = new SpeechCapture();
        def.ProcessSimVarUpdate(SkywardC680Definition.GsArmedKey, 1, speech);
        Assert.True(def.ProcessSimVarUpdate(SkywardC680Definition.GsArmedKey, 0, speech));
        Assert.Empty(speech.All);
    }

    [Theory]
    [InlineData(1.0, true)]
    [InlineData(0.0, false)]
    [InlineData(null, false)]
    public void TheArmedRowGoesOffOnACapture(double? gsActive, bool capture)
        => Assert.Equal(capture, SkywardC680Definition.ArmedOffIsCapture(gsActive));

    [Fact]
    public void EveryModeRowSpeaksItsChangeOnceFromItsBaseline()
    {
        var def = new SkywardC680Definition();
        foreach (var key in def.FmaModeRows)
        {
            var speech = new SpeechCapture();
            Assert.True(def.ProcessSimVarUpdate(key, 0, speech), $"{key} fell through to the generic path");
            Assert.True(def.ProcessSimVarUpdate(key, 0, speech));   // unchanged: nothing
            Assert.Empty(speech.All);
            if (key == SkywardC680Definition.GsArmedKey) continue;
            def.ProcessSimVarUpdate(key, 1, speech);
            Assert.Equal(new[] { $"{Vars[key].DisplayName}: {Vars[key].ValueDescriptions[1]}" }, speech.All);
        }
    }

    // A flight load or a reconnect: what the new flight delivers re-baselines silently, and once the aircraft has gone
    // quiet a change speaks against it; a row the load did not change keeps its baseline, so its first change speaks.
    [Fact]
    public void AFlightLoadReBaselinesSilentlyAndKeepsTheBaselines()
    {
        var def = new SkywardC680Definition();
        var speech = new SpeechCapture();
        def.ProcessSimVarUpdate(SkywardC680Definition.GsActiveKey, 0, speech);
        def.ProcessSimVarUpdate(SkywardC680Definition.GsArmedKey, 0, speech);
        def.OnSimContextReset();
        def.ProcessSimVarUpdate(SkywardC680Definition.GsActiveKey, 1, speech);   // the new flight's value
        Assert.Empty(speech.All);
        for (int cycle = 0; cycle < 10; cycle++) def.OnContinuousBatchDelivered(1);   // the aircraft has gone quiet
        def.ProcessSimVarUpdate(SkywardC680Definition.GsArmedKey, 1, speech);   // unchanged by the load: its baseline stays
        def.ProcessSimVarUpdate(SkywardC680Definition.GsActiveKey, 0, speech);
        Assert.Equal(new[] { "Glideslope or Glidepath: Armed", "Glideslope or Glidepath Capture: Not captured" }, speech.All);
    }

    // Review of PR 393, item 2: with the engines running some value changes every second, and counting every variable kept
    // the re-baseline silent for its whole 30 cycles. Only a row the announcers speak holds it open.
    [Fact]
    public void AValueNobodySpeaksDoesNotHoldTheReBaselineOpen()
    {
        var def = new SkywardC680Definition();
        var speech = new SpeechCapture();
        def.ProcessSimVarUpdate(SkywardC680Definition.GsArmedKey, 0, speech);
        def.OnSimContextReset();
        for (int cycle = 0; cycle < C680LoadSettle.QuietDeliveries; cycle++)
        {
            def.ProcessSimVarUpdate("C680_N1_TGT_L", 60 + cycle, speech);
            def.OnContinuousBatchDelivered(1);
        }
        speech.All.Clear();
        def.ProcessSimVarUpdate(SkywardC680Definition.GsArmedKey, 1, speech);
        Assert.Equal(new[] { "Glideslope or Glidepath: Armed" }, speech.All);
    }

    // A row they do speak, still moving, does hold it: the new flight's values go on arriving.
    [Fact]
    public void ASpokenRowStillMovingHoldsTheReBaselineOpen()
    {
        var def = new SkywardC680Definition();
        var speech = new SpeechCapture();
        def.ProcessSimVarUpdate(SkywardC680Definition.GsArmedKey, 0, speech);
        def.OnSimContextReset();
        for (int cycle = 0; cycle < 2 * C680LoadSettle.QuietDeliveries; cycle++)
        {
            def.ProcessSimVarUpdate("C680_COM1_ACT", 118 + cycle, speech);
            def.OnContinuousBatchDelivered(1);
        }
        speech.All.Clear();
        def.ProcessSimVarUpdate(SkywardC680Definition.GsArmedKey, 1, speech);
        Assert.Empty(speech.All);
    }

    private static void UnderCulture(string name, Action action)
    {
        var saved = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo(name);
        try { action(); }
        finally { CultureInfo.CurrentCulture = saved; }
    }
}
