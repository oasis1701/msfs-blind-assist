using System.Text;

namespace MSFSBlindAssist.Aircraft.A350;

/// <summary>
/// The keypad entry the RMP window is typing (measured live 2026-10-28). The RMP
/// has a selected line: digits and CLR edit that line's entry (six characters at most; one CLR deletes one), its line
/// select key loads it as standby, and another line's key only selects that line, emptying its entry, and loads nothing:
/// the manual's select the radio, type, press to load. Its screen shows neither the selection nor the entry. So a new
/// entry first empties the selected line's entry (<see cref="ClearPresses"/> CLR presses; on an empty one CLR does
/// nothing) and presses its own line's key: on the selected line that loads the now empty entry, which does nothing; on
/// another it selects it. The window speaks the entry, as the screen cannot. Pure: the window presses the keys.
/// </summary>
public sealed class A350RmpEntry
{
    /// <summary>CLR presses that empty any line's entry: the RMP keeps six characters (12 digits typed kept 123456).</summary>
    public const int ClearPresses = 8;

    private readonly StringBuilder _typed = new();

    /// <summary>What this entry has typed, "" when nothing.</summary>
    public string Typed => _typed.ToString();

    /// <summary>The line the entry is typed on (the RMP's selected line), 0 before the first character.</summary>
    public int Line { get; private set; }

    /// <summary>The entry as spoken after a deletion ("Entry 12", "Entry empty").</summary>
    public string Spoken => _typed.Length == 0 ? "Entry empty" : "Entry " + Typed;

    /// <summary>The keys that start a new entry on <paramref name="line"/>: the selected line's entry emptied (<see cref="ClearPresses"/>
    /// CLR presses), then the line's own key.</summary>
    public static IReadOnlyList<string> FreshKeys(int line) =>
        Enumerable.Repeat("CLR", ClearPresses).Append(A350Rmp.LineSelectKey(line)).ToList();

    /// <summary>A tune outside the window emptied the RMP's entry with its own CLR presses: what this entry typed is forgotten,
    /// pressing nothing (deferred 14).</summary>
    public void Forget()
    {
        _typed.Clear();
        Line = 0;
        LeftOnRmp = false;
    }

    /// <summary>Whether part of an entry may still stand on the RMP, unknown how much: a key of it was not taken [A350-68]. Until its CLR
    /// presses have gone, nothing loads, swaps or leaves the page on top of it.</summary>
    public bool LeftOnRmp { get; private set; }

    /// <summary>A key was not taken: the entry is over here, and what the RMP took of it stands there.</summary>
    public void Break()
    {
        Forget();
        LeftOnRmp = true;
    }

    /// <summary>The keys that type <paramref name="c"/> for <paramref name="line"/>: a new entry selects its line first;
    /// none when the character has no key. A point is kept in the entry as typed and presses nothing (<see cref="A350Rmp.KeyFor"/>).</summary>
    public IReadOnlyList<string> Type(char c, int line)
    {
        string? key = A350Rmp.KeyFor(c);
        if (key == null && c != '.')
            return Array.Empty<string>();
        var keys = new List<string>();
        if (_typed.Length == 0)
        {
            keys.AddRange(FreshKeys(line));
            Line = line;
            LeftOnRmp = false;
        }
        if (key != null) keys.Add(key);
        _typed.Append(c);
        return keys;
    }

    /// <summary>The CLR presses that delete what of this entry stands on the RMP: its digits, not its point.</summary>
    private IEnumerable<string> Clears => A350Rmp.KeysFor(Typed).Select(_ => "CLR");

    /// <summary>The keys that move what is typed to <paramref name="line"/>: deleted on the line it is on, that line
    /// selected (another line's key: it empties that entry), typed again. None with nothing typed or on its own line.</summary>
    public IReadOnlyList<string> MoveTo(int line)
    {
        if (_typed.Length == 0 || line == Line)
            return Array.Empty<string>();
        var keys = Clears.Append(A350Rmp.LineSelectKey(line)).Concat(A350Rmp.KeysFor(Typed)).ToList();
        Line = line;
        return keys;
    }

    /// <summary>The key that loads the entry on <paramref name="line"/> as its standby (its line select key); the entry
    /// is over: taken, or refused and left to the next entry's clearing. With nothing typed and part of a broken entry on the RMP, that is
    /// cleared first, so the key loads nothing.</summary>
    public IReadOnlyList<string> Load(int line)
    {
        if (_typed.Length == 0 && LeftOnRmp)
        {
            LeftOnRmp = false;
            return FreshKeys(line);
        }
        _typed.Clear();
        return new[] { A350Rmp.LineSelectKey(line) };
    }

    /// <summary>The key that deletes the last character typed (CLR), or null when nothing is typed or it was the point, which stands on no
    /// RMP.</summary>
    public string? DeleteLast()
    {
        if (_typed.Length == 0)
            return null;
        bool digit = _typed[^1] != '.';
        _typed.Length--;
        return digit ? "CLR" : null;
    }

    /// <summary>The CLR presses that delete everything typed, or what a broken entry left on the RMP; the entry is then empty.</summary>
    public IReadOnlyList<string> Abandon()
    {
        var keys = (LeftOnRmp ? Enumerable.Repeat("CLR", ClearPresses) : Clears).ToArray();
        LeftOnRmp = false;
        _typed.Clear();
        return keys;
    }

    /// <summary>What a line select key's read-back says: the line as it is, after, when <paramref name="typed"/> left it
    /// as it was (the RMP refused it, or it was the standby already), that the standby is unchanged.</summary>
    public static string LoadReadBack(string typed, string? before, string after) =>
        typed.Length > 0 && before == after ? $"{typed}: standby unchanged. {after}" : after;
}
