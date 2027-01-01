using MSFSBlindAssist.SimConnect;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.Services;

/// <summary>
/// The sim's own tablet panel, shown and hidden from its toolbar as a sighted pilot does (STAB-16).
///
/// Coherent gives the tablet's view animation frames only while something shows it (STAB-15). An
/// aircraft with a tablet of its own shows the sim's nowhere, and the parts of an app that only move
/// with frames then never fill in: measured 2026-11-15 with the iniBuilds A350, the Pilot book's
/// logbook list stayed "loading" (its size comes from a ResizeObserver polyfill that waits for a
/// frame) until the sim's tablet panel was opened from the toolbar, when it listed all 135 flights.
/// The reader then offers <see cref="ActionIdx"/>, which the tablet window hands to MainForm.
///
/// The button is pressed on the toolbar's own page through <see cref="CoherentSimToolbar"/>, the one
/// the in-sim toolbar window uses too, by its panel ID: one lock for both windows, so the page never
/// sees two sockets of ours (DBG-9, TBAR-4), and no title the sim translates (TBAR-3). A press only
/// TOGGLES, so whether the panel shows is read from the tablet's view itself: frames arrive while the
/// sim draws it, which the toolbar's own state does not say (paused, in a menu). What MSFSBA showed is
/// remembered in that page (window.__MSFSBA_TABLET_SHOWN), so a new flight, which reloads it, forgets.
/// </summary>
public static class SimTabletPanel
{
    /// <summary>The idx of the reader's synthetic Show / Hide the tablet button (A.SHOW_TABLET_IDX).</summary>
    public const int ActionIdx = 990002;

    /// <summary>The tablet's panel ID on the sim's toolbar.</summary>
    internal const string PanelId = "PANEL_EFB";

    /// <summary>
    /// What a Show or Hide did. AlreadyShown presses nothing: the view got frames before any press, so the
    /// panel is the pilot's own, or MSFSBA's still up. Unknown and Failed press nothing (the reader did not answer; the
    /// button could not be pressed); Unverified and StillShown follow a press (no answer after it;
    /// the frames kept coming), so the caller never presses again on them. NotDrawn presses nothing
    /// either: MSFSBA showed the panel and its view gets no frames, so the pilot closed it, or the
    /// sim shows it without drawing it (paused, in a menu); the mark is kept.
    /// </summary>
    public enum Outcome { Shown, AlreadyShown, NotShown, Hidden, AlreadyHidden, Unknown, Failed, Unverified, StillShown, NotDrawn }

    // In the tablet's view, through the reader (A.watchFrames): ask for a frame now, then whether one came.
    internal const string FrameProbeStart =
        "(function(){var A=window.__MSFSBA_SIM_TABLET;if(!A||!A.watchFrames)return '';A._probeT0=Date.now();A.watchFrames();return 'ok';})()";
    internal const string FrameProbeRead =
        "(function(){var A=window.__MSFSBA_SIM_TABLET;if(!A||!A._probeT0)return '';return A._lastFrame>=A._probeT0?'frames':'none';})()";
    internal const string MarkShown = "(function(){window.__MSFSBA_TABLET_SHOWN=true;var A=window.__MSFSBA_SIM_TABLET;if(A&&A._markDirty)A._markDirty();return 'ok';})()";
    internal const string MarkHidden = "(function(){window.__MSFSBA_TABLET_SHOWN=false;var A=window.__MSFSBA_SIM_TABLET;if(A&&A._markDirty)A._markDirty();return 'ok';})()";
    // '' until the reader is installed, so a press is never made that its frame watch could not check.
    internal const string ReadShown =
        "(function(){var A=window.__MSFSBA_SIM_TABLET;if(!A||!A.watchFrames)return '';return window.__MSFSBA_TABLET_SHOWN?'true':'false';})()";
    // The panel opening must never leave the pilot's keyboard with the tablet (STAB-1).
    internal const string ReleaseKeyboard = "(function(){var A=window.__MSFSBA_SIM_TABLET;if(A&&A.releaseKeyboard)A.releaseKeyboard();return 'ok';})()";
    // Stamped before each press: the reader keeps the button listed while frames start or stop (A.tabletOffer).
    internal const string StampPress = "(function(){window.__MSFSBA_TABLET_PRESS_AT=Date.now();return 'ok';})()";
    // Before Show's press: only a box the panel's opening focuses is released after it (STAB-1), never
    // a field recorded earlier.
    internal const string ClearFocusRecord = "(function(){window.__MSFSBA_LAST_FOCUS=null;return 'ok';})()";

