using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>The KCCU's keys: the L:var each side's key presses (one write of 1, which the aircraft resets, but for the
/// <see cref="HeldKeys"/>), and which keys type a text.</summary>
public static class A350Kccu
{
    /// <summary>The page and function keys besides letters and digits (from the aircraft's own names).</summary>
    public static readonly IReadOnlyList<string> FunctionKeys = new[]
    {
        "INIT", "FPLAN", "PERF", "FUEL", "DIR", "DIR_TO", "DEST", "SEC", "RADNAV", "SURV", "ATC", "DATA", "MAILBOX",
        "PROG", "REF", "AIRPORT", "CL_MENU", "MENU", "NOTEPAD", "OIS", "ND", "MFD", "ESC", "CLR", "BACKSPACE", "ENTER",
        "UP", "DOWN", "LEFT", "RIGHT", "SCROLL_UP", "SCROLL_DOWN",
    };

    /// <summary>The page and function keys the cockpit's KCCU has: the aircraft's own behavior file
    /// (A350_Interior.behavior.xml, 1.2.8) names each as INI_MCDU1_&lt;key&gt;. It names one more, KBD, which nothing here presses.
    /// A window's keys and buttons press only these [A350-28].</summary>
    public static readonly IReadOnlySet<string> CockpitKeys = new HashSet<string>(StringComparer.Ordinal)
    {
        "INIT", "FPLAN", "PERF", "DIR_TO", "DEST", "SEC", "RADNAV", "SURV", "ATC", "MAILBOX", "CL_MENU", "NOTEPAD", "OIS",
        "ND", "MFD", "ESC", "CLR", "BACKSPACE", "ENTER", "UP", "DOWN", "LEFT", "RIGHT", "SCROLL_UP", "SCROLL_DOWN",
    };

    /// <summary>Keys the aircraft still takes that the A350's cockpit does not have (the cockpit's own behavior file names every KCCU
    /// key, and none of these; read live in cruise 2026-11-27 on 1.2.8). PROG, DATA and MENU show pages that are not the A350's:
    /// PROG one with no body; DATA and MENU untitled pages of grey prompts from another aircraft's MCDU.
    /// FUEL and REF open pages of the A350's that a pilot opens from the menus (ACTIVE's FUEL&amp;LOAD, DATA's STATUS), AIRPORT the
    /// F-PLN, and DIR the page of the cockpit's DIR_TO key. No window's key or button presses one [A350-28]; the "Go to MFD
    /// page" list keeps FUEL and REF as its shortcut to those two pages (<see cref="A350MfdPages.All"/>).</summary>
    public static readonly IReadOnlySet<string> LeftoverKeys = new HashSet<string>(StringComparer.Ordinal)
    {
        "PROG", "DATA", "MENU", "FUEL", "REF", "AIRPORT", "DIR",
    };

    public static string LVar(int side, string key) => $"INI_MCDU{side + 1}_{key}";

    /// <summary>The keys the aircraft does not reset after a press, so each press is held and let go [A350-3]: the cursor keys
    /// (ND, MFD, MAILBOX) and CLR (live 2026-11-16: after CLR cleared an FMS message INI_MCDU1_CLR stayed 1 while every other key
    /// was back at 0, and each further 1 cleared nothing until a 0 went before it).</summary>
    public static readonly IReadOnlySet<string> HeldKeys = new HashSet<string>(StringComparer.Ordinal) { "CLR", "ND", "MFD", "MAILBOX" };

    /// <summary>The keys that type <paramref name="text"/>, or null when a character has no key.</summary>
    public static IReadOnlyList<string>? KeysFor(string text)
    {
        var keys = new List<string>();
        foreach (char ch in text.ToUpperInvariant())
        {
            // The minus is PLUS then MINUS: MINUS alone types nothing, the KCCU's minus turning a sign PLUS has begun (plan 09, live
            // 2026-11-03, PERF APPR's OAT: "-7" so, "8" from MINUS MINUS 8).
            if (ch == '-')
            {
                keys.Add("PLUS");
                keys.Add("MINUS");
                continue;
            }
            string? key = ch switch
            {
                >= 'A' and <= 'Z' or >= '0' and <= '9' => ch.ToString(),
                // The point is DECIMAL: the aircraft's DOT key types nothing (live, the MFD's ZFW field).
                '/' => "SLASH", '.' => "DECIMAL", ' ' => "SPACE", '+' => "PLUS",
                _ => null,
            };
            if (key == null) return null;
            keys.Add(key);
        }
        return keys;
    }
}

/// <summary>What acting on an MFD line came to. MouseOff: the side's MFD mouse was off and stayed off after the KCCU's ESC, or could
/// not be read, so nothing was clicked or typed [A350-18]. NotShown: the display is on no screen (or its unit is not on, or it could
/// not be read, or it moved while the click was made); Dark: its screen is off. Unreachable: the unit views could not be found or did
/// not take the click. HeldElsewhere: another window has the KCCU (<see cref="A350KccuTurn"/>), nothing was pressed. Changed: the
/// display no longer shows what was to be pressed (the mailbox's message), nothing was clicked. Each refusal's words are the input's
/// <c>LastRefusal</c> (the ND's <c>Said</c>).</summary>
public enum MfdAction { Done, Busy, Unreachable, NoKey, MouseOff, NotShown, Dark, HeldElsewhere, Changed }

/// <summary>
/// Operates the MFD: clicks through the Coherent debugger's mouse route into the view of the display unit that shows the side's MFD
/// (<see cref="A350DisplayClicker"/>: the screen's reading says which unit and where, the views are found by guid order), and presses
/// KCCU keys. The MFD takes mouse input only while the side's KCCU cursor is on it, so a click first presses that side's MFD key
/// [A350-4]. Never writes the sim's memory [A350-1].
/// </summary>
public sealed class A350MfdInput
{
    /// <summary>The MFD key's hold [A350-3], the wait before the click once it is let go, the wait after a click before
    /// typing (ClickJs sends the release and the click 120 ms after it returns), and the wait after each typed key.</summary>
    private const int MfdKeyHoldMs = 180, AfterCursorMs = 50, ClickLandsMs = 250, KeyMs = 150;

    /// <summary>The wait after the guard's ESC before the side's mouse switch is read again: the key is taken on the aircraft's next
    /// update, and the switch is read afresh.</summary>
    private const int EscLandsMs = 300;

    /// <summary>What a window says when a press was not taken (<see cref="MfdAction.MouseOff"/>): Alt+X is the windows' KCCU ESC.</summary>
    public const string MouseOffSaid = "The MFD did not take the press: a field is still in edit mode. Press Alt+X, then try again.";

    /// <summary>What a window says when the side's MFD mouse switch could not be read (<see cref="MfdAction.MouseOff"/>): a text
    /// typed after a dropped click would land in a box that kept the focus, so nothing was pressed.</summary>
    public const string MouseUnreadSaid = "The MFD's mouse could not be read: nothing was pressed. Try again.";

    private readonly Action<string> _send;
    private readonly Func<int, CancellationToken, Task> _delay;
    private readonly A350DisplayClicker? _clicker;
    private readonly Func<int, float, float, CancellationToken, Task<bool>>? _ownClick;
    private readonly Func<int, CancellationToken, Task<bool?>>? _mouseOn;
    private readonly A350KccuUser _user;
    private readonly Func<int, string, CancellationToken, Task<bool?>>? _taken;

    /// <summary>What a window says when the aircraft stopped taking a text's keys half way.</summary>
    public const string KeysNotTakenSaid = "The aircraft is not taking the KCCU's keys: the entry was not finished. Press Alt+X, then try again.";

    /// <param name="send">Runs one calculator string, never coalesced with an identical one before it (the definition's
    /// Send): a repeated key is the same text, which the MobiFlight channel would otherwise drop [VAR-4].</param>
    /// <param name="read">A fresh reading of a screen (the display service's), null when none could be made.</param>
    /// <param name="mouseOn">Whether a side's MFD takes the mouse, read afresh (<see cref="A350DisplayService.MfdMouseOnAsync"/>).</param>
    public A350MfdInput(Action<string> send, Func<A350Screen, Task<A350ScreenReading?>> read, Func<int, CancellationToken, Task<bool?>> mouseOn)
        : this(send, Task.Delay, read, (view, x, y) => A350UnitClick.SendAsync(view, x, y), A350UnitViews.FindLiveAsync, mouseOn) { }

    /// <summary>The input on its parts (tests replace them, and the waits).</summary>
    /// <param name="click">Clicks a point of a unit view: "ok", "moved", or anything else when it did not reach the view.</param>
    /// <param name="views">The six unit views, or null.</param>
    /// <param name="mouseOn">Whether a side's MFD takes the mouse: false while a text box of the side has the focus, null when it
    /// cannot be told (then nothing is clicked).</param>
    /// <param name="turn">The turn at the KCCU, shared with the ND's and the mailbox's inputs [A350-54]; null for an input alone.</param>
    /// <param name="taken">Whether the aircraft has taken a side's key (it is back at 0), read afresh; null when it cannot be told. Without
    /// it a text's keys go at a fixed pace.</param>
    internal A350MfdInput(Action<string> send, Func<int, CancellationToken, Task> delay, Func<A350Screen, Task<A350ScreenReading?>> read,
        Func<A350UnitView, float, float, Task<string>> click, Func<CancellationToken, Task<IReadOnlyDictionary<A350Unit, A350UnitView>?>> views,
        Func<int, CancellationToken, Task<bool?>>? mouseOn, A350KccuTurn? turn = null,
        Func<int, string, CancellationToken, Task<bool?>>? taken = null)
    {
        _taken = taken;
        _user = new A350KccuUser(turn, "MFD");
        _send = send;
        _delay = delay;
        _clicker = new A350DisplayClicker("MFD", read, click, views);
        _mouseOn = mouseOn;
    }

    /// <summary>An input whose click is given a side's own MFD point as it is, with no screen read (tests of the keys and the guard;
    /// the ND's and the mailbox's inputs, which use only its keys).</summary>
    /// <param name="click">Clicks a side's MFD point; false when it cannot be reached.</param>
    /// <param name="mouseOn">The side's MFD mouse switch; without it a click goes unguarded.</param>
    internal A350MfdInput(Action<string> send, Func<int, CancellationToken, Task> delay,
        Func<int, float, float, CancellationToken, Task<bool>> click, Func<int, CancellationToken, Task<bool?>>? mouseOn = null,
        A350KccuTurn? turn = null, Func<int, string, CancellationToken, Task<bool?>>? taken = null)
    {
        _taken = taken;
        _user = new A350KccuUser(turn, "MFD");
        _send = send;
        _delay = delay;
        _ownClick = click;
        _mouseOn = mouseOn;
    }

    /// <summary>The words the last refused action left for the window to say (the reading's own words for a display on no screen),
    /// null after one that went through.</summary>
    public string? LastRefusal { get; private set; }

    /// <summary>Presses a side's KCCU key once: one write of 1 for a key the aircraft resets itself, and a 1 held about 180 ms
    /// then let go for one it does not (<see cref="A350Kccu.HeldKeys"/>), in the background, the 1 at once. To move the cursor
    /// before a click, await <see cref="MoveCursorAsync"/>.</summary>
    public void Press(int side, string key)
    {
        Log.Debug("A350Display", $"KCCU {side + 1}: {key}");
        SendKey(side, key);
        if (A350Kccu.HeldKeys.Contains(key))
            _ = ReleaseAsync(side, key);
    }

    private async Task ReleaseAsync(int side, string key)
    {
        try { await _delay(MfdKeyHoldMs, CancellationToken.None).ConfigureAwait(false); }
        finally { _send($"0 (>L:{A350Kccu.LVar(side, key)})"); }
    }

    private void SendKey(int side, string key) => _send($"1 (>L:{A350Kccu.LVar(side, key)})");

    /// <summary>Whether a line's action is running: a key pressed meanwhile would land among its keys.</summary>
    public bool Busy => _user.Acting;

    /// <summary>What to say in place of a press while another window has the KCCU [A350-54], null while none has.</summary>
    public string? HeldElsewhere => _user.HeldElsewhere;

    /// <summary>Keeps the KCCU for a run of several presses, until disposed (<see cref="A350KccuUser.Hold"/>); null while it cannot be had.</summary>
    public IDisposable? Hold() => _user.Hold();

    /// <summary>Acts on a line: clicks it and, given a text, types it on the KCCU and presses ENTER. A text with a
    /// character no key types is refused before anything is clicked; a second action while one runs is Busy and sends
    /// nothing, so two Enters never interleave their keys (review 2026-10-29: "VVCCBBII"); so is one while another window has the
    /// KCCU (HeldElsewhere).</summary>
    public async Task<MfdAction> ActAsync(int side, float x, float y, string? typed, CancellationToken ct = default)
    {
        IReadOnlyList<string>? keys = null;
        if (!string.IsNullOrEmpty(typed) && (keys = A350Kccu.KeysFor(typed)) == null && !_user.Acting)
        {
            LastRefusal = null;
            Log.Debug("A350Display", $"MFD {side + 1}: a text no key types, {typed}");
            return MfdAction.NoKey;
        }
        return await ClickAndPressAsync(side, x, y, keys, typed, ct).ConfigureAwait(false);
    }

    /// <summary>Clicks a line and presses <paramref name="keys"/> and <paramref name="last"/>, <paramref name="said"/> naming them in the log.</summary>
    private async Task<MfdAction> ClickAndPressAsync(int side, float x, float y, IReadOnlyList<string>? keys, string? said, CancellationToken ct,
        string last = "ENTER")
    {
        if (_user.Begin() is { } busy) return busy == MfdAction.Busy ? busy : Refuse(busy, HeldElsewhere);
        try
        {
            LastRefusal = null;
            var step = await ClickStepAsync(side, x, y, ct).ConfigureAwait(false);
            if (step != MfdAction.Done)
            {
                // Nothing clicked, so nothing typed: it would land in the box that kept the focus, or nowhere.
                Log.Debug("A350Display", FormattableString.Invariant($"MFD {side + 1}: click {x:0},{y:0} not made: {step}"));
                return step;
            }
            if (keys != null)
            {
                if (!await PressAllAsync(side, keys, ct).ConfigureAwait(false)) return Refuse(MfdAction.Unreachable, KeysNotTakenSaid);
                SendKey(side, last);
            }
            Log.Debug("A350Display", FormattableString.Invariant($"MFD {side + 1}: click {x:0},{y:0}") + (keys != null ? ", typed " + said : ""));
            return MfdAction.Done;
        }
        finally { _user.End(); }
    }

    /// <summary>Clears a field (plan 25, the A380 window's Delete) as a pilot does on the MFD: clicks it, which selects all of its entry,
    /// and presses BACKSPACE, which empties it there and then; ESC lets go of the box [A350-18]. A name, a course, a radial and a radius go,
    /// and a hand-tuned VOR goes back to the FMS's own (live 2026-12-25). The word CLR, typed until then, cleared them too, but where a box
    /// takes a name it was one: FIX INFO's REF IDENT went to DATA/WAYPOINT for a new waypoint CLR. The KCCU's CLR key only empties an entry
    /// being typed. Busy while another action runs, sending nothing, and nothing pressed when the MFD cannot be reached.</summary>
    public Task<MfdAction> ClearAsync(int side, float x, float y, CancellationToken ct = default) =>
        ClickAndPressAsync(side, x, y, new[] { "BACKSPACE" }, "a backspace", ct, last: "ESC");

    /// <summary>Empties the notepad's box, which takes the word CLR for a note (live 2026-12-25): a BACKSPACE for each of its
    /// <paramref name="length"/> characters, then ENTER.</summary>
    public Task<MfdAction> ClearNoteAsync(int side, float x, float y, int length, CancellationToken ct = default) =>
        ClickAndPressAsync(side, x, y, Enumerable.Repeat("BACKSPACE", Math.Max(1, length)).ToList(), $"{length} backspaces", ct);

    /// <summary>Moves a side's KCCU cursor to its ND, MFD or the ATC mailbox ([A350-4]: each takes the mouse only with the cursor on it).
    /// The cursor keys are ones the aircraft does not reset: held about 180 ms, then let go [A350-3], so the next press
    /// has its rising edge.</summary>
    public async Task MoveCursorAsync(int side, string screen, CancellationToken ct = default)
    {
        if (screen is not ("ND" or "MFD" or "MAILBOX"))
            throw new ArgumentException("The KCCU cursor keys are ND, MFD and MAILBOX.", nameof(screen));
        string key = A350Kccu.LVar(side, screen);
        _send($"1 (>L:{key})");
        await _delay(MfdKeyHoldMs, ct).ConfigureAwait(false);
        _send($"0 (>L:{key})");
        await _delay(AfterCursorMs, ct).ConfigureAwait(false);
    }

    private Task CursorToMfdAsync(int side, CancellationToken ct) => MoveCursorAsync(side, "MFD", ct);

    /// <summary>Clicks a point on a side's MFD once its cursor is there, and returns once the click has landed; false when it was not
    /// made (<see cref="LastRefusal"/> says why).</summary>
    public async Task<bool> ClickAsync(int side, float x, float y, CancellationToken ct = default)
    {
        LastRefusal = null;
        return await ClickStepAsync(side, x, y, ct).ConfigureAwait(false) == MfdAction.Done;
    }

    /// <summary>The click's steps: the side's MFD read (dark, on no screen or its unit not on: nothing is pressed, not even the cursor
    /// key), the cursor to the MFD, the side's mouse made sure of, the click where a fresh reading shows the MFD, the wait for it to
    /// land. A refusal leaves its words in <see cref="LastRefusal"/>.</summary>
    private async Task<MfdAction> ClickStepAsync(int side, float x, float y, CancellationToken ct)
    {
        A350ScreenReading? planned = null;
        if (_clicker != null)
        {
            planned = await _clicker.ReadAsync(side == 0 ? A350Screen.CaptainMfd : A350Screen.FirstOfficerMfd).ConfigureAwait(false);
            if (_clicker.Refusal(planned) is { } no) return Refuse(no.Action, no.Said);
        }
        await CursorToMfdAsync(side, ct).ConfigureAwait(false);
        if (await MouseTakenAsync(side, ct).ConfigureAwait(false) is { } off) return Refuse(MfdAction.MouseOff, off);
        if (_clicker != null)
        {
            var (action, said) = await _clicker.ClickAsync(planned!, x, y, ct).ConfigureAwait(false);
            if (action != MfdAction.Done) return Refuse(action, said);
        }
        else if (!await _ownClick!(side, x, y, ct).ConfigureAwait(false))
            return Refuse(MfdAction.Unreachable, A350DisplayClicker.UnreachableSaid);
        // The click sends the release and the click 120 ms after it returns: a key typed before then reaches the field
        // focused before (review 2026-10-29).
        await _delay(ClickLandsMs, ct).ConfigureAwait(false);
        return MfdAction.Done;
    }

    private MfdAction Refuse(MfdAction action, string? said)
    {
        LastRefusal = said;
        return action;
    }

    /// <summary>The guard before a click [A350-18]: the aircraft drops every MFD click of a side while one of its text boxes has the
    /// focus (an entry it did not take, a box left in edit mode), and a text typed after a dropped click lands in that box. With the
    /// side's switch read off, the KCCU's ESC, the aircraft's own way to let a box go, is pressed first, and the switch read again.
    /// Null when the click may go; else the words said: the switch still off, or not read (plan v2-03 Task 5: a switch that cannot
    /// be read holds the click too, with no ESC, which would close an open list). With no switch given the click goes unguarded.</summary>
    private async Task<string?> MouseTakenAsync(int side, CancellationToken ct)
    {
        if (_mouseOn == null) return null;
        switch (await _mouseOn(side, ct).ConfigureAwait(false))
        {
            case true: return null;
            case null:
                Log.Warn("A350Display", $"MFD {side + 1}: its mouse switch could not be read: nothing clicked");
                return MouseUnreadSaid;
        }
        Log.Info("A350Display", $"MFD {side + 1}: its mouse was off (a text box in focus): ESC first");
        SendKey(side, "ESC");
        await _delay(EscLandsMs, ct).ConfigureAwait(false);
        switch (await _mouseOn(side, ct).ConfigureAwait(false))
        {
            case true: return null;
            case null:
                Log.Warn("A350Display", $"MFD {side + 1}: its mouse switch could not be read after ESC: nothing clicked");
                return MouseUnreadSaid;
        }
        Log.Warn("A350Display", $"MFD {side + 1}: its mouse is still off after ESC: nothing clicked");
        return MouseOffSaid;
    }

    /// <summary>Types a text on a side's KCCU, key by key; false when a character has no key, or the aircraft stopped taking them.</summary>
    public async Task<bool> TypeAsync(int side, string text, CancellationToken ct = default) =>
        A350Kccu.KeysFor(text) is { } keys && await PressAllAsync(side, keys, ct).ConfigureAwait(false);

    /// <summary>Presses keys of the side's KCCU, each once the aircraft has taken the one before; false when it stopped taking them.</summary>
    public Task<bool> PressInTurnAsync(int side, IReadOnlyList<string> keys, CancellationToken ct = default) => PressAllAsync(side, keys, ct);

    /// <summary>The wait before a key is asked for, and how often it is asked (each ask takes a frame or two): some four seconds.</summary>
    private const int KeyAskMs = 40, KeyAsks = 25;

    /// <summary>Presses keys one after the other, each once the aircraft has taken the one before [A350-67]: keys that come in one update
    /// of its are taken in its own order, ENTER before the letters. CLR is held and let go. False when it stops taking them.</summary>
    private async Task<bool> PressAllAsync(int side, IReadOnlyList<string> keys, CancellationToken ct)
    {
        var ask = _taken;
        bool answered = false;   // once it was, an ask with no answer is a simulator standing still, not one that cannot be asked
        foreach (var key in keys)
        {
            SendKey(side, key);
            if (A350Kccu.HeldKeys.Contains(key))   // it stays at 1 until let go [A350-3]: nothing to ask, the 0 is our own
            {
                await ReleaseAsync(side, key).ConfigureAwait(false);
                await _delay(KeyMs, ct).ConfigureAwait(false);
                continue;
            }
            if (ask != null)
            {
                bool? taken = false;
                for (int n = 0, unanswered = 0; n < KeyAsks && taken == false; n++)
                {
                    await _delay(KeyAskMs, ct).ConfigureAwait(false);
                    taken = await ask(side, key, ct).ConfigureAwait(false);
                    if (taken != null) answered = true;
                    else if (answered && ++unanswered < A350Rmp.UnansweredAsks) taken = false;
                }
                if (taken == null && answered) taken = false;
                if (taken == true) continue;
                if (taken == false)
                {
                    Log.Warn("A350Display", $"KCCU {side + 1}: {key} was not taken");
                    return false;
                }
                ask = null;   // it cannot be told: the rest at the fixed pace
            }
            await _delay(KeyMs, ct).ConfigureAwait(false);
        }
        return true;
    }
}
