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
        DidNotGo = "The G1000 did not go to that line", NoChange = "no change", NotConnected = "Not connected to simulator.",
        PageDidNotOpen = "The page did not open";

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

    /// <summary>The cursor move Space began, while it runs. The first key pressed meanwhile waits for it instead of being refused.</summary>
    private Task? _moving;
    private bool _waiting;

    private Task Exclusive(Func<Task> work)
    {
        if (_moving is { } moving && !_waiting) return Running = AfterTheMove(moving);
        if (Busy) { Say(StillBusy); return Task.CompletedTask; }
        _weatherAsked++;
        return Running = Guarded();

        async Task AfterTheMove(Task move)
        {
            _waiting = true;
            await move;
            _waiting = false;
            if (!_disposed) await Exclusive(work);
        }

        async Task Guarded()
        {
            _running = true;
            _sent = _scratchpad.Text;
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
                if (!action.KeepsText) EntryTaken();
                string page = _screen!.Page;
                await AfterAsync(line, action.Verb == "focus");
                // Enter on a waypoint opens its Information page, a page of its own and no window over the plan.
                if (line.Kind == G1000Kind.Leg && _screen is { Over: false, Page.Length: > 0 } opened && opened.Page != page)
                    _cameFrom = (page, line, opened.Page);
                break;
            case G1000Do.Pick:
                await PickAsync(line!, action.Text);
                break;
            case G1000Do.TypeWaypoint:
                await TypeAsync(line!, action.Text);
                break;
            case G1000Do.OpenThenType:
                await OpenThenTypeAsync(line!, action.Text);
                break;
            case G1000Do.Accept:
                await AcceptAsync();
                break;
            case G1000Do.Back:
                // "gone": the window has closed by itself since it was read.
                string why = await ActAsync(0, "back", _screen!.View);
                if (why == "gone") await FailedAsync(G1000Keys.NothingToGoBackFrom);
                else if (await WentAsync(why)) await AfterAsync(null, closing: true);
                break;
            default:
                await RadioAsync(action, line!);
                break;
        }
    }

    // ------------------------------------------------------------------ selecting a waypoint

    /// <summary>How often the weather box is read after Space, and how many times: about three seconds.</summary>
    private const int WeatherPaceMs = 300, WeatherReads = 10;
    /// <summary>Counts every press, so a METAR that comes after the next one is not read into it.</summary>
    private int _weatherAsked;

    /// <summary>Space: the G1000's own cursor goes to the waypoint and presses nothing, and its weather is read once.</summary>
    private void SelectWaypoint(G1000Line line)
    {
        int? asked = null;   // the press this was, once the cursor is there
        var move = Exclusive(async () =>
        {
            try
            {
                if (!await WentAsync(await ActAsync(line.Id, "focus"))) return;
                var now = await ReadAsync();
                if (_disposed) return;
                if (now != null) Show(now);
                Say((G1000Screen.NameOf(line) ?? line.Text) + ", highlighted");   // not Enter's "selected"
                asked = _weatherAsked;
            }
            finally { _moving = null; }
        });
        if (!move.IsCompleted && !_waiting) _moving = move;
        WeatherRead = ReadWeatherAsync();

        // After the move and outside it, so the next key is never refused for the sake of a METAR still on its way.
        async Task ReadWeatherAsync()
        {
            try
            {
                await move;
                if (asked is { } press) await SayWeatherAsync(line, press);
            }
            catch (Exception ex) { Log.Warn("G1000", "weather: " + ex); }
        }
    }

    /// <summary>The weather read running, or the last one.</summary>
    internal Task WeatherRead { get; private set; } = Task.CompletedTask;

    /// <summary>Says the selected airport's METAR when it is there, once; queued, never over the line's name.</summary>
    private async Task SayWeatherAsync(G1000Line line, int asked)
    {
        string name = G1000Screen.NameOf(line) ?? line.Text, airport = "";
        bool answered = false;
        for (int i = 0; i < WeatherReads && asked == _weatherAsked; i++)
        {
            string raw = await Invoke("window.__MSFSBA_DA40G1000 && window.__MSFSBA_DA40G1000.weather()");
            if (_disposed || asked != _weatherAsked) return;
            if (raw.Length > 0)
            {
                answered = true;
                using var doc = JsonDocument.Parse(raw);
                if (!doc.RootElement.GetProperty("box").GetBoolean()) return;   // the PFD's flight plan has none
                airport = doc.RootElement.GetProperty("airport").GetString() ?? "";
                if (airport.Length == 0) { _announcer.Announce("No weather for " + name); return; }
                if (doc.RootElement.GetProperty("metar").GetString() is { Length: > 0 } metar) { _announcer.Announce(metar); return; }
            }
            await Wait(WeatherPaceMs);
            if (_disposed) return;
        }
        if (asked == _weatherAsked) _announcer.Announce(answered ? "No weather report for " + airport : NoAnswer);
    }

    // ------------------------------------------------------------------ entries

    /// <summary>The altimeter, the transponder and the radios, through the aircraft, which confirms its own sets aloud.</summary>
    private async Task RadioAsync(G1000Action action, G1000Line line)
    {
        // "COM 2 standby 124.850"
        string[] words = line.Text.Split(' ');
        bool com = words[0] == "COM";
        int radio = words.Length > 1 && words[1] == "2" ? 2 : 1;

        if (action.Do == G1000Do.MoveTuningBox)
        {
            string name = words[0] + " " + words[1];
            if (line.State != "tuning")
            {
                if (!await WentAsync(await ActAsync(0, "key", com ? "COM_Push" : "NAV_Push"))) return;
                var (moved, there) = await ReadUntilAsync(s => Same(s, line)?.State == "tuning");
                if (_disposed) return;
                if (moved != null) Show(moved);
                if (!there) { Say(moved == null ? NoAnswer : NoChange); return; }
            }
            // A failed radio takes no tuning, and the pilot has just chosen it: a sighted one sees its red X now (DA40A-7).
            bool failed = _screen!.Extra.Any(l => l.Text.StartsWith(name + " ", StringComparison.Ordinal) && l.Text.EndsWith(", failed", StringComparison.Ordinal));
            Say(name + (failed ? " tuning, failed" : " tuning"));
            return;
        }

        string error = "", code = "";
        double value = 0;
        bool valid = action.Do switch
        {
            G1000Do.SetRadio => G1000Entry.TryFrequency(action.Text, com, out value, out error),
            G1000Do.SetBaro => G1000Entry.TryBaro(action.Text, out value, out error),
            G1000Do.SetXpdr => G1000Entry.TrySquawk(action.Text, out code, out error),
            _ => true
        };
        if (!valid) { Say(error); return; }
        if (_owner == null) { Say(G1000Keys.Unavailable); return; }
        if (!Connected()) { Say(NotConnected); return; }

        switch (action.Do)
        {
            case G1000Do.SetRadio: _owner.SetStandby(com, radio, value, _sim, _announcer); break;
            case G1000Do.SwapRadio: _owner.SwapRadio(com, radio, _sim, _announcer); break;
            case G1000Do.SetBaro: _owner.SetMainAltimeter(value, _sim, _announcer); break;
            case G1000Do.SetXpdr: _owner.SetTransponder(code, _sim, _announcer); break;
        }
        if (!action.KeepsText) EntryTaken();

        var (now, _) = await ReadUntilAsync(s => Same(s, line) is { } after && after.Text != line.Text);
        if (_disposed) return;
        if (now != null) Show(now);
        // The code as the display shows it, taken or not (see IG1000DisplayOwner.SetTransponder).
        if (action.Do == G1000Do.SetXpdr) Say(now == null ? NoAnswer : Same(now, line)?.Text ?? NoChange);
    }

    private async Task AcceptAsync()
    {
        if (_screen!.Startup)
        {
            // The start-up screen takes ENT over SimConnect alone (DA40G-1).
            if (!Connected()) { Say(NotConnected); return; }
            Calculate($"1 (>H:AS1000_{_side}_ENT_Push)");
        }
        else if (!await WentAsync(await ActAsync(0, "accept", _screen.View))) return;
        await AfterAsync(null);
    }

    /// <summary>How long the aeroplane's own waypoint search takes to settle (DA40G-8): read sooner, it still names the last one.</summary>
    private const int SearchMs = 900;

    /// <summary>Types a waypoint into its box and says the facility the G1000 found, then goes to the Accept line: nothing enters
    /// the plan until the pilot has heard it. One it does not know leaves them on the box with their text.</summary>
    /// <param name="opened">What to say of the window this press opened for the entry, "" when the box was there already.</param>
    private async Task TypeAsync(G1000Line box, string ident, string opened = "")
    {
        if (!await WentAsync(await ActAsync(box.Id, "type", ident), ident, opened)) return;
        await Wait(SearchMs);
        if (_disposed) return;
        string found = await Invoke("window.__MSFSBA_DA40G1000 && window.__MSFSBA_DA40G1000.typedResult()");
        var now = await ReadAsync();
        if (_disposed) return;
        if (found.Length == 0 || now == null) { await FailedAsync(NoAnswer, opened); return; }
        if (found.EndsWith(", no match", StringComparison.Ordinal) || found == "nothing entered" || found.StartsWith("error", StringComparison.Ordinal))
        {
            await FailedAsync(found.StartsWith("error", StringComparison.Ordinal) ? ident + " was not taken" : found, opened);
            return;
        }
        EntryTaken();
        Say(found);   // before the selection moves, so the reader's "Accept, button" comes after it
        Show(now, speak: false, select: AcceptRow(now));
    }

    private static int? AcceptRow(G1000Screen s)
    {
        for (int i = s.Lines.Count - 1; i >= 0; i--) if (s.Lines[i].Kind == G1000Kind.Accept) return i;
        return null;
    }

    /// <summary>A waypoint typed on a leg or a blank row, or a runway on a runway's line: the G1000 opens the window for it, which
    /// the pilot sees only once the entry is in it.</summary>
    private async Task OpenThenTypeAsync(G1000Line line, string typed)
    {
        var before = _screen!;
        if (!await WentAsync(await ActAsync(line.Id, "open"), typed)) return;
        var (window, open) = await ReadUntilAsync(s => s.Over && s.View != before.View);
        if (_disposed) return;
        if (!open) { await FailedAsync(window == null ? NoAnswer : "The entry window did not open"); return; }

        if (window!.View == "SetRunway" && window.Lines.FirstOrDefault(l => l.Kind == G1000Kind.Combo && !l.Dim) is { } runway)
            await PickAsync(runway, typed, window);
        else if (window.Lines.FirstOrDefault(l => l.Kind == G1000Kind.Edit && !l.Dim) is { } box)
            await TypeAsync(box, typed, OpenSaid(window));
        else
            await FailedAsync("Nothing to type into here", OpenSaid(window));
    }

    /// <summary>Picks the choice of that name. The list is opened, read and closed again without being shown, so the pilot never
    /// leaves their line.</summary>
    /// <param name="opened">The window this press opened for it, which then waits on its Accept line.</param>
    private async Task PickAsync(G1000Line combo, string typed, G1000Screen? opened = null)
    {
        string title = opened == null ? "" : OpenSaid(opened), from = (opened ?? _screen!).View;
        if (!await WentAsync(await ActAsync(combo.Id, "open"), typed, title)) return;
        var (list, open) = await ReadUntilAsync(s => s.Over && s.View != from && s.Lines.Any(IsChoice));
        if (_disposed) return;
        if (!open) { await FailedAsync(list == null ? NoAnswer : "The list did not open", title); return; }

        if (list!.Lines.FirstOrDefault(l => IsChoice(l) && !l.Dim && Matches(l.Text, typed)) is not { } choice)
        {
            await ActAsync(0, "back", list.View);
            await FailedAsync(typed + " is not in the list", title);
            return;
        }
        if (!await WentAsync(await ActAsync(choice.Id, "ent"), typed, title)) return;
        var (now, closed) = await ReadUntilAsync(s => s.View != list.View || G1000Place.IsAnotherList(list, s));
        if (_disposed) return;
        if (!closed) { await FailedAsync(now == null ? NoAnswer : "The list did not close", title); return; }

        EntryTaken();
        string set = (Same(now!, combo) ?? now!.Lines.FirstOrDefault(l => G1000Screen.NameOf(l) == G1000Screen.NameOf(combo)))?.Text ?? choice.Text;
        if (opened != null && now!.View == opened.View)
        {
            Say(set);
            Show(now, speak: false, select: AcceptRow(now));
        }
        else if (Show(now!).Length == 0) Say(set);
    }

    private static bool IsChoice(G1000Line l) => l is { Kind: G1000Kind.Item, State: "pick" };

    /// <summary>Whether a choice has the typed name: case, spaces and a unit in brackets aside, and a runway with or without its RW.</summary>
    internal static bool Matches(string choice, string typed)
    {
        static string Plain(string s)
        {
            int bracket = s.IndexOf('(');
            return string.Concat((bracket > 0 ? s[..bracket] : s).Where(c => !char.IsWhiteSpace(c))).ToUpperInvariant();
        }
        string name = Plain(choice), wanted = Plain(typed);
        return wanted.Length > 0 && (name == wanted || name == "RW" + wanted);
    }

    /// <summary>The scratchpad as it was when the running press began.</summary>
    private string _sent = "";

    /// <summary>The entry was taken: the scratchpad is emptied, unless the pilot has begun the next one in it meanwhile.</summary>
    private void EntryTaken()
    {
        if (_scratchpad.Text == _sent) _scratchpad.Clear();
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
    /// <param name="closing">Backspace or a bezel key: a small window it closes is named from the list too, as the screen reader
    /// did not read the line the pilot was back on (DA40, 2026-12-29).</param>
    private async Task AfterAsync(G1000Line? line, bool selecting = false, bool closing = false)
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
            // The window closed. In the list, an entry accepted or a choice made is left to the screen reader.
            if (ActiveControl != _list || closing && before is { Over: true, Title.Length: > 0 }) Say(ClosedSaid(before));
            return;
        }

        if (G1000Place.IsAnotherList(before, now) && SelectedLine(_list) is { } first) { Say(G1000Screen.Shown(first)); return; }

        var after = line == null ? null : Same(now, line);
        if (after != null && selecting) Say(after.Text + ", selected");
        else if (after != null && (after.Text != line!.Text || after.State != line.State)) Say(Spoken(after));
        else if (G1000Changes.Standby(before, now) is { Said.Length: > 0 } tuned)
        {
            _owner?.MarkRadioTunedByWindow(tuned.VarKey);
            Say(tuned.Said);
        }
        else Say(G1000Changes.First(Settings(before), Settings(now)) is { Length: > 0 } other ? other
            : line?.State == "heading" ? G1000Keys.CannotClear : NoChange);   // a plain heading: Delete is its only key
    }

    private static bool Answers(G1000Screen before, G1000Screen now, G1000Line? line)
    {
        if (MustRedrawNow(before, now)) return true;
        // Not Current: the press itself puts the G1000's cursor on the line, before its effect shows.
        if (line != null && Same(now, line) is { } after && (after.Text, after.State) != (line.Text, line.State)) return true;
        return G1000Changes.First(Settings(before), Settings(now)).Length > 0 || G1000Changes.Standby(before, now).Said.Length > 0;
    }

    /// <summary>The page's own controls alone: a press on one of them changes another, never the page's text.</summary>
    private static G1000Screen Settings(G1000Screen s) => s with { Extra = Array.Empty<G1000Line>(), Lines = s.Lines.Where(l => l.Id > 0).ToList() };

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
        before.Over && before.Title.Length > 0 ? before.Title + " page closed" : SelectedLine(_list) is { } line ? G1000Screen.Shown(line) : NoChange;

    // ------------------------------------------------------------------ the bezel and the page box

    /// <summary>A bezel button or its key; on a line, the G1000's cursor goes there first. The range keys are turned in bursts, so
    /// they answer once, after the last.</summary>
    private void PressBezel(string key, G1000Line? line)
    {
        if (key.StartsWith("RANGE", StringComparison.Ordinal))
        {
            _lastArrowAt = DateTime.MinValue;   // the next arrow key reads the new range's map
            _ = BurstAsync(key == "RANGE_INC" ? "Range out" : "Range in", async () => await WentAsync(await ActAsync(0, "key", key)));
            return;
        }
        _ = Exclusive(async () =>
        {
            if (_screen == null) { Say(NoAnswer); return; }
            string why = line == null ? await ActAsync(0, "key", key) : await ActAsync(line.Id, key == "MENU_Push" ? "menu" : "directto");
            if (await WentAsync(why)) await AfterAsync(null, closing: true);
        });
    }

    /// <summary>The flight plan a waypoint's page was opened from, the waypoint, and that page; null once another page shows.</summary>
    private (string Page, G1000Line Line, string Opened)? _cameFrom;

    /// <summary>Backspace on the page a waypoint opened: back to the flight plan, on that waypoint. The G1000 has no key for it.</summary>
    private Task BackToPlanAsync(string page, G1000Line line) => Exclusive(async () =>
    {
        string answer = await Invoke(GoPageCall(page));
        if (_disposed) return;
        if (answer != "ok") { await FailedAsync(answer.Length > 0 ? PageDidNotOpen : NoAnswer); return; }
        var (now, there) = await ReadUntilAsync(s => s.Page == page && Same(s, line) != null);
        if (_disposed) return;
        if (now == null) { Say(NoAnswer); return; }
        int at = there ? now.Lines.ToList().IndexOf(Same(now, line)!) : -1;
        Show(now, select: at >= 0 ? at : null);
    });

    private Task GoToAsync(string page) => Exclusive(async () =>
    {
        if (_screen == null) { Say(NoAnswer); return; }
        string answer = await Invoke(GoPageCall(page));
        if (_disposed) return;
        if (answer == "ok")
        {
            _place.WindowReplaced();
            await AfterAsync(null);
        }
        else await FailedAsync(answer.Length > 0 ? PageDidNotOpen : NoAnswer);
    });

    private static string GoPageCall(string key) =>
        $"window.__MSFSBA_DA40G1000 && window.__MSFSBA_DA40G1000.goPage({JsonSerializer.Serialize(key)})";

    /// <summary>One press of a key that comes in bursts (a squawk typed on the softkeys, the range). Each is sent at once and in
    /// order; the display is read once, after the last, and what it changed is said, else the key's own name: never silent (DA40G-2).</summary>
    private async Task BurstAsync(string label, Func<Task<bool>> press)
    {
        if (_moving is { } moving) await moving;
        if (_disposed) return;
        if (_running) { Say(StillBusy); return; }
        if (_screen == null) { Say(NoAnswer); return; }
        _weatherAsked++;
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
            // A question blanks the softkeys: it is what has to be heard, not the row that waits behind it.
            string keys = now.Question.Length > 0 ? "" : G1000Screen.SoftkeyNews(before.Softkeys, now.Softkeys);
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

    /// <summary>A softkey can act on the line the G1000's cursor is on, so with the cursor on it goes to the selected line first, and
    /// if it does not get there the key is not pressed. With the cursor off it stays off.</summary>
    internal Task PressSoftkeyAsync(G1000Softkey key)
    {
        if (key.Dim) { Say(G1000Keys.Unavailable); return Task.CompletedTask; }
        if (!Connected()) { Say(NotConnected); return Task.CompletedTask; }
        return BurstAsync(key.Label.Length > 0 ? key.Label : "blank", async () =>
        {
            if (_screen is { Cursor: true } && SelectedLine(_list) is { Id: > 0, Dim: false } line
                && !await WentAsync(await ActAsync(line.Id, "focus"))) return false;
            if (_disposed) return false;
            Calculate(FormattableString.Invariant($"1 (>H:AS1000_{_side}_SOFTKEYS_{key.Number})"));
            if (_side == "PFD") _owner?.NotePfdSoftkeyPress();
            return true;
        });
    }
}
