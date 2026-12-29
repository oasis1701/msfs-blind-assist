using System.Text.Json;
using MSFSBlindAssist.Aircraft.G1000.Window;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.Forms.G1000;

/// <summary>
/// Running what <see cref="G1000Keys"/> decided. One press at a time: while one runs, the next is refused aloud and never sent to
/// whatever the first one opened. After a press the display is read until it answers, and the window says once what the line now
/// shows; a window that opened says its own title or question instead, and one that closed puts the pilot back on their line, which
/// the screen reader reads.
/// </summary>
public sealed partial class G1000Window
{
    internal const string StillBusy = "The G1000 is still busy; press it again", NoAnswer = "The display did not answer",
        DidNotGo = "The G1000 did not go to that line", NoChange = "no change", NotConnected = "Not connected to simulator.";

    /// <summary>How often the display is read after a press, for how long, and how long after the last softkey of a burst.</summary>
    private const int AnswerPaceMs = 150, AnswerWithinMs = 1200, BurstSettleMs = 300;

    private bool _running;
    /// <summary>The display before the first press of a burst of softkeys, whose one answer is still to come; null between bursts.</summary>
    private G1000Screen? _burstBefore;
    private int _burst;
    private readonly SemaphoreSlim _burstTurn = new(1, 1);

    /// <summary>The press running, or the last one.</summary>
    internal Task Running { get; private set; } = Task.CompletedTask;

    private bool Busy => _running || _burstBefore != null;

    private void Say(string text) => _announcer.AnnounceImmediate(text);

    private Task Exclusive(Func<Task> work)
    {
        if (Busy) { Say(StillBusy); return Task.CompletedTask; }
        return Running = Guarded();

        async Task Guarded()
        {
            _running = true;
            try { await work(); }
            catch (Exception ex)
            {
                Log.Warn("G1000", "press: " + ex);
                if (!_disposed) Say(NoAnswer);
            }
            finally { _running = false; }
        }
    }

    internal Task RunAsync(G1000Action action, G1000Line? line)
    {
        if (action.Do == G1000Do.ClearScratchpad) { ClearScratchpad(); return Task.CompletedTask; }
        return Exclusive(() => DoAsync(action, line));
    }

    private async Task DoAsync(G1000Action action, G1000Line? line)
    {
        switch (action.Do)
        {
            case G1000Do.Say:
                Say(action.Text);
                break;
            case G1000Do.Act:
                if (await WentAsync(await ActAsync(line!.Id, action.Verb, action.Text), action.Text) is false) return;
                if (!action.KeepsText) _scratchpad.Clear();
                await AfterAsync(line, action.Verb == "focus");
                break;
        }
    }

    private void ClearScratchpad()
    {
        _scratchpad.Clear();
        Say("Scratchpad cleared");
    }

    /// <summary>One action on one line, all of it inside the page (A.winAct). "" when it was done, else why not.</summary>
    private async Task<string> ActAsync(int id, string verb, string text = "")
    {
        string raw = await Invoke(FormattableString.Invariant(
            $"window.__MSFSBA_DA40G1000 && window.__MSFSBA_DA40G1000.winAct({id}, {JsonSerializer.Serialize(verb)}, {JsonSerializer.Serialize(text)})"));
        try
        {
            using var doc = JsonDocument.Parse(raw);
            if (doc.RootElement.GetProperty("ok").GetBoolean()) return "";
            string why = doc.RootElement.GetProperty("why").GetString() ?? "error";
            if (why == "error") Log.Warn("G1000", $"winAct {verb}: {raw}");
            return why;
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException) { return "noanswer"; }
    }

    /// <summary>True when the action was done. When it was not, the display is read again, the scratchpad keeps its text and the
    /// reason is said; <paramref name="opened"/> names a window this same press had opened, where the pilot now is.</summary>
    private async Task<bool> WentAsync(string why, string typed = "", string opened = "")
    {
        if (_disposed) return false;
        if (why.Length == 0) return true;
        await FailedAsync(why switch
        {
            "gone" or "missed" => DidNotGo,
            "dimmed" => G1000Keys.Unavailable,
            "badtext" => typed.Length > 0 ? typed + " does not fit this line" : G1000Keys.CannotClear,
            _ => NoAnswer,
        }, opened);
        return false;
    }

