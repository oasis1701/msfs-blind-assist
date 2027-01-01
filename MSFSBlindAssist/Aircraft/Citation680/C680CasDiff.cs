namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// One CAS message as the agent reads it from the PFD's own CAS system (msfssdk <c>CasSystem</c>). <see cref="Key"/> is the
/// message's identity: its severity and the alert's uuid, so a message whose side changes ("A/I RATE FAIL L-R" to "... R")
/// stays the same message with new <see cref="Text"/>. <see cref="New"/>: a warning or caution not yet acknowledged
/// (flashing on the PFD). <see cref="HiddenBy"/>: null while the PFD shows it; the inhibit states hiding it while an
/// inhibit (takeoff, landing) keeps it off the list.
/// </summary>
public sealed record C680CasMessage(string Cls, string Key, string Text, bool New = false, IReadOnlyList<string>? HiddenBy = null)
{
    public bool Hidden => HiddenBy != null;
}

/// <summary>
/// One CAS read: every message, shown and hidden, and where it was read: <see cref="Source"/> "system" (the PFD's CAS
/// system, keyed by uuid), "screen" (the screen rows, keyed by text) or null (an agent that names none).
/// <see cref="Unavailable"/>: the CAS system was there but its severities could not be named; nothing was read.
/// </summary>
public sealed record C680CasSnapshot(IReadOnlyList<C680CasMessage> Messages, IReadOnlyList<string> ActiveInhibits,
    string? Source = null, bool Unavailable = false)
{
    public IReadOnlyList<C680CasMessage> Shown => Messages.Where(m => !m.Hidden).ToList();
}

/// <summary>What one read changed, in the words it is said with.</summary>
public sealed record C680CasChange(C680CasMessage Message, bool Posted);

/// <summary>
/// Turns CAS reads into what to say. Pure. A message is keyed by (severity, alert), so a message whose severity changes
/// is a clear of the old and a post of the new (the pilot hears the escalation), and one whose side changes is one line
/// with the new side. A message an inhibit hides is frozen as the pilot last heard it: nothing is said while it is
/// hidden, and what really changed under the inhibit is said once it ends ([C680-51]).
/// </summary>
public sealed class C680CasTracker
{
    // What the pilot has been told is on the CAS, by key.
    private readonly Dictionary<string, C680CasMessage> _known = new(StringComparer.Ordinal);
    // Known messages an inhibit hid, with the inhibit states that hid them.
    private readonly Dictionary<string, HashSet<string>> _frozen = new(StringComparer.Ordinal);

    // The source of the read the known messages came from: a read from the other source keys them differently.
    private string? _source;

    public void Reset() { _known.Clear(); _frozen.Clear(); _source = null; }

    /// <summary>Takes a read as the state the pilot knows, saying nothing (a baseline).</summary>
    public void Accept(C680CasSnapshot snap)
    {
        Reset();
        _source = snap.Source;
        foreach (var m in snap.Shown) _known.TryAdd(m.Key, m);
    }

    /// <summary>
    /// What a read changed. A read from another source than the known messages' (the CAS system one poll, the screen
    /// the next) keys the same messages differently (uuid or text), so it is taken as a new baseline, silently, never
    /// as every standing message cleared and posted again ([C680-14]: nothing standing is re-read as new).
    /// </summary>
    public List<C680CasChange> Step(C680CasSnapshot snap)
    {
        if (!string.Equals(snap.Source, _source, StringComparison.Ordinal))
        {
            Accept(snap);
            return new List<C680CasChange>();
        }
        var shown = new Dictionary<string, C680CasMessage>(StringComparer.Ordinal);
        foreach (var m in snap.Messages) if (!m.Hidden) shown.TryAdd(m.Key, m);
        var hidden = new Dictionary<string, C680CasMessage>(StringComparer.Ordinal);
        foreach (var m in snap.Messages) if (m.Hidden && !shown.ContainsKey(m.Key)) hidden.TryAdd(m.Key, m);
        var active = new HashSet<string>(snap.ActiveInhibits, StringComparer.Ordinal);

        var posted = new List<C680CasChange>();
        var cleared = new List<C680CasChange>();
        foreach (var (key, was) in _known.ToList())
        {
            if (shown.ContainsKey(key)) continue;
            if (hidden.TryGetValue(key, out var h))
            {
                // Hidden by an inhibit: still on the aircraft, as the pilot last heard it.
                _frozen[key] = new HashSet<string>(h.HiddenBy!, StringComparer.Ordinal);
                continue;
            }
            if (_frozen.TryGetValue(key, out var states) && states.Overlaps(active)) continue;   // went while hidden: said when the inhibit ends
            _frozen.Remove(key);
            _known.Remove(key);
            cleared.Add(new C680CasChange(was, Posted: false));
        }
        foreach (var (key, now) in shown)
        {
            _frozen.Remove(key);
            if (!_known.TryGetValue(key, out var was) || was.Text != now.Text) posted.Add(new C680CasChange(now, Posted: true));
            _known[key] = now;
        }
        posted.AddRange(cleared);
        return posted;
    }
}

