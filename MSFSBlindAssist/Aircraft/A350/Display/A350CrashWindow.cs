namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>The aircraft's own crash window (the element ini-crash-report in the center upper unit's view), read so a pilot who cannot see it hears it.</summary>
public static class A350CrashWindow
{
    private const string ManifestLabel = "Manifest ID", ConsentLabel = "Automatic reporting", GuideLabel = "Reporting guide";

    private static string? _js;

    /// <summary>The script that reads the window out of the view: it evaluates to "" when the window is not shown, else to its shown lines joined by a line feed.</summary>
    public static string ReadJs =>
        _js ??= File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Resources", "coherent-a350-crash-window.js"));

    /// <summary>The script's answer split into its lines; empty for null, "" or whitespace.</summary>
    public static IReadOnlyList<string> Lines(string? answer)
    {
        if (string.IsNullOrWhiteSpace(answer)) return Array.Empty<string>();
        return answer.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToArray();
    }

    /// <summary>True when the window is shown (the script answered any line).</summary>
    public static bool Shown(IReadOnlyList<string> lines) => lines.Count > 0;

    /// <summary>One sentence for speech and for a window's first line: the aircraft's main message as printed, then "Manifest ID &lt;number&gt;."
    /// when the window shows one, then the reporting sentence as printed. The number is the aircraft's own text, never parsed or formatted.
    /// Null when the window is not shown.</summary>
    public static string? Said(IReadOnlyList<string> lines)
    {
        if (lines.Count == 0) return null;
        var parts = new List<string> { lines[0] };

        int m = IndexOf(lines, ManifestLabel);
        // Only a number as the aircraft prints it (digits, kept as text): an empty ID leaves the next label there.
        if (m >= 0 && m + 1 < lines.Count && lines[m + 1].All(char.IsAsciiDigit)) parts.Add(ManifestLabel + " " + lines[m + 1] + ".");

        // The reporting sentence is the line after the consent label and its value (ENABLED), unless that is the guide's label.
        int c = IndexOf(lines, ConsentLabel);
        if (c >= 0 && c + 2 < lines.Count && !lines[c + 2].Equals(GuideLabel, StringComparison.OrdinalIgnoreCase) && !LooksLikeAddress(lines[c + 2]))
            parts.Add(lines[c + 2]);

        return string.Join(" ", parts);
    }

    /// <summary>The windows' first line: <see cref="Said"/>, then the reporting guide's address while the aircraft shows it, as its sentence
    /// may send the pilot to "the guide below". Read there, never called out.</summary>
    public static string? Row(IReadOnlyList<string> lines)
    {
        string? said = Said(lines);
        int g = IndexOf(lines, GuideLabel);
        return said != null && g >= 0 && g + 1 < lines.Count && LooksLikeAddress(lines[g + 1])
            ? said + " " + GuideLabel + ": " + lines[g + 1]
            : said;
    }

    private static bool LooksLikeAddress(string line) =>
        (line.Contains('/') && line.Contains('.')) ||
        line.StartsWith("http", StringComparison.OrdinalIgnoreCase) || line.StartsWith("www", StringComparison.OrdinalIgnoreCase) ||
        line.StartsWith("forum.", StringComparison.OrdinalIgnoreCase);

    private static int IndexOf(IReadOnlyList<string> lines, string label)
    {
        for (int i = 0; i < lines.Count; i++)
            if (lines[i].Equals(label, StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }
}

/// <summary>Says the crash window once when it appears; silent while it stays; ready again after it has gone (the aircraft loaded again).</summary>
public sealed class A350CrashWatch
{
    private readonly object _lock = new();
    private bool _showing;

    /// <summary>The sentence the first time a shown window is observed, else null.</summary>
    public string? Observe(IReadOnlyList<string> lines)
    {
        lock (_lock)
        {
            bool shown = A350CrashWindow.Shown(lines);
            bool was = _showing;
            _showing = shown;
            return shown && !was ? A350CrashWindow.Said(lines) : null;
        }
    }

    public bool Showing { get { lock (_lock) return _showing; } }
}
