namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>
/// What one display tick says, collected and spoken at the tick's end (plan 28, D11, ruling R6): an interrupt cancels the
/// screen reader's pending speech, so a line queued ahead of it in the same tick would be lost unheard. <see cref="Flush"/> says
/// the <see cref="SayNow"/> lines first, the first of them through speakNow and the others queued right behind it (final review
/// M5), then every other line queued in the order said. Pure; safe from any thread.
/// </summary>
public sealed class A350TickSpeech
{
    private readonly Action<string> _speak;
    private readonly Action<string> _speakNow;
    private readonly object _lock = new();
    private readonly List<(bool Now, string Line)> _lines = new();

    public A350TickSpeech(Action<string> speak, Action<string> speakNow)
    {
        _speak = speak;
        _speakNow = speakNow;
    }

    /// <summary>A line to queue at the tick's end.</summary>
    public void Say(string line)
    {
        lock (_lock) _lines.Add((false, line));
    }

    /// <summary>A line that should interrupt: the tick's first is spoken first, any later one is queued right behind it.</summary>
    public void SayNow(string line)
    {
        lock (_lock) _lines.Add((true, line));
    }

    /// <summary>Says what the tick collected, the interrupting line first, and empties the batch; nothing collected, nothing said.</summary>
    public void Flush()
    {
        List<(bool Now, string Line)> lines;
        lock (_lock)
        {
            if (_lines.Count == 0) return;
            lines = new List<(bool Now, string Line)>(_lines);
            _lines.Clear();
        }
        // The red lines first (final review M5): the first through speakNow, the others queued right behind it, so a red flag
        // never waits behind another display's amber and cyan lines; then the rest in the order said.
        bool first = true;
        foreach (var (_, line) in lines.Where(l => l.Now))
        {
            if (first) _speakNow(line);
            else _speak(line);
            first = false;
        }
        foreach (var (_, line) in lines.Where(l => !l.Now))
            _speak(line);
    }
}