public static class C680CasDiff
{
    /// <summary>
    /// The agent's row: "cls|key|state|text", state "shown", "new" (unacknowledged) or "hidden:a+b" (the inhibit states
    /// hiding it); "inhibit|name" names an active inhibit state; "source|system" or "source|screen" where the read came
    /// from; "state=unavailable" (with "why=…") a CAS system whose severities cannot be named. An older or unprefixed
    /// "warning: TEXT" row reads as a shown message keyed by its severity and text.
    /// </summary>
    public static C680CasSnapshot Parse(IEnumerable<string> rows)
    {
        var messages = new List<C680CasMessage>();
        var inhibits = new List<string>();
        string? source = null;
        bool unavailable = false;
        foreach (var row in rows)
        {
            if (row == "state=unavailable") { unavailable = true; continue; }
            if (row.StartsWith("why=", StringComparison.Ordinal)) continue;
            var p = row.Split('|', 4);
            if (p.Length == 2 && p[0] == "inhibit") { inhibits.Add(p[1]); continue; }
            if (p.Length == 2 && p[0] == "source") { source = p[1]; continue; }
            if (p.Length == 4 && IsClass(p[0]))
            {
                IReadOnlyList<string>? hiddenBy = p[2].StartsWith("hidden", StringComparison.Ordinal)
                    ? p[2].Split(':', 2) is { Length: 2 } h ? h[1].Split('+', StringSplitOptions.RemoveEmptyEntries) : Array.Empty<string>()
                    : null;
                messages.Add(new C680CasMessage(p[0], p[0] + ":" + p[1], p[3], p[2] == "new", hiddenBy));
                continue;
            }
            var (cls, text) = ParseRow(row);
            messages.Add(new C680CasMessage(cls, cls + ":" + text, text));
        }
        return unavailable ? new C680CasSnapshot(Array.Empty<C680CasMessage>(), Array.Empty<string>(), source, Unavailable: true)
                           : new C680CasSnapshot(messages, inhibits, source);
    }

    private static bool IsClass(string s) => s is "warning" or "caution" or "advisory" or "status";

    /// <summary>"warning: ENGINE FIRE L" as the screen shows it → (warning, ENGINE FIRE L); an unprefixed row is status.</summary>
    public static (string cls, string text) ParseRow(string row)
    {
        int i = row.IndexOf(": ", StringComparison.Ordinal);
        if (i > 0)
        {
            string cls = row.Substring(0, i);
            if (IsClass(cls)) return (cls, row.Substring(i + 2));
        }
        return ("status", row);
    }

    public static string Phrase(string cls, string text, bool posted)
    {
        string word = cls switch { "warning" => "Warning", "caution" => "Caution", "advisory" => "Advisory", _ => "Status" };
        return posted ? $"{word}: {text}" : $"{word} cleared: {text}";
    }

    /// <summary>The window text: one line per shown message, warnings first, then cautions, advisories and status, each
    /// in the CAS's own order; an unacknowledged warning or caution ends ", new"; "No CAS messages" when empty.</summary>
    public static List<string> Lines(IReadOnlyList<C680CasMessage> shown)
    {
        if (shown.Count == 0) return new List<string> { "No CAS messages" };
        return shown.OrderBy(x => Rank(x.Cls)).Select(x => Phrase(x.Cls, x.Text, posted: true) + (x.New ? ", new" : "")).ToList();
    }

    private static int Rank(string cls) => cls switch { "warning" => 0, "caution" => 1, "advisory" => 2, _ => 3 };

    /// <summary>What a baseline read (the first, or the first after a power loss) says: its warnings, then its
    /// cautions, each once; advisories and status messages stay silent. A caution standing at power-up
    /// (PRI STAB TRIM FAIL) was otherwise only ever heard as "cleared" (live 2026-12-10).</summary>
    public static List<C680CasMessage> BaselineAlerts(IReadOnlyList<C680CasMessage> shown)
        => shown.Where(x => Rank(x.Cls) <= Rank("caution")).DistinctBy(x => x.Key).OrderBy(x => Rank(x.Cls)).ToList();
}
