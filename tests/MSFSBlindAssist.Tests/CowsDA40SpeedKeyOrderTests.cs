using MSFSBlindAssist.Aircraft.DA40;
using MSFSBlindAssist.Hotkeys;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// Of two speed keys pressed close together only the later one speaks, Shift+6 included: it answers at once, and a key pressed
/// before it, still waiting for the PFD's speed tape, must not talk over it.
/// </summary>
public class CowsDA40SpeedKeyOrderTests
{
    [Fact]
    public async Task ASpeedKeyStillWaitingForThePfdDoesNotTalkOverTheFlapLimit()
    {
        var def = new CowsDA40Definition(DA40Variant.NG);
        var sim = new SimConnectManager(IntPtr.Zero);
        var said = new SpeechCapture();
        var pfd = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        def.SuspendCasMonitor(true, _ => pfd.Task);

        def.HandleHotkeyAction(HotkeyAction.ReadSpeedGD, sim, said, null!, null!);
        Assert.Empty(said.All);
        def.HandleHotkeyAction(HotkeyAction.ReadSpeedVFE, sim, said, null!, null!);
        string limit = Assert.Single(said.All);

        pfd.SetResult("");
        await Task.Delay(300);
        Assert.Equal(new[] { limit }, said.All);
    }
}
