namespace MSFSBlindAssist.Aircraft.A350;

/// <summary>
/// The ND's messages said as they appear and go (plan 28, D13), from <see cref="Display.A350GroundDisplays.NdMessages"/>: "ND message:
/// HDG, red", "ND message gone: HDG", the text as the ND draws it and the display's color word. A message counts as there once two
/// reads in a row draw it in one color, and as gone once two reads in a row draw it not at all, so one torn read says nothing; a
/// message redrawn in another color is said again with its new color. The first two reads (what either draws, whether they agree or
/// not) and every read while the call-outs settle after a flight load are the silent baseline; settling rebuilds what is shown, so
/// nothing else needs forgetting after a load. Quiet on the ground (<c>onGround</c>, the owner, 2026-11-26): every change there is taken
/// silently, and a message taken on the ground goes silently whatever its age, in the air too. MODE CHANGE and RANGE CHANGE are never said.
/// No news from a flash, a power-up or the mode knob (ruling R26, the sim check of 2026-11-26): a message is said gone only once it
/// has stayed away <see cref="GoneAfterMs"/>, and one drawn again before that says nothing (the HDG flag flashes for about twelve
/// seconds after power returns); after the ND was dark (<see cref="Dark"/>) the first agreed pair of reads is a new baseline and every
/// change for <see cref="BackFromDarkQuietMs"/> after the screen came back is taken silently (it starts blank, its flags flash); a
/// change of the ND's mode knob starts a quiet window of <see cref="ModeChangeQuietMs"/> (Plan draws neither HDG nor MAP NOT AVAIL, and
/// the knob's value leads the redraw, so no read pair right after it is a baseline). A message whose absence began in a quiet window
/// goes silently when its hold runs out, whenever that is; one the pilot never heard, taken silently in the air, goes silently within
/// <see cref="UnheardGoesSilentlyMs"/> of being taken (ruling R26 as amended, the live check of 2026-11-26).
/// The time is the caller's, so the class stays pure.
/// </summary>
public sealed class A350NdMessageCallout
{
    public const string Key = "A350_ND_MESSAGES", Label = "ND messages";

    /// <summary>How long a message must stay away before it is said gone.</summary>
    public const int GoneAfterMs = 5000;

    /// <summary>How long after a dark ND came back (its first read that draws anything) every change is taken silently: the start-up's
    /// flags and their 12 s of flashing fall inside it, with margin (fix round 3; it was 10000).</summary>
    public const int BackFromDarkQuietMs = 20000;

    /// <summary>How long after the mode knob moved every change is taken silently: the knob's value leads the ND's redraw (measured
    /// live 2026-11-26: the old mode's frame drawn a second or more after the cached knob showed the new mode).</summary>
    public const int ModeChangeQuietMs = 5000;

    /// <summary>A message the pilot never heard, taken silently in the air (a baseline, a quiet window or while settling), that goes
    /// within this time of being taken goes silently; after it, it counts as standing and its going is said. One taken on the ground goes
    /// silently whatever its age (the owner removed the stand's flags, 2026-11-26).</summary>
    public const int UnheardGoesSilentlyMs = 30000;

    private readonly HashSet<string> _takenOnGround = new(StringComparer.Ordinal);      // a message taken silently on the ground

    private Dictionary<string, string>? _previous;                                     // the last read: text to color
    private readonly Dictionary<string, string> _shown = new(StringComparer.Ordinal);   // what counts as there
    private readonly Dictionary<string, long> _awaySince = new(StringComparer.Ordinal); // a message shown and not drawn: since when
    private readonly Dictionary<string, long> _unheard = new(StringComparer.Ordinal);   // a message taken silently: since when
    private readonly HashSet<string> _awayInQuiet = new(StringComparer.Ordinal);        // a message whose absence began in a quiet window
    private bool _baselined;
    private bool _rebase;          // the next agreed pair of reads is a new baseline (after a dark screen)
    private bool _wasDark;         // the ND was dark since the last read
    private long _quietUntil = long.MinValue;
    private int? _mode;            // the mode knob of the last read that knew it

    /// <summary>The ND is dark and unread: what was known is kept, nothing is said, and the screen that comes back is a new baseline.</summary>
    public void Dark()
    {
        _previous = null;
        _rebase = true;
        _wasDark = true;
    }

    /// <summary>A powered ND drew no text at all (ruling R26, third amendment: it starts up blank for about 45 s, live 2026-11-26).
    /// Unread, as a dark screen is; two such reads in a row are <see cref="Dark"/>, so the moment back is the first read that draws
    /// anything. One alone (a torn read) is only skipped: it starts no quiet window.</summary>
    public void Blank()
    {
        if (++_blankReads >= 2)
            Dark();
    }

    private int _blankReads;   // reads in a row that drew no text

