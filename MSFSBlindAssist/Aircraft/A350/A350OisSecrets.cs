using System.Text.RegularExpressions;

namespace MSFSBlindAssist.Aircraft.A350;

/// <summary>
/// What a developer tool prints for an OIS field (pure). The OIS OPTIONS > 3RD PARTY page holds the pilot's SimBrief ID,
/// SayIntentions key, Hoppie logon and Navigraph login, so a field whose label says ID, KEY, LOGON, PASSWORD or TOKEN (the
/// OIS agent's own pattern), or one the agent marks secret, prints its length only, whatever STREAMER MODE is set to: a
/// tool's console and its %TEMP% copy are read by people and agents the pilot never chose ([A350-12]).
/// </summary>
public static class A350OisSecrets
{
    /// <summary>The agent's <c>A.SECRET_LABEL</c>, word for word (a test keeps the two equal).</summary>
    public const string LabelPattern = @"\b(ID|KEY|LOGON|PASSWORD|TOKEN)\b";

    private static readonly Regex Label = new(LabelPattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Whether a field's label names a credential.</summary>
    public static bool IsSecretLabel(string? label) => label != null && Label.IsMatch(label);

    /// <summary>What to print for a field's value: its length when it is secret by its label or the agent's flag.</summary>
    public static string Printable(string? label, string? value, bool secret) =>
        secret || IsSecretLabel(label) ? $"<hidden, {(value ?? "").Length} chars>" : value ?? "";

    /// <summary>Whether a push (the client's flat <c>items.{i}.{field}</c> keys) flags item <paramref name="i"/> as one whose value
    /// a tool never prints: <c>secret</c> (a protected box), or <c>sensitive</c> (an account box the tablet's reader gives in plain
    /// while the tablet's own Streamer Mode is off, its value in the push; two of them, "Hoppie Callsign" and "Say Intentions",
    /// carry a label <see cref="IsSecretLabel"/> does not name).</summary>
    public static bool IsWithheld(IReadOnlyDictionary<string, string> push, int i) => Flagged(push, i, "secret") || Flagged(push, i, "sensitive");

    private static bool Flagged(IReadOnlyDictionary<string, string> push, int i, string field) =>
        push.TryGetValue($"items.{i}.{field}", out var s) && (s == "1" || s.Equals("true", StringComparison.OrdinalIgnoreCase));
}
