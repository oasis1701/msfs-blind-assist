namespace MSFSBlindAssist.Aircraft.A350;

/// <summary>
/// Pressing an RMP's keys (manual p. 74-75, live 2026-10-28): a page key, the frequency typed on the keypad (the
/// leading 1 and the point optional: 2 1 9 is 121.900), the line select key loads it as standby, the activation key
/// swaps it in. Each key is one Set of 1 on its input event (AIRLINER_RMP_&lt;key&gt;_&lt;rmp&gt;); RMP 1 is the captain's,
/// 2 the first officer's, 3 aft. Pure: the window sends the strings.
/// </summary>
public static class A350Rmp
{
    /// <summary>The page keys, in the panel's order.</summary>
    public static readonly IReadOnlyList<string> Pages = new[] { "VHF", "HF", "TEL", "SQWK", "MENU", "NAV" };

    /// <summary>The keypad key a typed character presses, or null.</summary>
    public static string? KeyFor(char c) => c switch
    {
        >= '0' and <= '9' => c.ToString(),
        '.' => "PERIOD",
        _ => null,
    };

    public static string LineSelectKey(int line) => "LSK" + line;

    public static string ActivationKey(int line) => "ADK" + line;

    /// <summary>The calculator string that presses <paramref name="key"/> on RMP <paramref name="rmp"/>: its own input event, always.
    /// The NAV page's STBY RAD NAV (the manual's and iniBuilds' own guide's key for the backup LS and VOR pages) has none on 1.2.8, and
    /// nothing in the cockpit writes the variable behind it (INI_CPT_, INI_FO_ and INI_OVHD_RADIO_MODE): MSFSBA wrote it until the
    /// owner dropped that on 2026-11-21, as a control no sighted pilot has.</summary>
    public static string Press(int rmp, string key) => $"1 (>B:AIRLINER_RMP_{key}_{rmp}_Set)";

    /// <summary>What tuning a VHF from outside the RMP window presses (VHF 1 for the Surroundings window, any line for a tuning panel): the
    /// VHF page, a new entry on <paramref name="line"/> (<see cref="A350RmpEntry"/>: the old one emptied, its line selected), the frequency's
    /// six digits, the line's key to load it as standby, the activation key to swap it in.</summary>
    public static IReadOnlyList<string> ComTuningKeys(int frequencyHz, bool active, int line = 1)
    {
        var entry = new A350RmpEntry();
        var keys = new List<string> { "VHF" };
        foreach (char digit in (frequencyHz / 1000).ToString("000000", System.Globalization.CultureInfo.InvariantCulture))
            keys.AddRange(entry.Type(digit, line));
        keys.AddRange(entry.Load(line));
        if (active)
            keys.Add(ActivationKey(line));
        return keys;
    }

    /// <summary>A tuning panel's swap: the VHF page, a fresh entry on the line as <see cref="ComTuningKeys"/> starts one (the old entry
    /// emptied, its line selected: <see cref="A350RmpEntry.FreshKeys"/>), so a half-typed entry left on the RMP is never activated by it
    /// (final review M6), then the line's activation key, which puts its standby into its active.</summary>
    public static IReadOnlyList<string> SwapKeys(int line) =>
        new[] { "VHF" }.Concat(A350RmpEntry.FreshKeys(line)).Append(ActivationKey(line)).ToList();

    /// <summary>The keypad keys a typed LS or VOR entry takes, or null when it is out of range: a frequency 108.00 to 117.95 with its two
    /// decimals (the point optional, 11390 is 113.90; 109.5 is 109.50), a course 0 to 360 in three digits. The field takes it as its digits
    /// complete (live 2026-10-30).</summary>
    public static IReadOnlyList<string>? TuningKeys(string typed, bool frequency)
    {
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        if (frequency)
        {
            string text = typed.Contains('.') || typed.Length != 5 ? typed : typed[..3] + "." + typed[3..];
            if (!text.All(c => char.IsAsciiDigit(c) || c == '.') || !double.TryParse(text, System.Globalization.NumberStyles.Float, culture, out double mhz) || mhz is < 108 or > 117.95)
                return null;
            return mhz.ToString("000.00", culture).Select(c => KeyFor(c)!).ToList();
        }
        // The keypad's own digits alone: a digit of another script is one to char.IsDigit and none to the parse, which threw.
        if (typed.Length is 0 or > 3 || !typed.All(char.IsAsciiDigit) || int.Parse(typed, culture) > 360)
            return null;
        return typed.PadLeft(3, '0').Select(c => KeyFor(c)!).ToList();
    }

    /// <summary>A squawk for the stock XPNDR_SET (BCD, one octal digit a nibble), or null unless four digits 0-7. The
    /// A350 keeps TRANSPONDER CODE:1 and its RMPs in step (live: 8192 put SQUAWK : 2000 on RMP 1), whatever the
    /// keypad's entry state, as the A380 window sets its squawk.</summary>
    public static int? SquawkBcd(string code)
    {
        if (code.Length != 4 || code.Any(c => c is < '0' or > '7')) return null;
        return code.Aggregate(0, (bcd, c) => (bcd << 4) | (c - '0'));
    }

    /// <summary>The transponder IDENT (manual p. 75) as the cockpit takes it: the SQWK page, then its "*IDENT", the third left-hand
    /// key (live 2026-11-03: TRANSPONDER IDENT on for about 18 s). The page first, as ADK3 on another page is VHF3's swap.</summary>
    public static readonly IReadOnlyList<string> IdentKeys = new[] { "SQWK", ActivationKey(3) };

    /// <summary>What IDENT's fresh draw says: the RMP's message about it (TRANSMITTING IDENT, held until MSG CLR), else that it
    /// was pressed.</summary>
    public static string IdentReadBack(IReadOnlyList<string> after) =>
        after.FirstOrDefault(l => l.Contains("IDENT", StringComparison.Ordinal) && !l.StartsWith("IDENT,", StringComparison.Ordinal)
            && !l.StartsWith("*IDENT", StringComparison.Ordinal)) ?? "IDENT pressed";

    /// <summary>What a page key's fresh draw says: up to three lines it changed, or that it changed nothing (the TEL key
    /// leaves the screen as it was in 1.2.7, live 2026-10-30).</summary>
    public static string PageReadBack(string page, IReadOnlyList<string> before, IReadOnlyList<string> after) =>
        KeyReadBack(page + " page", before, after);

    /// <summary>What a key's fresh draw says when the key is not a page (an arrow, LOAD, MSG CLR): up to three lines it
    /// changed, or "&lt;name&gt;: screen unchanged".</summary>
    public static string KeyReadBack(string name, IReadOnlyList<string> before, IReadOnlyList<string> after)
    {
        var changed = after.Where(l => !before.Contains(l)).Take(3).ToList();
        return changed.Count > 0 ? string.Join(". ", changed) : $"{name}: screen unchanged";
    }

    /// <summary>The gauge an RMP's screen is drawn by (RMP#0 is RMP 1).</summary>
    public static (string Gauge, int Index) Gauge(int rmp) => ("RMP", rmp - 1);
}