    /// <summary>One read of the ND's messages, top down, at <paramref name="atMs"/> on the caller's clock, with the ND's mode knob
    /// (<paramref name="mode"/>, null while unread) and whether the aircraft is on the ground (<paramref name="onGround"/>: every change
    /// then taken silently): what to say, each line with whether its message is red.</summary>
    public IReadOnlyList<(string Said, bool Red)> Observe(IReadOnlyList<(string Text, string Colour)> messages, bool settling, long atMs,
        int? mode = null, bool onGround = false)
    {
        _blankReads = 0;
        var now = new Dictionary<string, string>(StringComparer.Ordinal);
        var order = new List<string>();
        foreach (var (text, colour) in messages)
            if (text is not ("MODE CHANGE" or "RANGE CHANGE") && now.TryAdd(text, colour))
                order.Add(text);
        if (mode is int knob)
        {
            // A new mode starts a quiet window (ruling R26 as amended): the first pair in the new mode is still the old frame, so it
            // cannot be the baseline; what stands at the window's end is.
            if (_mode is int last && last != knob)
                _quietUntil = Math.Max(_quietUntil, atMs + ModeChangeQuietMs);
            _mode = knob;
        }
        var previous = _previous;
        _previous = now;
        if (previous == null)
        {
            if (_wasDark)
            {
                _quietUntil = Math.Max(_quietUntil, atMs + BackFromDarkQuietMs);
                _wasDark = false;
            }
            return Array.Empty<(string, bool)>();
        }

        // The first two reads are the baseline whether they agree or not (deferred 23: a text alternating from the start would
        // otherwise hold it back for good): what either draws is taken silently, in the later read's color. So is the first pair
        // after a dark screen, in place of what was shown before. None of it was heard.
        if (!_baselined || _rebase)
        {
            _shown.Clear();
            _awaySince.Clear();
            _unheard.Clear();
            _awayInQuiet.Clear();
            _takenOnGround.Clear();
            foreach (var (text, colour) in previous.Concat(now))
            {
                _shown[text] = colour;
                _unheard[text] = atMs;
                if (onGround) _takenOnGround.Add(text);
            }
            _baselined = true;
            _rebase = false;
            return Array.Empty<(string, bool)>();
        }

        // On the ground every change is taken silently (the owner, 2026-11-26: "Yes, quiet on ground"), as in a quiet window: what
        // stands at liftoff is a silent baseline, and a message whose absence began on the ground goes silently.
        bool quiet = settling || onGround || atMs < _quietUntil;
        var said = new List<(string Said, bool Red)>();
        foreach (var text in order)
        {
            string colour = now[text];
            if (!previous.TryGetValue(text, out var before) || before != colour) continue;   // not yet agreed
            if (_shown.TryGetValue(text, out var shown) && shown == colour) continue;
            _shown[text] = colour;
            _awaySince.Remove(text);
            _awayInQuiet.Remove(text);
            if (quiet)
            {
                _unheard[text] = atMs;
                if (onGround) _takenOnGround.Add(text);
                else _takenOnGround.Remove(text);
            }
            else
            {
                _unheard.Remove(text);
                _takenOnGround.Remove(text);
                said.Add(($"ND message: {text}, {colour}", colour == "red"));
            }
        }
        foreach (var text in _shown.Keys.ToList())
        {
            if (now.ContainsKey(text))
            {
                _awaySince.Remove(text);   // drawn again: whatever it was away for says nothing
                _awayInQuiet.Remove(text);
                continue;
            }
            if (!_awaySince.TryGetValue(text, out long since))
            {
                _awaySince[text] = since = atMs;
                if (quiet) _awayInQuiet.Add(text);   // its absence began in a quiet window
            }
            if (previous.ContainsKey(text)) continue;                  // not yet agreed gone
            // Not away long enough: held inside a quiet window too, so a flag whose flash runs past the window's end is no news when
            // it comes back (review fix round 1); settling alone rebuilds what is shown at once.
            if (!settling && atMs - since < GoneAfterMs) continue;
            // Gone silently when its absence began in a quiet window, when it was taken on the ground (never heard, whatever its age),
            // or when the pilot never heard it and it went within UnheardGoesSilentlyMs of being taken (ruling R26 as amended).
            bool silent = quiet || _awayInQuiet.Contains(text) || _takenOnGround.Contains(text)
                || (_unheard.TryGetValue(text, out long taken) && since - taken < UnheardGoesSilentlyMs);
            _shown.Remove(text);
            _awaySince.Remove(text);
            _awayInQuiet.Remove(text);
            _unheard.Remove(text);
            _takenOnGround.Remove(text);
            if (!silent) said.Add(($"ND message gone: {text}", false));
        }
        return said;
    }
}
