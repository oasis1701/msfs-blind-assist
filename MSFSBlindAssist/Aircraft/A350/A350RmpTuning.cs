using System.Text.RegularExpressions;

namespace MSFSBlindAssist.Aircraft.A350;

/// <summary>
/// Each RMP's tuning panel (plan 28, D4): for VHF 1 to 3 a typed standby frequency (a "_SET" key, so the main window renders a
/// text field) and a swap, which put the standby into the active, as the RMP's line and activation keys do. They are rows of no
/// map control: they press the RMP's own keypad and page keys (<see cref="A350Rmp.ComTuningKeys"/>, <see cref="A350Rmp.SwapKeys"/>,
/// each through <see cref="A350Rmp.Press"/>), as the RMP window does, and read its screen back (<see cref="ReadBack"/>). The rest
/// of the RMP is its audio panel (<see cref="A350PanelLayout"/>). Pure.
/// </summary>
public static class A350RmpTuning
{
    /// <summary>The VHF lines a tuning panel offers.</summary>
    public const int Lines = 3;

    /// <summary>RMP 1 the captain's, RMP 2 the first officer's, RMP 3 aft (manual p. 23).</summary>
    public static string TuningPanel(int rmp) => rmp switch
    {
        1 => "Captain RMP",
        2 => "First Officer RMP",
        _ => "RMP 3",
    };

    public static string AudioPanel(int rmp) => TuningPanel(rmp) + " audio";

    /// <summary>The side a row's name starts with ([VAR-1]: Ctrl+M is one flat list).</summary>
    public static string Side(int rmp) => rmp switch
    {
        1 => "Captain",
        2 => "First officer",
        _ => "RMP 3",
    };

    public static string StandbyKey(int rmp, int line) => $"A350_RMP{rmp}_VHF{line}_STBY_SET";

    public static string SwapKey(int rmp, int line) => $"A350_RMP{rmp}_VHF{line}_SWAP";

    private static readonly Regex KeyPattern = new(@"^A350_RMP([1-3])_VHF([1-3])_(STBY_SET|SWAP)$", RegexOptions.CultureInvariant);

    /// <summary>Whether <paramref name="key"/> is a tuning row's, and which.</summary>
    public static bool TryParse(string key, out int rmp, out int line, out bool swap)
    {
        var match = KeyPattern.Match(key ?? "");
        rmp = match.Success ? match.Groups[1].Value[0] - '0' : 0;
        line = match.Success ? match.Groups[2].Value[0] - '0' : 0;
        swap = match.Success && match.Groups[3].Value == "SWAP";
        return match.Success;
    }

    /// <summary>What a typed standby frequency outside the VHF band, or one that is no frequency, says.</summary>
    public const string RangeRefusal = "Enter a frequency from 118.000 to 136.990";

    /// <summary>The lowest and highest frequency a standby field takes, in kHz.</summary>
    private const int LowestKhz = 118_000, HighestKhz = 136_990;

    /// <summary>A typed standby frequency in Hz: with a decimal separator ("121.9", "121,9" on any Windows) megahertz, read by
    /// <see cref="Utils.NumberParsing.TryParseTyped"/>; without one, two to six digits as the RMP's own keypad reads them (D4, rulings R12
    /// and R25 as amended by the keypad measured 2026-11-26): readings tried in this order, the first inside the band wins: the digits
    /// padded with zeros on the right to six, kilohertz, for three digits or more only ("121900", "12190", "121" is 121.000); a 1 in
    /// front, padded (five digits or fewer: "219", "21900" are 121.900; "185" is 118.500; "36" is 136.000); 11 in front, padded (four
    /// digits or fewer: "87" is 118.700, as the keypad completes it). So "12" and "13", which the keypad does not take, are refused.
    /// Rounded to the kilohertz; false outside 118.000 to 136.990 or for anything else.</summary>
    public static bool TryParseFrequency(string typed, out int hz)
    {
        hz = 0;
        string text = (typed ?? "").Trim();
        if (!text.Contains('.') && !text.Contains(','))
        {
            if (text.Length is < 2 or > 6 || !text.All(char.IsAsciiDigit))
                return false;
            foreach (string prefix in new[] { "", "1", "11" })
            {
                if (prefix.Length == 0 && text.Length == 2)
                    continue;   // two digits as typed are no reading on the keypad (12 is not taken)
                if (prefix.Length + text.Length > 6)
                    break;
                int reading = int.Parse((prefix + text).PadRight(6, '0'), System.Globalization.CultureInfo.InvariantCulture);
                if (reading is >= LowestKhz and <= HighestKhz)
                {
                    hz = reading * 1000;
                    return true;
                }
            }
            return false;
        }
        if (!Utils.NumberParsing.TryParseTyped(text, out double mhz) || !double.IsFinite(mhz) || mhz is < 117 or > 138)
            return false;
        int khz = (int)Math.Round(mhz * 1000, MidpointRounding.AwayFromZero);
        if (khz is < LowestKhz or > HighestKhz)
            return false;
        hz = khz * 1000;
        return true;
    }

