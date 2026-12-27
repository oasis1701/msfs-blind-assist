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

    /// <summary>The keypad key a typed character presses, or null. A typed point presses none: the aircraft puts the point itself and never
    /// takes the keypad's own on any page (2.0.0, live 2026-12-26), so waiting for it to be taken ended "118.075" at "118".</summary>
    public static string? KeyFor(char c) => c is >= '0' and <= '9' ? c.ToString() : null;

    /// <summary>The keypad keys a typed text presses, its point left out (<see cref="KeyFor"/>).</summary>
    public static IEnumerable<string> KeysFor(string typed) => typed.Select(KeyFor).OfType<string>();

    public static string LineSelectKey(int line) => "LSK" + line;

    public static string ActivationKey(int line) => "ADK" + line;

    /// <summary>The calculator string that presses <paramref name="key"/> on RMP <paramref name="rmp"/>: its own input event. The one
    /// key without an event is STBY RAD NAV (<see cref="StbyRadNav"/>).</summary>
    public static string Press(int rmp, string key) => $"1 (>B:AIRLINER_RMP_{key}_{rmp}_Set)";

    /// <summary>The L:var RMP <paramref name="rmp"/>'s <paramref name="key"/> sets to 1 as it is pressed, back at 0 once the aircraft has
    /// taken it, on a dark RMP too (live 2026-12-26). Its names differ from the input events': the left-hand keys (ADK) are its LSK, the
    /// right-hand ones (LSK) its RSK.</summary>
    public static string KeyVar(int rmp, string key) => $"RMP_{rmp switch { 1 => "CPT", 2 => "FO", _ => "OVHD" }}_" + key switch
    {
        [>= '0' and <= '9'] or "CLR" => "NUM_" + key,
        "ADK1" or "ADK2" or "ADK3" => "LSK_" + key[^1],
        "LSK1" or "LSK2" or "LSK3" => "RSK_" + key[^1],
        "MSG_CLR" => "CLR_INFO",
        _ => key,
    } + "_KEY";

    /// <summary>The wait between two keys where the aircraft cannot be asked whether it took the first.</summary>
    internal const int KeyGapMs = 150;

    /// <summary>The wait before a key is asked for, and how often it is asked (each ask takes a frame or two), as on the KCCU: some four
    /// seconds.</summary>
    private const int KeyAskMs = 40, KeyAsks = 25;

    /// <summary>How many asks of one key may go unanswered (each a second) where asks were answered before: the simulator stands still for a
    /// moment, and keys sent into that at a fixed pace all land in one update.</summary>
    internal const int UnansweredAsks = 5;

    /// <summary>What an entry ended by a key the aircraft did not take says, as the KCCU's does (<see cref="Display.A350MfdInput.KeysNotTakenSaid"/>).</summary>
    public const string KeysNotTakenSaid = "The aircraft is not taking the RMP's keys: the entry was not finished. Type it again.";

    /// <summary>The same for a key pressed with nothing typed (a page key with the aircraft's software stopped).</summary>
    public const string KeyNotTakenSaid = "The aircraft is not taking the RMP's keys.";

    /// <summary>Whether <paramref name="key"/> can be part of a typed entry: a digit, CLR, LOAD or a line's own keys, never a page key.</summary>
    public static bool IsEntryKey(string key) =>
        key is "CLR" or "LOAD" || (key.Length == 1 && char.IsAsciiDigit(key[0])) || key.StartsWith("LSK", StringComparison.Ordinal) || key.StartsWith("ADK", StringComparison.Ordinal);

    /// <summary>Waits after a key was sent until the aircraft has taken it [A350-68]: the keys of one update it takes in its own order, the
    /// line's key before the digits, so in a slow frame a frequency was loaded without its last digit. False when it does not take it: send no
    /// more of that entry. Null, after the fixed gap, when it cannot be told (<paramref name="taken"/> null, or never an answer yet:
    /// <paramref name="answered"/> false); once it could, an ask with no answer is asked again, and too many are a key not taken.</summary>
    internal static async Task<bool?> TakenAsync(Func<int, string, Task<bool?>>? taken, int rmp, string key, Func<int, Task> delay,
        bool answered = false)
    {
        bool? state = taken == null ? null : false;
        for (int n = 0, unanswered = 0; n < KeyAsks && state == false; n++)
        {
            await delay(KeyAskMs);
            state = await taken!(rmp, key);
            if (state != null) answered = true;
            else if (answered && ++unanswered < UnansweredAsks) state = false;
        }
        if (state == null && answered) state = false;
        if (state == null) await delay(KeyGapMs);
        if (state == false) Utils.Logging.Log.Warn("A350Display", $"RMP {rmp}: {key} was not taken");
        return state;
    }

    /// <summary>The variable behind RMP <paramref name="rmp"/>'s STBY RAD NAV key, 1 while standby radio navigation is on: each RMP reads
    /// its own (RMP 1 the captain's, 2 the first officer's, 3 the one named for the overhead; live 2026-10-30).</summary>
    public static string RadioModeVar(int rmp) => $"INI_{rmp switch { 1 => "CPT", 2 => "FO", _ => "OVHD" }}_RADIO_MODE";

    /// <summary>The calculator string that switches RMP <paramref name="rmp"/>'s STBY RAD NAV on or off, the key that opens the NAV page's
    /// LS and VOR. The cockpit model has the guarded key (RMP_RAD_NAV_n under RMP_RAD_NAV_GUARD_n) and its click sound follows this
    /// variable, but iniBuilds gave the key no input event, so the variable is written (2.0.0, live 2026-12-24: 1 lit LS and VOR, 0
    /// greyed them).</summary>
    public static string StbyRadNav(int rmp, bool on) => $"{(on ? 1 : 0)} (>L:{RadioModeVar(rmp)})";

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
            return KeysFor(mhz.ToString("000.00", culture)).ToList();
        }
        // The keypad's own digits alone: a digit of another script is one to char.IsDigit and none to the parse, which threw.
        if (typed.Length is 0 or > 3 || !typed.All(char.IsAsciiDigit) || int.Parse(typed, culture) > 360)
            return null;
        return KeysFor(typed.PadLeft(3, '0')).ToList();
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
