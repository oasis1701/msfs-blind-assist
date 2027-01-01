namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// The settle behind the C680's spoken readings that move while they are set (a frequency, a squawk, a
/// selected value, a course, a baro, a trim, the reverser doors) and behind the gear line ([C680-45]).
/// Pure and clocked by the caller, so the suite drives it.
///
/// Each key holds the text the pilot last heard and, while it differs, the text waiting to be said and
/// when it last changed. A text is said once it has held <see cref="SettleMs"/>: the values arrive with
/// the 1 Hz batch, so the settle must outlast one delivery or a knob sweep speaks every step on its way
/// (the DA40's radios, CowsDA40Definition.RadioAnnounce.cs). The first text of a key is a silent
/// baseline: a connect never reads every radio at the pilot. A text back at what was last said drops
/// what was waiting (a knob turned away and back says nothing).
/// </summary>
public sealed class C680Settle
{
    /// <summary>Just over the batch's one-second delivery period.</summary>
    public const int SettleMs = 1100;

    private readonly Dictionary<string, string> _spoken = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (string text, long since)> _pending = new(StringComparer.Ordinal);
    private readonly List<string> _order = new();

    /// <summary>Whether anything waits to be said (the caller's timer runs while it does).</summary>
    public bool HasPending => _pending.Count > 0;

    /// <summary>The text last said (or the baseline) for a key, or null before its first reading.</summary>
    public string? Spoken(string key) => _spoken.TryGetValue(key, out var s) ? s : null;

    /// <summary>Whether a key has a changed text waiting: it will be said once it holds.</summary>
    public bool IsPending(string key) => _pending.ContainsKey(key);

    /// <summary>
    /// A reading of <paramref name="key"/> at <paramref name="nowMs"/>. <paramref name="restart"/> restarts the
    /// settle even when the text is the one already waiting (the gear: its legs still moving under one line).
    /// <paramref name="immediate"/> says a changed text at once instead of waiting (the gear's "in transit"):
    /// the text to speak now is returned; otherwise null.
    /// </summary>
    public string? Stage(string key, string text, long nowMs, bool restart = false, bool immediate = false)
    {
        if (!_spoken.TryGetValue(key, out var spoken))
        {
            _spoken[key] = text;   // the baseline
            return null;
        }
        if (text == spoken)
        {
            _pending.Remove(key);
            _order.Remove(key);
            return null;
        }
        if (immediate)
        {
            _spoken[key] = text;
            _pending.Remove(key);
            _order.Remove(key);
            return text;
        }
        if (!_pending.TryGetValue(key, out var waiting) || waiting.text != text || restart)
            _pending[key] = (text, nowMs);
        if (!_order.Contains(key)) _order.Add(key);
        return null;
    }

    /// <summary>The keys whose text has held <see cref="SettleMs"/>, in the order they first moved; each is then the text last said.</summary>
    public IReadOnlyList<(string key, string text)> Flush(long nowMs)
    {
        var due = new List<(string, string)>();
        foreach (var key in _order.ToList())
        {
            var (text, since) = _pending[key];
            if (nowMs - since < SettleMs) continue;
            due.Add((key, text));
            _spoken[key] = text;
            _pending.Remove(key);
            _order.Remove(key);
        }
        return due;
    }

    /// <summary>
    /// A reading taken as what was last said, unspoken, and anything waiting for the key dropped: the re-baseline after a
    /// flight load or a reconnect, which keeps every baseline and brings it up to date.
    /// </summary>
    public void Adopt(string key, string text)
    {
        _spoken[key] = text;
        _pending.Remove(key);
        _order.Remove(key);
    }

    /// <summary>Drops what waits to be said and keeps every baseline (a flight load or a reconnect).</summary>
    public void CancelPending()
    {
        _pending.Clear();
        _order.Clear();
    }

    /// <summary>Forgets everything: the next reading of each key is a baseline again (an aircraft switch).</summary>
    public void Reset()
    {
        _spoken.Clear();
        CancelPending();
    }
}

/// <summary>
/// Presses whose confirmation is a settled row's change ([C680-25], [C680-45]). A press waits on its row until a
/// delivery moves the row's spoken words (the settle will say them: nothing more), or until <see cref="NoDeliveryMs"/>
/// passes without one: then "&lt;name&gt; pressed" (a standby baro click of 0.3125 hPa under a whole-hPa display, a
/// course sync onto the same course, a knob at its stop). A delivery with unchanged words decides nothing: it may be
/// older than the press. The courses come from the 1 Hz switch mirror, read by the 1 Hz batch, so the first delivery
/// after a press can still carry the old course; deciding on it said "pressed" and then the new course, every press
/// twice (live, 2026-12-06 18:12, feature/c680 b89b9d9). A burst of presses on one row waits as one. Pure and clocked
/// by the caller.
/// </summary>
public sealed class C680PressAwait
{
    /// <summary>
    /// The mirror's run (1 Hz), the batch's read of it (1 Hz) and a margin: a value the press moved has been delivered
    /// by then, even through the mirror (measured live: the course line staged within about 1.1 s to 2.2 s of the press).
    /// </summary>
    public const int NoDeliveryMs = 3000;

