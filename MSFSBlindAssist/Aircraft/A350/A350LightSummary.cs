namespace MSFSBlindAssist.Aircraft.A350;

/// <summary>
/// A status display line that names the lit ones of a group of lights, where each light had a line of its own and every
/// one of them said again what a row of the same panel reads (the owner, 2026-12-21): an RMP audio panel's microphone and
/// volume lights (<see cref="A350RmpAudioLights"/>, [A350-48]) and the ECAM Control Panel's page keys' lights
/// ("Page key lights: BLEED", [A350-49]). "none" with none lit. Only the status display changes: each light stays a variable,
/// read on its key's label. A light of any other panel keeps its own line. Pure.
/// </summary>
public static class A350LightSummary
{
    /// <summary>A summary line: its variable key and its name, which carries what its panel's name says already (its panel
    /// label drops it: "Microphone" on "Captain RMP audio" [A350-25], "Page key lights" on "ECAM Control Panel" [A350-47]).</summary>
    public sealed record Line(string Key, string Name);

    /// <summary>What a line reads with no light of its group lit.</summary>
    public const string None = "none";

    /// <summary>What a line reads while a light of its group is unread: the status display's own mark for a line with no value yet.</summary>
    public const string Unread = "--";

    /// <summary>The ECAM Control Panel's one line for its page keys' lights.</summary>
    public const string PageKeysKey = "A350_ECAM_PAGE_KEY_LIGHTS";

    public const string PageKeysName = "ECAM page key lights";

    private const string PageKeysPanel = "ECAM Control Panel";

    /// <summary>The page the SD shows: a light whose rule reads it is a page key's (the twelve system pages' keys, which light
    /// for a pilot-chosen page or an advisory, and STS and VIDEO).</summary>
    private const string SdPageVar = "INI_ECAM_ACTIVE_PAGE";

    private const string EcamWord = "ECAM ", LightWord = " light";

    /// <summary>The line that names <paramref name="lamp"/> while it is lit and the word it names it by, or null for a light
    /// that keeps a line of its own.</summary>
    public static (Line Line, string Word)? For(A350Lamp lamp)
    {
        if (A350RmpAudioLights.LineFor(lamp) is { } audio)
            return (audio, A350RmpAudioLights.Channel(lamp.Name));
        if (lamp.Panel == PageKeysPanel && lamp.Rule.Inputs.Contains(SdPageVar, StringComparer.Ordinal))
            return (new Line(PageKeysKey, PageKeysName), PageKey(lamp.Name));
        return null;
    }

    /// <summary>The page key a light is on, as its row's panel label names it: "BLEED" for "ECAM BLEED light", "Status" for
    /// "ECAM status light".</summary>
    public static string PageKey(string lampName)
    {
        string name = lampName;
        if (name.StartsWith(EcamWord, StringComparison.Ordinal))
            name = name[EcamWord.Length..];
        if (name.EndsWith(LightWord, StringComparison.Ordinal))
            name = name[..^LightWord.Length];
        return name.Length == 0 ? name : char.ToUpperInvariant(name[0]) + name[1..];
    }

    /// <summary>A line's text: the words of the lit lights, in the panel's order ("VHF1, VHF2, INT"); <see cref="None"/>
    /// with none lit; <see cref="Unread"/> while any light of the group is unread, so a half-read panel is never shown as
    /// its lit lights.</summary>
    public static string Compose(IEnumerable<(string Word, bool? Lit)> lights)
    {
        var lit = new List<string>();
        foreach (var (word, state) in lights)
        {
            if (state is not bool on)
                return Unread;
            if (on)
                lit.Add(word);
        }
        return lit.Count == 0 ? None : string.Join(", ", lit);
    }
}
