using System.Text;
using MSFSBlindAssist.Utils;

namespace MSFSBlindAssist.Aircraft.G1000.Window;

/// <summary>
/// What the pilot types in the G1000 window's scratchpad, read the same on any Windows (CORE-17). The
/// ranges are the Radios panel's and Ctrl+B's own: outside them nothing is sent and the range is said.
/// </summary>
public static class G1000Entry
{
    private const double HpaPerInch = 33.8639;

    public static bool TryFrequency(string typed, bool com, out double mhz, out string error)
    {
        error = "";
        var (low, high) = com ? (118.0, 136.99) : (108.0, 117.95);
        if (!NumberParsing.TryParseTyped(typed, out mhz)) error = "Enter a frequency, for example " + (com ? "118.7" : "110.3");
        else if (mhz < low || mhz > high)
            error = com ? "COM frequencies are 118.000 to 136.990" : "NAV frequencies are 108.00 to 117.95";
        return error.Length == 0;
    }

    /// <summary>Hectopascals or inches, told apart by size, as Ctrl+B tells them; always inches out.</summary>
    public static bool TryBaro(string typed, out double inHg, out string error)
    {
        error = "";
        if (!NumberParsing.TryParseTyped(typed, out inHg)) error = "Enter a number";
        else if (inHg > 100)
        {
            if (inHg is < 948 or > 1066) error = "Hectopascals must be between 948 and 1066";
            inHg /= HpaPerInch;
        }
        else if (inHg is < 28.00 or > 31.50) error = "Inches must be between 28.00 and 31.50";
        return error.Length == 0;
    }

    public static bool TrySquawk(string typed, out string code, out string error)
    {
        code = typed.Trim();
        bool ok = code.Length == 4 && code.All(c => c is >= '0' and <= '7');
        error = ok ? "" : "A squawk is four digits from 0 to 7";
        return ok;
    }

    /// <summary>A squawk as the stock XPNDR_SET takes it, one digit a nibble: "7000" is 0x7000.</summary>
    public static int SquawkBcd(string code) => code.Aggregate(0, (bcd, c) => (bcd << 4) | (c - '0'));

    /// <summary>An altitude for a flight plan leg: "/5000" is 5000 feet and "/" alone removes it, as on the Airbus MCDUs.</summary>
    public static bool TryAltitude(string typed, out string digits)
    {
        digits = "";
        string t = typed.Trim();
        if (!t.StartsWith('/')) return false;
        t = t[1..].Trim();
        if (t.Length > 5 || !t.All(char.IsAsciiDigit)) return false;
        digits = t;
        return true;
    }

    /// <summary>What a waypoint box holds: A to Z and 0 to 9, six at most.</summary>
    public static string Ident(string typed)
    {
        var sb = new StringBuilder();
        foreach (char c in typed.ToUpperInvariant())
            if (char.IsAsciiLetterUpper(c) || char.IsAsciiDigit(c)) sb.Append(c);
        return sb.Length > 6 ? sb.ToString(0, 6) : sb.ToString();
    }
}