    private static readonly SemaphoreSlim OnePress = new(1, 1);
    private static readonly CancellationTokenSource ShutDownToken = new();

    /// <summary>
    /// MSFSBA is exiting: no press after this one, one still waiting for the toolbar page included, so
    /// a Show or Hide still running when the exit's own Hide is done cannot press the button again
    /// behind it.
    /// </summary>
    public static void ShutDown() => ShutDownToken.Cancel();

    /// <summary>True once MSFSBA is exiting: nothing more is said about the panel.</summary>
    public static bool IsShutDown => ShutDownToken.IsCancellationRequested;

    /// <summary>
    /// Presses the toolbar's tablet button. True when it was pressed; false when the debugger, the
    /// toolbar page or its tablet button could not be reached (logged), a press is still running
    /// (one at a time: a second toggle would undo it), or MSFSBA is exiting.
    /// <paramref name="heldPageId"/> is the page the in-sim toolbar window's link holds, never evaluated on.
    /// The press runs off the caller's thread whole: asked for on the UI thread, it would else hold the
    /// toolbar page's lock until that thread pumps, and exit blocks it while the toolbar window's panel
    /// waits for the same lock to close.
    /// </summary>
    internal static Task<bool> ToggleAsync(ISimToolbar toolbar, int? heldPageId)
    {
        if (IsShutDown || !OnePress.Wait(0)) return Task.FromResult(false);
        return Task.Run(() => PressToolbarAsync(toolbar, heldPageId));
    }

    private static async Task<bool> PressToolbarAsync(ISimToolbar toolbar, int? heldPageId)
    {
        try
        {
            bool pressed = await toolbar.ToggleAsync(PanelId, heldPageId, ShutDownToken.Token);
            if (!pressed) Log.Warn("SimTablet", "toolbar: tablet button not pressed");
            return pressed;
        }
        catch (OperationCanceledException) { return false; }   // MSFSBA is exiting
        finally { OnePress.Release(); }
    }

    // Waits (Task.Delay, or a test's own) and counts the time waited: a timeout here is the sum of the
    // waits asked for, never the wall clock, so the tests run at once and never depend on a loaded
    // machine's timing.
    private sealed class Waiter
    {
        private readonly Func<int, Task> _delay;
        public int Waited { get; private set; }
        public Waiter(Func<int, Task>? delay) => _delay = delay ?? (ms => Task.Delay(ms));
        public async Task Wait(int ms) { await _delay(ms); Waited += ms; }
    }

    /// <summary>
    /// Whether the tablet's view gets frames: true when one arrives within <paramref name="timeoutMs"/>,
    /// false when none does, null when the reader did not answer. <paramref name="delay"/> stands in
    /// for Task.Delay in the tests.
    /// </summary>
    public static Task<bool?> ViewGetsFramesAsync(Func<string, Task<string>> eval, int timeoutMs = 1500, int stepMs = 250, Func<int, Task>? delay = null)
        => ViewGetsFramesAsync(eval, new Waiter(delay), timeoutMs, stepMs);

    private static async Task<bool?> ViewGetsFramesAsync(Func<string, Task<string>> eval, Waiter wait, int timeoutMs, int stepMs)
    {
        if (await eval(FrameProbeStart) != "ok") return null;
        int from = wait.Waited;
        while (true)
        {
            await wait.Wait(stepMs);
            string r = await eval(FrameProbeRead);
            if (r == "frames") return true;
            if (r != "none") return null;
            if (wait.Waited - from >= timeoutMs) return false;
        }
    }

    /// <summary>
    /// Whether the view's frames stop after a Hide: none for a whole probe, after 500 ms for the
    /// panel's close, within <paramref name="timeoutMs"/>. Null when the reader did not answer.
    /// </summary>
    public static Task<bool?> ViewStopsFramesAsync(Func<string, Task<string>> eval, int timeoutMs = 2500, int settleMs = 500, int stepMs = 250, Func<int, Task>? delay = null)
        => ViewStopsFramesAsync(eval, new Waiter(delay), timeoutMs, settleMs, stepMs);

    private static async Task<bool?> ViewStopsFramesAsync(Func<string, Task<string>> eval, Waiter wait, int timeoutMs, int settleMs, int stepMs)
    {
        int from = wait.Waited;
        await wait.Wait(settleMs);
        while (true)
        {
            bool? frames = await ViewGetsFramesAsync(eval, wait, 600, stepMs);
            if (frames == null) return null;
            if (frames == false) return true;
            if (wait.Waited - from >= timeoutMs) return false;
        }
    }

