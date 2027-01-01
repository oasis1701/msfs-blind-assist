using System.Globalization;
using MSFSBlindAssist.Aircraft.Citation680;
using MSFSBlindAssist.Services;
using MSFSBlindAssist.Settings;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The aircraft's own stall warning (C680-BUGS, ESSA-EDDF 2026-12-11): the vendor's shaker L:vars, which drive its
/// shakers and their sound, read every frame they change and spoken as the warning starts and ends.
/// </summary>
[Collection("SettingsManagerGlobalState")]   // the mute tests below change the shared Ctrl+M list
public sealed class C680StallWarningTests
{
    [Theory]
    [InlineData(false, true, "Stall warning")]
    [InlineData(true, false, "Stall warning off")]
    [InlineData(true, true, null)]
    [InlineData(false, false, null)]
    public void TheLineSaysTheWarningsStartAndEnd(bool wasOn, bool on, string? line)
        => Assert.Equal(line, SkywardC680Definition.StallWarningLine(wasOn, on));

    [Fact]
    public void EitherShakerStartsItAndBothMustStopToEndIt()
    {
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("sv-SE");
            var def = new SkywardC680Definition();
            var speech = new SpeechCapture();
            Assert.True(def.ProcessSimVarUpdate("C680_SHAKER_L", 1, speech));
            Assert.True(def.ProcessSimVarUpdate("C680_SHAKER_R", 1, speech));
            Assert.True(def.ProcessSimVarUpdate("C680_SHAKER_L", 0, speech));
            Assert.Equal(new[] { "Stall warning" }, speech.All);
            Assert.True(def.ProcessSimVarUpdate("C680_SHAKER_R", 0, speech));
            Assert.Equal(new[] { "Stall warning", "Stall warning off" }, speech.All);
        }
        finally { CultureInfo.CurrentCulture = saved; }
    }

    [Fact]
    public void AResettingFirstReadingOfOffSaysNothing()
    {
        var def = new SkywardC680Definition();
        var speech = new SpeechCapture();
        def.ProcessSimVarUpdate("C680_SHAKER_L", 0, speech);
        def.ProcessSimVarUpdate("C680_SHAKER_R", 0, speech);
        Assert.Empty(speech.All);
    }

    /// <summary>Records what the real announcer would say: nothing while its owner mutes it.</summary>
    private sealed class HeardSpeech : MSFSBlindAssist.Accessibility.ScreenReaderAnnouncer
    {
        public HeardSpeech() : base(IntPtr.Zero) { }
        public List<string> Heard { get; } = new();
        public override void AnnounceImmediate(string message) { if (!OwnerMute) Heard.Add(message); }
        public override void Announce(string message) { if (!OwnerMute) Heard.Add(message); }
    }

    // Review of PR 393, item 2: the silent re-baseline after a flight load or a reconnect swallowed the stall warning.
    [Fact]
    public void AStallWarningDuringTheReBaselineIsSaid()
    {
        var def = new SkywardC680Definition();
        var speech = new HeardSpeech();
        def.OnSimContextReset();
        def.ProcessSimVarUpdate(SkywardC680Definition.GsActiveKey, 1, speech);   // re-baselined: silent
        def.ProcessSimVarUpdate("C680_SHAKER_L", 1, speech);
        def.ProcessSimVarUpdate("C680_SHAKER_L", 0, speech);
        Assert.Equal(new[] { "Stall warning", "Stall warning off" }, speech.Heard);
    }

    // A drop in the middle of a warning: the first shaker comes back off while the other's old reading says on.
    [Fact]
    public void AWarningCutOffByAResetIsNotSaidAgain()
    {
        var def = new SkywardC680Definition();
        def.ProcessSimVarUpdate("C680_SHAKER_L", 1, new HeardSpeech());
        def.ProcessSimVarUpdate("C680_SHAKER_R", 1, new HeardSpeech());
        def.OnSimContextReset();
        var speech = new HeardSpeech();
        def.ProcessSimVarUpdate("C680_SHAKER_L", 0, speech);
        def.ProcessSimVarUpdate("C680_SHAKER_R", 0, speech);
        Assert.Empty(speech.Heard);
    }

    // Half a second of warning falls between two 1 Hz batches: each shaker has its own per-frame subscription.
    [Fact]
    public void TheShakersAreReadEveryFrameTheyChange()
    {
        var vars = new SkywardC680Definition().GetVariables();
        foreach (var key in SkywardC680Definition.StallWarningKeys)
        {
            var d = vars[key];
            Assert.Equal(UpdateFrequency.Continuous, d.UpdateFrequency);
            Assert.True(d.IsAnnounced && d.ExcludeFromBatch && d.HighFrequency, key);
            Assert.Equal(SimVarType.LVar, d.Type);
            Assert.StartsWith("SW_SOV_HANDLING_STICKSHAKER_", d.Name);
        }
    }

    // One line, one Ctrl+M row: the shakers have none of their own, "Stall Warning" is listed once.
    [Fact]
    public void CtrlMListsOneStallWarningRowAndNoShakerRows()
    {
        var rows = MonitorRowBuilder.Build(new SkywardC680Definition().GetVariables());
        Assert.DoesNotContain(rows, r => SkywardC680Definition.StallWarningKeys.Contains(r.Key));
        Assert.Single(rows, r => r.Key == SkywardC680Definition.StallWarningMuteKey);
    }
}

/// <summary>The "Stall Warning" row mutes the line: it speaks immediately, past MainForm's mute wrap, so it checks the row itself.</summary>
[Collection("SettingsManagerGlobalState")]
public sealed class C680StallWarningMuteTests : IDisposable
{
    private readonly bool _wasMuted = SettingsManager.Current.C680DisabledMonitorVariablesSet.Contains(SkywardC680Definition.StallWarningMuteKey);

    public void Dispose()
    {
        if (_wasMuted) SettingsManager.Current.C680DisabledMonitorVariablesSet.Add(SkywardC680Definition.StallWarningMuteKey);
        else SettingsManager.Current.C680DisabledMonitorVariablesSet.Remove(SkywardC680Definition.StallWarningMuteKey);
    }

    [Fact]
    public void MutedTheWarningSaysNothingAndUnmutedOnlyWhatFollows()
    {
        var def = new SkywardC680Definition();
        var speech = new SpeechCapture();
        SettingsManager.Current.C680DisabledMonitorVariablesSet.Add(SkywardC680Definition.StallWarningMuteKey);
        def.ProcessSimVarUpdate("C680_SHAKER_L", 1, speech);
        Assert.Empty(speech.All);

        SettingsManager.Current.C680DisabledMonitorVariablesSet.Remove(SkywardC680Definition.StallWarningMuteKey);
        def.ProcessSimVarUpdate("C680_SHAKER_R", 1, speech);   // still on: no new start
        Assert.Empty(speech.All);
        def.ProcessSimVarUpdate("C680_SHAKER_L", 0, speech);
        def.ProcessSimVarUpdate("C680_SHAKER_R", 0, speech);
        Assert.Equal(new[] { "Stall warning off" }, speech.All);
    }

    [Fact]
    public void TheRowItselfSpeaksNothing()
    {
        var speech = new SpeechCapture();
        Assert.True(new SkywardC680Definition().ProcessSimVarUpdate(SkywardC680Definition.StallWarningMuteKey, 1, speech));
        Assert.Empty(speech.All);
    }
}
