using System.Text.Json;
using MSFSBlindAssist.Services;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.FirstOfficer.C680;

/// <summary>One checklist of the aircraft's own file: its title and its lines in order.</summary>
public sealed record C680ChecklistPage(string Title, IReadOnlyList<C680ChecklistLine> Lines);

/// <summary>
/// One line: a checklist item (<see cref="Action"/> with its <see cref="State"/>), or a piece of text between
/// items (a divider, a note, a table row), which has <see cref="Text"/> only.
/// </summary>
public sealed record C680ChecklistLine(string? Action, string? State, string? Text)
{
    public bool IsItem => !string.IsNullOrWhiteSpace(Action);
}

/// <summary>
/// The Skyward Citation Sovereign+'s own checklists, read from the installed package's EFB data file
/// (<c>checklists.json</c>) at the moment they are wanted, so a vendor update reaches the First Officer with the
/// aircraft and nothing is transcribed into code. The file holds four lists; the First Officer reads the full normal
/// one (<see cref="NormalList"/>) for the limits its tests check (<see cref="C680VendorLimits"/>).
/// </summary>
public static class C680ChecklistFile
{
    /// <summary>The file inside the package, as the EFB page loads it.</summary>
    private static readonly string[] RelativePath = { "html_ui", "Pages", "VCockpit", "Instruments", "C680", "EFB", "checklists.json" };

    /// <summary>The full normal checklists' name in the file.</summary>
    public const string NormalList = "normal";

    /// <summary>One list of the installed aircraft's file, or null when no package holds the file or it cannot be read.</summary>
    public static IReadOnlyList<C680ChecklistPage>? Load(string list)
    {
        string? file = Find(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
        if (file == null) return null;
        try { return Read(File.ReadAllText(file), list); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Log.Warn("FO", $"C680 checklists not read from {file}: {ex.Message}");
            return null;
        }
    }

    /// <summary>The first package, Community before Official, that holds the file (test seam: the two roots).</summary>
    internal static string? Find(string roamingAppData, string localAppData)
    {
        foreach (string folder in NativeChecklistReader.PackageRoots(roamingAppData, localAppData))
        {
            if (!Directory.Exists(folder)) continue;
            IEnumerable<string> packages;
            try { packages = Directory.EnumerateDirectories(folder).ToList(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { continue; }
            foreach (string package in packages)
            {
                string file = Path.Combine(new[] { package }.Concat(RelativePath).ToArray());
                if (File.Exists(file)) return file;
            }
        }
        return null;
    }

    /// <summary>The checklists of one list of the file, in the file's order. Pure.</summary>
    internal static IReadOnlyList<C680ChecklistPage> Read(string json, string list)
    {
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
        var pages = new List<C680ChecklistPage>();
        if (!doc.RootElement.TryGetProperty(list, out var checklists) || checklists.ValueKind != JsonValueKind.Array) return pages;
        foreach (var checklist in checklists.EnumerateArray())
        {
            string title = Text(checklist, "title") ?? "";
            if (title.Length == 0 || !checklist.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array) continue;
            var lines = new List<C680ChecklistLine>();
            foreach (var item in items.EnumerateArray()) ReadLine(item, lines);
            pages.Add(new C680ChecklistPage(title, lines));
        }
        return pages;
    }

    private static void ReadLine(JsonElement item, List<C680ChecklistLine> lines)
    {
        if (Text(item, "action") is { } action)
        {
            lines.Add(new C680ChecklistLine(action, Text(item, "state"), null));
            return;
        }
        // A table: its heading, then one line per row under the column names.
        if (item.TryGetProperty("rows", out var rows) && rows.ValueKind == JsonValueKind.Array)
        {
            if (Text(item, "header") is { } header) lines.Add(new C680ChecklistLine(null, null, header));
            if (item.TryGetProperty("columns", out var columns) && columns.ValueKind == JsonValueKind.Array)
                lines.Add(new C680ChecklistLine(null, null, Row(columns)));
            foreach (var row in rows.EnumerateArray())
                if (row.ValueKind == JsonValueKind.Array) lines.Add(new C680ChecklistLine(null, null, Row(row)));
            return;
        }
        if (Text(item, "text") is { } text) lines.Add(new C680ChecklistLine(null, null, text));
    }

    // "VREF: 94, 97, 99": the row's first cell names it.
    private static string Row(JsonElement cells)
    {
        var words = cells.EnumerateArray().Select(c => c.ValueKind == JsonValueKind.String ? c.GetString() ?? "" : c.ToString()).ToList();
        return words.Count <= 1 ? string.Concat(words) : $"{words[0]}: {string.Join(", ", words.Skip(1))}";
    }

    private static string? Text(JsonElement e, string name)
        => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
           && !string.IsNullOrWhiteSpace(v.GetString()) ? v.GetString()!.Trim() : null;
}

/// <summary>
/// The figures the First Officer's tests check, read from the aircraft's own normal checklist (Cockpit/Cabin Inspection),
/// never copied into code: a vendor update moves them with the aircraft. Pure over the pages; null when the checklist does
/// not have them.
/// </summary>
public static class C680VendorLimits
{
    /// <summary>"Hydraulic Quantity: Check 120 to 700 cu in": the two figures of the line.</summary>
    public static (double Min, double Max)? HydraulicQuantity(IReadOnlyList<C680ChecklistPage>? pages)
    {
        var line = pages?.SelectMany(p => p.Lines).FirstOrDefault(l => l.IsItem && Same(l.Action, "Hydraulic Quantity"));
        var n = Numbers(line?.State);
        return n.Count >= 2 ? (Math.Min(n[0], n[1]), Math.Max(n[0], n[1])) : null;
    }

    /// <summary>
    /// The vendor's oxygen table (under "Oxygen Pressure: Check Per Table": a temperature row in °F, then a pressure row in
    /// psi), interpolated at <paramref name="tempF"/> and held at its ends. It is a full-bottle table (measured 2026-12-16).
    /// </summary>
    public static double? OxygenFullPsi(IReadOnlyList<C680ChecklistPage>? pages, double tempF)
    {
        if (pages == null || double.IsNaN(tempF)) return null;
        foreach (var page in pages)
        {
            int at = page.Lines.ToList().FindIndex(l => l.IsItem && Same(l.Action, "Oxygen Pressure"));
            if (at < 0) continue;
            var rows = page.Lines.Skip(at + 1).TakeWhile(l => !l.IsItem).Select(l => Numbers(l.Text)).Where(r => r.Count >= 2).Take(2).ToList();
            if (rows.Count < 2 || rows[0].Count != rows[1].Count) return null;
            return Interpolate(rows[0], rows[1], tempF);
        }
        return null;
    }

    internal static double Interpolate(IReadOnlyList<double> xs, IReadOnlyList<double> ys, double x)
    {
        if (x <= xs[0]) return ys[0];
        for (int i = 1; i < xs.Count; i++)
            if (x <= xs[i]) return ys[i - 1] + (ys[i] - ys[i - 1]) * (x - xs[i - 1]) / (xs[i] - xs[i - 1]);
        return ys[^1];
    }

    private static bool Same(string? a, string b) => string.Equals(a?.Trim(), b, StringComparison.OrdinalIgnoreCase);

    // The numbers in a line, in order, read as the file writes them ("-40", "1290", "700").
    private static List<double> Numbers(string? text)
    {
        var list = new List<double>();
        if (text == null) return list;
        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(text, @"-?\d+(?:\.\d+)?"))
            if (Utils.NumberParsing.TryParseExternal(m.Value, out double v)) list.Add(v);
        return list;
    }
}
