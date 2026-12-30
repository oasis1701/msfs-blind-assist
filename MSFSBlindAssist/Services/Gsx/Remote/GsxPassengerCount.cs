using System.Globalization;
using System.Text.RegularExpressions;

namespace MSFSBlindAssist.Services.Gsx.Remote;

/// <summary>
/// One passenger milestone said once. GSX shows "100/286 passengers deboarded" in its message slot and the service
/// row counts the same passengers for <see cref="GsxServiceAnnouncer"/>'s "pax 100 of 286."; both were read, 0.3 to
/// 0.9 s apart (OTHH, 2026-12-24). Whichever comes first is said, the other's repeat of the SAME two figures within
/// <see cref="Window"/> is not. Anything else, another count included, is never touched.
/// </summary>
internal sealed class GsxPassengerCount
{
    /// <summary>The two came at most 0.9 s apart; ten more passengers take half a minute.</summary>
    internal static readonly TimeSpan Window = TimeSpan.FromSeconds(3);

    private static readonly Regex Banner =
        new(@"^(\d+)/(\d+) passengers (?:de)?boarded\.?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
    private static readonly Regex Typed =
        new(@"^pax (\d+) of (\d+)\.$", RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private (int Done, int Total, bool FromBanner, DateTime Utc)? _said;

    /// <summary>True when the other source has just said these figures; otherwise remembers a count about to be said.</summary>
    public bool JustSaidByTheOther(string phrase, DateTime nowUtc)
    {
        bool banner = true;
        var m = Banner.Match(phrase.Trim());
        if (!m.Success)
        {
            banner = false;
            m = Typed.Match(phrase);
            if (!m.Success) return false;
        }
        if (!int.TryParse(m.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int done)
            || !int.TryParse(m.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int total)) return false;

        if (_said is { } s && s.Done == done && s.Total == total && s.FromBanner != banner
            && nowUtc - s.Utc <= Window && nowUtc >= s.Utc)
            return true;
        _said = (done, total, banner, nowUtc);
        return false;
    }
}
