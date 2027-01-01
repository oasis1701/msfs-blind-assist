using System.Text.Json;

namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// The PFD's message indicator, spoken as the aircraft shows it. While a system message, a CPDLC message or an
/// ACARS message waits, the PFD shows an icon in its top-left corner with the aircraft's own word under it ("MSG",
/// "CPDLC" or "ACARS"), flashing once a second until the message is dealt with; with nothing waiting the corner is
/// empty (screenshots and SovereignPfdPlugins.js, 2026-12-17). Blind Assist says "PFD CPDLC: flashing" when the
/// indicator appears or its word changes, says it again every <see cref="RepeatMs"/> while it stays (the owner
/// 2026-12-17: a pilot back at the aircraft sees it flashing; the aircraft's one flash a second would flood speech,
/// a few seconds apart will not), and "PFD CPDLC: off" when it goes. The word is the indicator's own, read off the
/// PFD by the CAS agent's messageIndicator(), never a list here. An unreadable reply changes nothing. Pure: the
/// definition feeds it once a second and speaks what it returns.
/// </summary>
internal sealed class C680MessageIndicator
{
    /// <summary>How long a flashing indicator goes unsaid before it is said again.</summary>
    internal const long RepeatMs = 5_000;

    private string _label = "";   // the word showing at the last readable reply; empty with no indicator
    private long _saidAtMs;

    /// <summary>The aircraft or the connection changed: nothing is showing as far as this knows.</summary>
    public void Reset() => _label = "";

    internal static string Flashing(string label) => $"PFD {label}: flashing";
    internal static string Off(string label) => $"PFD {label}: off";

    /// <summary>One reading at <paramref name="nowMs"/>. The line to say, or null.</summary>
    public string? Feed(string? agentJson, long nowMs)
    {
        if (Label(agentJson) is not { } label) return null;
        if (label.Length == 0)
        {
            if (_label.Length == 0) return null;
            string gone = _label;
            _label = "";
            return Off(gone);
        }
        if (string.Equals(label, _label, StringComparison.Ordinal) && nowMs - _saidAtMs < RepeatMs) return null;
        _label = label;
        _saidAtMs = nowMs;
        return Flashing(label);
    }

    /// <summary>The indicator's word, empty with none showing; null when the reply cannot be read.</summary>
    private static string? Label(string? agentJson)
    {
        if (string.IsNullOrWhiteSpace(agentJson)) return null;
        try
        {
            using var doc = JsonDocument.Parse(agentJson);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("ok", out var ok) || ok.ValueKind != JsonValueKind.True) return null;
            return root.TryGetProperty("label", out var l) && l.ValueKind == JsonValueKind.String ? (l.GetString() ?? "").Trim() : null;
        }
        catch (JsonException) { return null; }
    }
}