    private async Task FailedAsync(string said, string opened = "")
    {
        var now = await ReadAsync();
        if (_disposed) return;
        string news = now == null ? "" : Show(now, speak: false);
        if (news.Length == 0) news = opened;
        Say(news.Length > 0 ? $"{said}. {news}" : said);
    }

    /// <summary>Reads until <paramref name="answered"/>, for at most <see cref="AnswerWithinMs"/>. The last read, null when the display
    /// gave none.</summary>
    private async Task<(G1000Screen? Now, bool Answered)> ReadUntilAsync(Func<G1000Screen, bool> answered)
    {
        G1000Screen? last = null;
        int silent = 0;
        for (int waited = 0; waited < AnswerWithinMs && silent < 2; waited += AnswerPaceMs)
        {
            await Wait(AnswerPaceMs);
            if (_disposed) return (null, false);
            if (await ReadAsync() is not { } now) { silent++; continue; }
            last = now;
            if (answered(now)) return (now, true);
        }
        return (last, false);
    }

    /// <summary>What the press came to: shown, and said once.</summary>
    private async Task AfterAsync(G1000Line? line, bool selecting = false)
    {
        var before = _screen!;
        var (now, _) = await ReadUntilAsync(s => selecting ? Same(s, line!) is not { Current: false } : Answers(before, s, line));
        if (_disposed) return;
        if (now == null) { Say(NoAnswer); return; }

        // "Go to Next Checklist?" swaps the checklist on the same page: the pilot goes to its name, not to the middle of its items.
        int checklist = before.View == now.View ? ChecklistRow(now) : -1;
        bool swapped = checklist >= 0 && ChecklistRow(before) is var was and >= 0 && before.Lines[was].Text != now.Lines[checklist].Text
            && line?.Id != now.Lines[checklist].Id;
        if (Show(now, select: swapped ? checklist : null).Length > 0) return;
        if (swapped) { Say(now.Lines[checklist].Text); return; }
        if (Moved(before, now))
        {
            // The window closed. The screen reader reads the line the list went back to, if the pilot is in the list.
            if (ActiveControl != _list) Say(ClosedSaid(before));
            return;
        }

        var after = line == null ? null : Same(now, line);
        if (after != null && selecting) Say(after.Text + ", selected");
        else if (after != null && (after.Text != line!.Text || after.State != line.State)) Say(Spoken(after));
        else Say(G1000Changes.First(Settings(before), Settings(now)) is { Length: > 0 } other ? other : NoChange);
    }

    private static bool Answers(G1000Screen before, G1000Screen now, G1000Line? line)
    {
        if (MustRedrawNow(before, now)) return true;
        if (line != null && Same(now, line) is { } after && (after.Text, after.State, after.Current) != (line.Text, line.State, line.Current)) return true;
        return G1000Changes.First(Settings(before), Settings(now)).Length > 0;
    }

    /// <summary>The lines a press can change: the G1000's settings, never its text, its flight plan or its lists, which move by themselves in flight.</summary>
    private static G1000Screen Settings(G1000Screen s) =>
        s with { Extra = Array.Empty<G1000Line>(), Lines = s.Lines.Where(l => l.Id > 0 && l.Kind is not (G1000Kind.Leg or G1000Kind.Item)).ToList() };

    private static G1000Line? Same(G1000Screen now, G1000Line line) => line.Id > 0
        ? now.Lines.FirstOrDefault(l => l.Id == line.Id)
        : now.Lines.Concat(now.Extra).FirstOrDefault(l => l.Id == 0 && l.Kind == line.Kind && G1000Screen.NameOf(l) == G1000Screen.NameOf(line));

    private static string Spoken(G1000Line line) => line.Kind == G1000Kind.Check && line.State.Length > 0 ? line.Text + ", " + line.State : line.Text;