    /// <summary>A frequency in Hz as the RMP shows it, "121.900", in any culture.</summary>
    private static string Mhz(double hz) => (hz / 1_000_000).ToString("0.000", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Two frequencies the RMP shows as one (<see cref="Services.Com1Tuning.HoldsToleranceHz"/>).</summary>
    private static bool Same(double a, double b) => Math.Abs(a - b) <= Services.Com1Tuning.HoldsToleranceHz;

    /// <summary>What a tune (<paramref name="askedHz"/>) or a swap (null) says when the aircraft did not take one of its keys [A350-68]: what
    /// was asked for is not set, whatever half of it the RMP shows.</summary>
    public static string KeysNotTaken(int line, int? askedHz) =>
        (askedHz is int hz ? $"{Mhz(hz)} not set on VHF {line}" : $"VHF {line} not swapped") + ": the aircraft is not taking the RMP's keys";

    /// <summary>What a tune's read of the RMP's screen says, naming the radio: the RMP shows what was asked ("VHF 2 standby 121.900"); it
    /// shows what it held before, known ("121.900: standby unchanged. VHF 2 standby 118.000"); it shows something else, or before is
    /// unknown, so it cannot say unchanged ("121.900: not taken. VHF 2 standby 118.000"); its screen could not be read ("121.900 sent to
    /// VHF 2. The RMP could not be read.").</summary>
    public static string ReadBack(int line, bool active, int askedHz, double? beforeHz, double? afterHz)
    {
        string slot = active ? "active" : "standby";
        if (afterHz is not double after)
            return $"{Mhz(askedHz)} sent to VHF {line}. The RMP could not be read.";
        string shown = $"VHF {line} {slot} {Mhz(after)}";
        if (Same(after, askedHz))
            return shown;
        return beforeHz is double before && Same(after, before) ? $"{Mhz(askedHz)}: {slot} unchanged. {shown}" : $"{Mhz(askedHz)}: not taken. {shown}";
    }

    /// <summary>What a swap's read of the RMP's screen says: as <see cref="ReadBack"/> for the active, when the standby it swaps in was
    /// known; else the active the screen shows, or that it could not be read. An active that is no frequency (<paramref name="afterShown"/>,
    /// VHF 3 back in the datalink mode) reads as drawn, the word in place of the number: "VHF 3 active DATA" (sim check 2026-11-26).</summary>
    public static string SwapReadBack(int line, double? expectedHz, double? beforeHz, double? afterHz, string? afterShown = null)
    {
        if (afterHz == null && !string.IsNullOrWhiteSpace(afterShown))
            return expectedHz is double asked ? $"{Mhz(asked)}: not taken. VHF {line} active {afterShown}" : $"VHF {line} active {afterShown}";
        if (expectedHz is double expected)
            return ReadBack(line, true, (int)Math.Round(expected), beforeHz, afterHz);
        return afterHz is double after ? $"VHF {line} active {Mhz(after)}" : $"VHF {line} swap sent. The RMP could not be read.";
    }

    /// <summary>A tuning panel's rows: for each line its standby frequency, then its swap.</summary>
    public static IReadOnlyList<A350PlacedRow> Rows(int rmp)
    {
        var rows = new List<A350PlacedRow>();
        var none = new Dictionary<double, string>();
        for (int line = 1; line <= Lines; line++)
        {
            rows.Add(new A350PlacedRow(StandbyKey(rmp, line), $"{Side(rmp)} VHF {line} standby frequency", A350RowAction.Typed, null, none));
            rows.Add(new A350PlacedRow(SwapKey(rmp, line), $"{Side(rmp)} VHF {line} swap", A350RowAction.Press, null, none));
        }
        return rows;
    }
}