    private readonly Dictionary<string, (string said, long token, double? before)> _waiting = new(StringComparer.Ordinal);
    private long _next;

    /// <summary>A press waiting on <paramref name="row"/>, saying <paramref name="said"/> if the row's words do not move. Returns its token for <see cref="Expire"/>.</summary>
    public long Await(string row, string said) => Await(row, said, null);

    /// <summary>
    /// A press waiting on a STATE row (the autothrottle state after AT, a starter after STARTER): it is confirmed by a
    /// delivery whose value differs from <paramref name="before"/>, the row's value at the press
    /// (<see cref="Delivered(string, double)"/>), and says <paramref name="said"/> at its deadline if none does: AT
    /// pressed with the engines off, which the aircraft refuses (live check 2026-12-14). Returns its token for <see cref="Expire"/>.
    /// </summary>
    public long Await(string row, string said, double? before)
    {
        long token = ++_next;
        _waiting[row] = (said, token, before);
        return token;
    }

    /// <summary>
    /// A state row's value was delivered: a press waiting on it with a value at the press is confirmed once the value
    /// differs (the row speaks the change). A settled row's press (no value at the press) is left to <see cref="Delivered(string, bool)"/>.
    /// </summary>
    public void Delivered(string row, double value)
    {
        if (_waiting.TryGetValue(row, out var w) && w.before is { } b && Math.Abs(value - b) > 0.001) _waiting.Remove(row);
    }

    /// <summary>
    /// The row was delivered: when its words moved (<paramref name="willSpeak"/>: the settle will say them) the press is
    /// confirmed and waits no more. Unchanged words leave it waiting for its deadline.
    /// </summary>
    public void Delivered(string row, bool willSpeak)
    {
        if (willSpeak) _waiting.Remove(row);
    }

    /// <summary>The deadline of the press <paramref name="token"/>: its "pressed" line if no delivery moved the row's words (and no later press replaced it), else null.</summary>
    public string? Expire(string row, long token)
    {
        if (!_waiting.TryGetValue(row, out var w) || w.token != token) return null;
        _waiting.Remove(row);
        return w.said;
    }

    public void Reset() => _waiting.Clear();
}

/// <summary>
/// The C680's landing gear as the cockpit shows it: the MFD engine strip's GEAR gauge (SovereignMfdPlugins.js,
/// package 1.0.7), one box per leg drawn from <c>gear_position_0/1/2</c> (GEAR CENTER / LEFT / RIGHT POSITION,
/// 0 to 1, three decimals): "DN" at exactly 1, "UP" at exactly 0, an empty transit box between. The model has
/// no gear lights; the lever and the vendor's lock L:vars are not what the pilot sees ([C680-46]).
/// </summary>
public static class C680GearIndication
{
    public enum Leg { Up, Down, Transit }

    /// <summary>What the gauge draws for a leg at <paramref name="percent"/> (0 to 100), at its three-decimal precision.</summary>
    public static Leg State(double percent)
        => percent >= 99.95 ? Leg.Down : percent <= 0.05 ? Leg.Up : Leg.Transit;

    public const string InTransit = "Gear in transit", Down = "Gear down", Up = "Gear up";

    /// <summary>
    /// One line for the three legs as the gauge shows them: "Gear down" or "Gear up" when all three agree at an
    /// end, "Gear in transit" when all three are between, else per leg ("Gear: nose down, left in transit, right down").
    /// </summary>
    public static string Compose(double nose, double left, double right)
    {
        var s = new[] { State(nose), State(left), State(right) };
        if (s.All(l => l == Leg.Down)) return Down;
        if (s.All(l => l == Leg.Up)) return Up;
        if (s.All(l => l == Leg.Transit)) return InTransit;
        return $"Gear: nose {Word(s[0])}, left {Word(s[1])}, right {Word(s[2])}";
    }

    private static string Word(Leg l) => l switch { Leg.Down => "down", Leg.Up => "up", _ => "in transit" };

    /// <summary>
    /// A leg moved (a reading arrives only when one does). Leaving "Gear down" or "Gear up" says "Gear in transit"
    /// at once, returned; the line the legs show is then staged with a restart, so it is said only once they have
    /// all held still for the settle: a cycle says "in transit" once and the end state once, and a leg that stops
    /// short is said per leg. The first reading is the baseline.
    /// </summary>
    public static string? Feed(C680Settle settle, string key, double nose, double left, double right, long nowMs)
    {
        string line = Compose(nose, left, right);
        string? now = null;
        if (settle.Spoken(key) is Down or Up && line is not (Down or Up))
            now = settle.Stage(key, InTransit, nowMs, immediate: true);
        string? staged = settle.Stage(key, line, nowMs, restart: true);
        return now ?? staged;
    }
}