    private static int ChecklistRow(G1000Screen s)
    {
        for (int i = 0; i < s.Lines.Count; i++)
            if (s.Lines[i].Kind == G1000Kind.Combo && s.Lines[i].Text.StartsWith("Checklist: ", StringComparison.Ordinal)) return i;
        return -1;
    }

    private string ClosedSaid(G1000Screen before) =>
        before.Over && before.Title.Length > 0 ? before.Title + " closed" : SelectedLine(_list) is { } line ? G1000Screen.Shown(line) : NoChange;

    // ------------------------------------------------------------------ the bezel and the page box

    /// <summary>A bezel button or its key; on a line, the G1000's cursor goes there first. The range keys are turned in bursts, so
    /// they answer once, after the last.</summary>
    private void PressBezel(string key, G1000Line? line)
    {
        if (key.StartsWith("RANGE", StringComparison.Ordinal))
        {
            _ = BurstAsync(key == "RANGE_INC" ? "Range out" : "Range in", async () => await WentAsync(await ActAsync(0, "key", key)));
            return;
        }
        _ = Exclusive(async () =>
        {
            if (_screen == null) { Say(NoAnswer); return; }
            string why = line == null ? await ActAsync(0, "key", key) : await ActAsync(line.Id, key == "MENU_Push" ? "menu" : "directto");
            if (await WentAsync(why)) await AfterAsync(null);
        });
    }

    private Task GoToAsync(string page) => Exclusive(async () =>
    {
        if (_screen == null) { Say(NoAnswer); return; }
        string answer = await Invoke($"window.__MSFSBA_DA40G1000 && window.__MSFSBA_DA40G1000.goPage({JsonSerializer.Serialize(page)})");
        if (_disposed) return;
        if (answer.StartsWith("ok|", StringComparison.Ordinal)) await AfterAsync(null);
        else await FailedAsync(answer.Length > 0 ? "The page did not open" : NoAnswer);
    });

    /// <summary>One press of a key that comes in bursts (a squawk typed on the softkeys, the range). Each is sent at once and in
    /// order; the display is read once, after the last, and what it changed is said, else the key's own name: never silent (DA40G-2).</summary>
    private async Task BurstAsync(string label, Func<Task<bool>> press)
    {
        if (_running) { Say(StillBusy); return; }
        if (_screen == null) { Say(NoAnswer); return; }
        _burstBefore ??= _screen;
        int mine = ++_burst;
        try
        {
            await _burstTurn.WaitAsync();
            bool sent;
            try { sent = await press(); }
            finally { _burstTurn.Release(); }
            if (_disposed) return;
            if (!sent) { if (mine == _burst) _burstBefore = null; return; }

            await Wait(BurstSettleMs);
            if (_disposed || mine != _burst) return;
            var before = _burstBefore ?? _screen;
            var now = await ReadAsync();
            if (_disposed || mine != _burst) return;
            _burstBefore = null;
            if (now == null) { Say(NoAnswer); return; }

            string news = Show(now, speak: false);
            string changed = news.Length > 0 ? "" : G1000Changes.First(before, now);
            string keys = before.Softkeys.SequenceEqual(now.Softkeys) ? "" : "Softkeys now: " + SoftkeyNames(now);
            if (news.Length == 0 && changed.Length == 0 && Moved(before, now)) changed = ClosedSaid(before);
            string said = string.Join(". ", new[] { news, changed, keys }.Where(s => s.Length > 0));
            Say(said.Length > 0 ? said : label);
        }
        catch (Exception ex)
        {
            Log.Warn("G1000", "softkey: " + ex);
            _burstBefore = null;
            if (!_disposed) Say(NoAnswer);
        }
    }

    /// <summary>The softkeys in words, between semicolons, as a label can hold a comma.</summary>
    private static string SoftkeyNames(G1000Screen s)
    {
        var names = s.Softkeys.Where(k => k.Label.Length > 0).Select(k => k.Label + (k.Dim ? ", dimmed" : "")).ToList();
        return names.Count > 0 ? string.Join("; ", names) : "all blank";
    }

    internal Task PressSoftkeyAsync(G1000Softkey key) => Task.CompletedTask;
}
