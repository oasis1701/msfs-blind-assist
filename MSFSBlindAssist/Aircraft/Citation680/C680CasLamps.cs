namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>What the CAS does about a light's message right now ([C680-47]).</summary>
public enum C680CasView
{
    /// <summary>The CAS cannot say it: unread, its call-outs off (Ctrl+E), or that message's class muted in Ctrl+M.</summary>
    CannotSpeak,
    /// <summary>The CAS shows the light's message and says it: the CAS line is the one voice.</summary>
    Shows,
    /// <summary>The CAS reads and speaks, but does not show the light's message (yet: its debounce and the 1 Hz poll).</summary>
    DoesNotShow,
    /// <summary>The CAS monitor runs but has not read the list yet (the displays still powering up): a light waits as for
    /// <see cref="DoesNotShow"/>, so the bus tie's close-and-open at battery on is one line (live 2026-12-09).</summary>
    NotYetRead,
}

/// <summary>What a light says: its lit word, its out word, or that it came on and went out inside its wait.</summary>
public enum C680LampSay { Lit, Out, Flashed }

/// <summary>
/// The lights the CAS has a message for, said once between them ([C680-47]). The definition speaks these lights
/// itself, never through MainForm's generic path: that path's baseline is seeded only by the updates it sees, so
/// after a cycle the CAS voiced (the definition consumed both changes) the next "Lit" was the generic baseline and
/// was dropped, while the "Out" after it spoke (live check 2026-12-06, 21b). Here each light keeps its own last
/// state, starting Out.
///
/// A light that comes on while the CAS reads but does not show its message waits <see cref="WaitMs"/> for it: the
/// plugin posts a message only after its debounce (1 to 2 s for the paired ones) and BA reads the list once a
/// second. If the message comes, the CAS line is the voice; if not, the light speaks (the APU fire-detect self-test
/// at APU knob On lights APU FIRE about 2.5 s with no CAS message, live check 21d). A light out before its wait
/// ends without the message says one line, "flashed": "Lit" and "Out" in the same instant were a pair with no time
/// between them (BUS TIE at battery on, APU FIRE at APU knob Off, live checks 2026-12-06). The voice that said Lit
/// says Out. Pure and clocked by the caller.
/// </summary>
public sealed class C680CasLampVoice
{
    /// <summary>The longest debounce of a paired message (2 s, BUS TIE CLOSED), one CAS poll (1 s) and a margin.</summary>
    public const int WaitMs = 3500;

    private readonly Dictionary<string, bool> _lit = new(StringComparer.Ordinal);
    private readonly HashSet<string> _saidLit = new(StringComparer.Ordinal);
    private readonly Dictionary<string, long> _waiting = new(StringComparer.Ordinal);

    /// <summary>Whether a light waits for its CAS message (the caller ticks while one does).</summary>
    public bool HasWaiting => _waiting.Count > 0;

    /// <summary>
    /// A delivered state of <paramref name="key"/>: what to say now, in order, each true for Lit. Lit speaks at once
    /// when the CAS cannot say it, waits when the CAS does not show it yet, and is left to the CAS when it shows it.
    /// Out speaks when the light itself said Lit, or the CAS cannot say the clear.
    /// </summary>
    public IReadOnlyList<C680LampSay> Deliver(string key, bool lit, C680CasView view, long nowMs)
    {
        bool was = _lit.TryGetValue(key, out var w) && w;
        _lit[key] = lit;
        if (lit == was) return Array.Empty<C680LampSay>();
        if (lit)
        {
            switch (view)
            {
                case C680CasView.CannotSpeak: _saidLit.Add(key); return new[] { C680LampSay.Lit };
                case C680CasView.DoesNotShow:
                case C680CasView.NotYetRead: _waiting[key] = nowMs; return Array.Empty<C680LampSay>();
                default: return Array.Empty<C680LampSay>();
            }
        }
        if (_waiting.Remove(key))
            return view == C680CasView.Shows ? Array.Empty<C680LampSay>() : new[] { C680LampSay.Flashed };   // lit and out inside its wait
        bool said = _saidLit.Remove(key);
        return said || view == C680CasView.CannotSpeak ? new[] { C680LampSay.Out } : Array.Empty<C680LampSay>();
    }

    /// <summary>The waiting lights at <paramref name="nowMs"/>: each whose message came is left to the CAS; each the CAS cannot say now, or whose wait ran out, says Lit.</summary>
    public IReadOnlyList<string> Tick(long nowMs, Func<string, C680CasView> view)
    {
        var lit = new List<string>();
        foreach (var (key, since) in _waiting.ToList())
        {
            var v = view(key);
            if (v == C680CasView.Shows) { _waiting.Remove(key); continue; }
            if (v is C680CasView.DoesNotShow or C680CasView.NotYetRead && nowMs - since < WaitMs) continue;
            _waiting.Remove(key);
            _saidLit.Add(key);
            lit.Add(key);
        }
        return lit;
    }

    /// <summary>
    /// Whether a CAS line's text is <paramref name="message"/> for <paramref name="suffix"/>: the plugin joins the
    /// suffixes posted together ("ENGINE FIRE L-R"), so the side is one of them. A message without suffixes matches
    /// its text exactly ("APU FIRE" is not "APU FIRE DETECT FAIL"). Pure.
    /// </summary>
    public static bool Matches(string casText, string message, string? suffix)
    {
        string text = casText.Trim();
        if (suffix == null) return string.Equals(text, message, StringComparison.OrdinalIgnoreCase);
        if (!text.StartsWith(message + " ", StringComparison.OrdinalIgnoreCase)) return false;
        return text[(message.Length + 1)..].Split('-').Any(s => string.Equals(s.Trim(), suffix, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Drops the lights waiting for their CAS message and keeps each light's last state (a flight load or a reconnect).</summary>
    public void CancelWaiting() => _waiting.Clear();

    public void Reset()
    {
        _lit.Clear();
        _saidLit.Clear();
        _waiting.Clear();
    }
}
