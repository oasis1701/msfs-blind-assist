using System.Text.Json;

namespace MSFSBlindAssist.Aircraft.G1000.Window;

/// <summary>What a line of the G1000 is, told by the G1000's own control object (A.winRead).</summary>
public enum G1000Kind
{
    Text, Button, Combo, Edit, Number, Digits, Spin, Item, Check, Leg, Blank, Menu, Accept, RadioActive, RadioStandby, Baro, Xpdr
}

/// <summary>
/// One line. <paramref name="Id"/> is the control it stands for, 0 for a line that stands for none, and below 0 the thing on the
/// navigation map it is about, which nothing can be done to but which the pilot stays on (DA40M-3).
/// <paramref name="State"/> is a check line's "checked" or "not checked", a standby frequency's
/// "tuning", "radio" on the MFD's read-only radios, "runway" on a flight plan line that opens Set
/// Runway, "pick" on a list item that Enter chooses instead of selecting, "heading" on a
/// flight plan heading, which Delete can clear with all that is under it, and on a checklist's own
/// heading, which stands for no control and cannot be cleared, and "moving" on a CAS message,
/// an alert, an engine gauge or an Engine page value no key sets, which changes on its own.
/// </summary>
public sealed record G1000Line(int Id, G1000Kind Kind, string Text, bool Dim, bool Current, string State);

/// <summary>One of the twelve softkeys. <paramref name="Lit"/> is the light bar under its label, null on a key that has none.</summary>
public sealed record G1000Softkey(int Number, string Label, bool Dim, bool? Lit = null);

/// <summary>
/// The PFD or MFD as the agent's <c>A.winRead()</c> gives it. <paramref name="Lines"/> is the page, or
/// the window, list or question open over it (<paramref name="Over"/>) alone, a question's own words first,
/// so it can be read again after it was spoken; <paramref name="Extra"/>
/// is the radios and gauges list. <paramref name="Cursor"/> is whether the G1000's own cursor is on. <paramref name="Opening"/>
/// is what to say as the window opens, "" for its title and "page open".
/// </summary>
public sealed record G1000Screen(string Side, string View, string Page, string Title, bool Over, bool Dark, bool Startup, string Question,
    IReadOnlyList<G1000Line> Lines, IReadOnlyList<G1000Softkey> Softkeys, IReadOnlyList<G1000Line> Extra, bool Cursor = false, string Opening = "")
{
    /// <summary>The agent's answer, or null when it is not one (nothing came back, or the page threw).</summary>
    public static G1000Screen? Parse(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !Flag(root, "ok") || !root.TryGetProperty("lines", out var lines)) return null;
            var shown = ReadLines(lines);
            string question = Str(root, "question");
            if (question.Length > 0) shown.Insert(0, new G1000Line(0, G1000Kind.Text, question, false, false, ""));
            return new G1000Screen(Str(root, "side"), Str(root, "view"), Str(root, "page"), Str(root, "title"), Flag(root, "over"),
                Flag(root, "dark"), Flag(root, "startup"), question, shown,
                root.TryGetProperty("softkeys", out var keys)
                    ? keys.EnumerateArray().Select(k => new G1000Softkey(k.GetProperty("n").GetInt32(), Str(k, "label"), Flag(k, "dim"),
                        k.TryGetProperty("lit", out _) ? Flag(k, "lit") : null)).ToList()
                    : Array.Empty<G1000Softkey>(),
                root.TryGetProperty("extra", out var extra) ? ReadLines(extra) : Array.Empty<G1000Line>(), Flag(root, "cursor"), Str(root, "opening"));
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            return null;
        }
    }

    private static List<G1000Line> ReadLines(JsonElement array) => array.EnumerateArray()
        .Select(l => new G1000Line(l.GetProperty("id").GetInt32(), KindOf(Str(l, "kind")), Str(l, "text"), Flag(l, "dim"), Flag(l, "cur"), Str(l, "state")))
        .ToList();

    /// <summary>A kind this build does not know can still be pressed, so it is a button, never plain text.</summary>
    private static G1000Kind KindOf(string kind) =>
        Enum.TryParse(kind, ignoreCase: true, out G1000Kind known) && Enum.IsDefined(known) ? known : G1000Kind.Button;

    private static string Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    private static bool Flag(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;

    /// <summary>What a line is called whatever it reads now: a leg's waypoint, a radio, else the words before
    /// the colon; null for a line that has no such name.</summary>
    public static string? NameOf(G1000Line line)
    {
        if (line.Kind == G1000Kind.Leg || line.Id < 0) return line.Text.Split(',')[0];
        string[] words = line.Text.Split(' ');
        if (line.State == "radio" && words.Length > 2) return words[0] + " " + words[1];
        if (line.Kind is G1000Kind.RadioActive or G1000Kind.RadioStandby && words.Length > 3) return string.Join(' ', words.Take(3));
        int colon = line.Text.IndexOf(": ", StringComparison.Ordinal);
        return colon > 0 ? line.Text[..colon] : null;
    }

    /// <summary>The line as the list shows it: its words, then what it is, in the A350 and A380 windows' words.</summary>
    public static string Shown(G1000Line line)
    {
        string kind = line.Kind switch
        {
            G1000Kind.Text => line.State == "heading" ? "heading" : "",
            G1000Kind.Combo => "combo box, collapsed",
            G1000Kind.Edit or G1000Kind.Number or G1000Kind.Digits or G1000Kind.Blank or G1000Kind.Baro or G1000Kind.Xpdr => "edit",
            G1000Kind.RadioStandby => line.State == "tuning" ? "tuning, edit" : "edit",
            G1000Kind.RadioActive => "swap, button",
            G1000Kind.Spin => "spin button",
            G1000Kind.Item => line.Current ? "list item, selected" : "list item",
            G1000Kind.Check => line.State.Length > 0 ? "check box, " + line.State : "check box",
            _ => "button"
        };
        return line.Text + (kind.Length > 0 ? ", " + kind : "") + (line.Dim ? ", dimmed" : "");
    }

    /// <summary>"Activate, softkey 5", "Traffic, on, softkey 3"; a key the display leaves unlabelled is "blank, softkey 6".</summary>
    public static string Shown(G1000Softkey key) =>
        FormattableString.Invariant($"{(key.Label.Length > 0 ? key.Label : "blank")}{Light(key)}, softkey {key.Number}") + (key.Dim ? ", dimmed" : "");

    /// <summary>", on" or ", off" for a key with a light, else nothing.</summary>
    private static string Light(G1000Softkey key) => key.Lit switch { true => ", on", false => ", off", null => "" };

    /// <summary>What a press did to the softkeys, or "" for nothing: a new row is read whole; on the same row only the keys whose
    /// light changed are, "Terrain, on; Topo, off". Between semicolons, as a label can hold a comma.</summary>
    public static string SoftkeyNews(IReadOnlyList<G1000Softkey> before, IReadOnlyList<G1000Softkey> now)
    {
        if (before.SequenceEqual(now)) return "";
        bool sameRow = before.Select(k => k with { Lit = null }).SequenceEqual(now.Select(k => k with { Lit = null }));
        var said = now.Where((k, i) => k.Label.Length > 0 && !(sameRow && k == before[i]))
            .Select(k => k.Label + Light(k) + (k.Dim ? ", dimmed" : "")).ToList();
        return (sameRow ? "" : "Softkeys now: ") + (said.Count > 0 ? string.Join("; ", said) : "all blank");
    }
}