    /// <summary>
    /// Shows the panel: presses the button, then waits for the view's frames. Frames that come before the
    /// press mean the tablet already shows (the pilot has just opened it from the toolbar): a press would close
    /// it, so nothing is pressed, and it is not marked as MSFSBA's. With none after the press, the press
    /// is undone (it may have closed a panel the sim shows but does not draw, paused or in its menu),
    /// so the panel is left as it was. A press that answers false may still have reached the sim (TBAR-13):
    /// frames then say it did, and with none it is not undone, as an undo could open the panel. Nothing is
    /// pressed while the reader does not answer, as no press could then be checked or undone.
    /// </summary>
    public static async Task<Outcome> ShowAsync(Func<string, Task<string>> eval, Func<Task<bool>> toggle, Func<int, Task>? delay = null)
    {
        var wait = new Waiter(delay);
        if (await eval(ReadShown) is not ("true" or "false")) return Outcome.Unknown;
        bool? already = await ViewGetsFramesAsync(eval, wait, 1000, 250);
        if (already != false) return already == true ? Outcome.AlreadyShown : Outcome.Unknown;
        await eval(ClearFocusRecord);
        bool pressed = await PressAsync(eval, toggle);
        if (!pressed && IsShutDown) return Outcome.Failed;
        bool? frames = await ViewGetsFramesAsync(eval, wait, 1500, 250);
        // A check that got no answer is asked once more after a moment (the reader re-installing): a
        // panel up but unmarked could not be hidden from the window later.
        if (frames == null) { await wait.Wait(1000); frames = await ViewGetsFramesAsync(eval, wait, 1500, 250); }
        if (frames == true)
        {
            await eval(MarkShown);
            await eval(ReleaseKeyboard);
            return Outcome.Shown;
        }
        if (!pressed) return Outcome.Failed;
        // No frames: undo the press; an undo that could not be pressed leaves it unknown.
        if (frames == false) return await PressAsync(eval, toggle) ? Outcome.NotShown : Outcome.Unverified;
        return Outcome.Unverified;
    }

    // A press, stamped before it and again once it is done (the press itself can take a second), so
    // the reader's 3 s of keeping the button listed count from the press, not from asking for it.
    private static async Task<bool> PressAsync(Func<string, Task<string>> eval, Func<Task<bool>> toggle)
    {
        await eval(StampPress);
        if (!await toggle()) return false;
        await eval(StampPress);
        return true;
    }

    /// <summary>
    /// Hides the panel MSFSBA showed, when it still shows: one MSFSBA never showed is left alone
    /// (AlreadyHidden), and so is one whose view gets no frames (NotDrawn): the pilot closed it, or
    /// the sim shows it without drawing it (paused, in a menu). The two cannot be told apart, so
    /// nothing is pressed (a press would open a closed panel) and the mark is kept: the next Hide
    /// tries again once frames come. <paramref name="cancel"/>, checked after the frame check,
    /// stops it (the window opened again meanwhile). The press counts only once the frames stop
    /// (<paramref name="verify"/>; exit skips it to stay within its time); else StillShown, keeping
    /// the mark, or Unverified when the check got no answer. A press that answers false is checked too, and
    /// is Hidden when the frames stop, else Failed. Unknown (nothing pressed) keeps it too.
    /// </summary>
    public static async Task<Outcome> HideAsync(Func<string, Task<string>> eval, Func<Task<bool>> toggle, Func<bool>? cancel = null, bool verify = true, Func<int, Task>? delay = null)
    {
        var wait = new Waiter(delay);
        string mark = await eval(ReadShown);
        if (mark == "false") return Outcome.AlreadyHidden;
        if (mark != "true") return Outcome.Unknown;
        bool? frames = await ViewGetsFramesAsync(eval, wait, 1000, 250);
        if (frames == null || cancel?.Invoke() == true) return Outcome.Unknown;
        if (frames == false) return Outcome.NotDrawn;
        bool pressed = await PressAsync(eval, toggle);
        if (!pressed && (!verify || IsShutDown)) return Outcome.Failed;
        if (verify)
        {
            bool? stopped = await ViewStopsFramesAsync(eval, wait, 2500, 500, 250);
            if (!pressed && stopped != true) return Outcome.Failed;
            if (stopped == null) return Outcome.Unverified;
            if (stopped == false) return Outcome.StillShown;
        }
        await eval(MarkHidden);
        return Outcome.Hidden;
    }
}
