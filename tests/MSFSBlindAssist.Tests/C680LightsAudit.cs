using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using MSFSBlindAssist.Aircraft.Citation680;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Tests;

/// <summary>One lit segment tools/c680-gen/enumerate-lights.js found: an emissive or visibility code and what it reads.</summary>
public sealed record C680LitSegment(string Node, string Param, string Code, IReadOnlyList<string> Vars, string Template, string Tooltip, IReadOnlyList<string> PluginVars)
{
    public bool IsVisibility => Param.Contains("VISIBILITY", StringComparison.Ordinal);
}

/// <summary>An Asobo composite (AP mode buttons, ELT) whose own lamp comes from includes the package does not ship.</summary>
public sealed record C680AsoboLamp(string Node, string Template, string Tooltip);

public enum C680LightStatus { Spoken, ReadableOnly, Missing }

/// <summary>How the definition reads one variable a light reads: its keys, directly or through a C680SwitchMirror L:var.</summary>
public sealed record C680VarCoverage(string Var, IReadOnlyList<string> Keys, bool Spoken, string? Mirror);

public sealed record C680Light(string Node, IReadOnlyList<string> Vars, IReadOnlyList<C680VarCoverage> Coverage, C680LightStatus Status,
    string? ButtonKey, string? Note, string Panel, IReadOnlyList<string> PluginVars, string Tooltip);

/// <summary>
/// The audit of the Sovereign+ cockpit lights against the definition: each lit segment from the model is
/// spoken (every variable it reads is in the definition as Continuous and announced, directly or through a
/// <see cref="C680SwitchMirror"/> copy), readable only, or missing. Built from the definition's own
/// <c>GetVariables()</c>, panels and mirror code at run time.
/// </summary>
public static class C680LightsAudit
{
    /// <summary>
    /// Factors every legend multiplies by and none distinguishes: the annunciator test, the indicator dimmer,
    /// the panel power circuit, and the panel backlight dimmer (C680 audit brief, 2026-12-04).
    /// </summary>
    public static readonly IReadOnlySet<string> CommonFactors = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "L:SW_SOV_TEST_ANNUNCIATOR", "L:SW_SOV_LIGHT_PANEL_INDICATOR", "A:CIRCUIT ON:98", "L:SW_SOV_LIGHT_PANEL_BACKLIGHT",
    };

    private static readonly Regex VarRef = new(@"\(([ALBO]):([^,)]+?)(?:,\s*[^)]*)?\)", RegexOptions.Compiled);
    private static readonly Regex MirrorWrite = new(@"\(>L:([^,)]+)[^)]*\)", RegexOptions.Compiled);

    /// <summary>Reads the generator's JSON lines.</summary>
    public static (List<C680LitSegment> Segments, List<C680AsoboLamp> Asobo) Parse(string jsonLines)
    {
        var segments = new List<C680LitSegment>();
        var asobo = new List<C680AsoboLamp>();
        foreach (var raw in jsonLines.Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0) continue;
            using var doc = JsonDocument.Parse(line);
            var e = doc.RootElement;
            string S(string name) => e.TryGetProperty(name, out var p) ? p.GetString() ?? "" : "";
            List<string> L(string name) => e.TryGetProperty(name, out var p) ? p.EnumerateArray().Select(x => x.GetString() ?? "").ToList() : new();
            if (S("kind") == "asobo") asobo.Add(new C680AsoboLamp(S("node"), S("template"), S("tooltip")));
            else segments.Add(new C680LitSegment(S("node"), S("param"), S("code"), L("vars"), S("template"), S("tooltip"), L("jsWritten")));
        }
        return (segments, asobo);
    }

    /// <summary>The prefixed name a definition variable reads ("L:NAME", "A:NAME:n", "B:NAME"), or null for one that reads nothing.</summary>
    public static string? QualifiedName(SimVarDefinition d) => d.Type switch
    {
        SimVarType.LVar => d.Name.StartsWith("L:", StringComparison.OrdinalIgnoreCase) ? d.Name : "L:" + d.Name,
        SimVarType.SimVar => "A:" + d.Name,
        SimVarType.InputEvent => d.Name.StartsWith("B:", StringComparison.OrdinalIgnoreCase) ? d.Name : "B:" + d.Name,
        _ => null,
    };

    /// <summary>A variable that speaks when it changes: in the continuous batch, announced, and not a silenced cache.</summary>
    public static bool IsSpoken(string key, SimVarDefinition d, IReadOnlyCollection<string> silentCaches)
        => d.UpdateFrequency == UpdateFrequency.Continuous && d.IsAnnounced && !silentCaches.Contains(key);

    /// <summary>Each variable a mirror string copies, mapped to the L:vars it is copied into.</summary>
    public static Dictionary<string, HashSet<string>> MirrorAliases(IEnumerable<string> mirrorCodes)
    {
        var aliases = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (string code in mirrorCodes)
        {
            int start = 0;
            foreach (Match w in MirrorWrite.Matches(code))
            {
                string chunk = code[start..w.Index];
                start = w.Index + w.Length;
                foreach (Match r in VarRef.Matches(chunk))
                {
                    string v = r.Groups[1].Value + ":" + r.Groups[2].Value.Trim();
                    if (!aliases.TryGetValue(v, out var set)) aliases[v] = set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    set.Add("L:" + w.Groups[1].Value.Trim());
                }
            }
        }
        return aliases;
    }

    /// <summary>
    /// Groups the segments into lights (one per lit node), drops the common factors, and classifies each.
    /// <paramref name="surface"/> maps a model control node to the definition key that drives it; a light
    /// whose node starts with a control node is that control's lamp. <paramref name="panelOf"/> names the
    /// panel a key sits on.
    /// </summary>
    public static List<C680Light> Classify(IEnumerable<C680LitSegment> segments, IReadOnlyDictionary<string, SimVarDefinition> vars,
        IReadOnlyCollection<string> silentCaches, IReadOnlyDictionary<string, HashSet<string>> mirrorAliases,
        IReadOnlyDictionary<string, string> surface, Func<string, string?> panelOf)
    {
        var byName = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, d) in vars)
        {
            string? q = QualifiedName(d);
            if (q == null) continue;
            if (!byName.TryGetValue(q, out var list)) byName[q] = list = new List<string>();
            list.Add(key);
        }
        bool Spoken(string key) => IsSpoken(key, vars[key], silentCaches);

        // A visibility code is a lamp only beside an emissive one on the same node; alone it shows or hides a model part.
        var all = segments.ToList();
        var emissive = all.Where(s => !s.IsVisibility).Select(s => s.Node).ToHashSet(StringComparer.Ordinal);
        var lights = new List<C680Light>();
        foreach (var group in all.Where(s => emissive.Contains(s.Node)).GroupBy(s => s.Node, StringComparer.Ordinal))
        {
            var lightVars = group.SelectMany(s => s.Vars).Where(v => !CommonFactors.Contains(v)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (lightVars.Count == 0) continue;

            var coverage = new List<C680VarCoverage>();
            foreach (string v in lightVars)
            {
                var direct = byName.TryGetValue(v, out var k) ? k : new List<string>();
                string? via = null;
                var keys = new List<string>(direct);
                if (keys.Count == 0 && mirrorAliases.TryGetValue(v, out var targets))
                    foreach (string t in targets)
                        if (byName.TryGetValue(t, out var mk)) { keys.AddRange(mk); via = t; }
                coverage.Add(new C680VarCoverage(v, keys, keys.Any(Spoken), via));
            }
            var status = coverage.All(c => c.Spoken) ? C680LightStatus.Spoken
                : coverage.All(c => c.Keys.Count > 0) ? C680LightStatus.ReadableOnly : C680LightStatus.Missing;

            string node = group.Key;
            string? button = surface.Keys.Where(c => node == c || node.StartsWith(c + "_", StringComparison.Ordinal) || node.StartsWith(c + " ", StringComparison.Ordinal))
                .OrderByDescending(c => c.Length).Select(c => surface[c]).FirstOrDefault();
            string? note = null;
            if (button != null && vars.TryGetValue(button, out var bd) && Spoken(button) && QualifiedName(bd) is string bq
                && !lightVars.Contains(bq, StringComparer.OrdinalIgnoreCase)
                && !coverage.Any(c => c.Keys.Contains(button)))
                note = $"the button {button} speaks {bq}; the lamp reads {string.Join(", ", lightVars)}";

            string panel = coverage.SelectMany(c => c.Keys).Select(panelOf).FirstOrDefault(p => p != null)
                ?? (button != null ? panelOf(button) : null) ?? "No BA panel";
            lights.Add(new C680Light(node, lightVars, coverage, status, button, note, panel,
                group.SelectMany(s => s.PluginVars).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
                group.Select(s => s.Tooltip).FirstOrDefault(t => t.Length > 0) ?? ""));
        }
        return lights;
    }

    /// <summary>Section and panel ("Left Tilt, Electrical") of every key the definition's panels hold.</summary>
    public static Func<string, string?> PanelIndex(Dictionary<string, List<string>> structure, Dictionary<string, List<string>> controls)
    {
        var sectionOf = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (section, panels) in structure) foreach (string p in panels) sectionOf.TryAdd(p, section);
        var index = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (panel, keys) in controls)
            foreach (string k in keys)
                index.TryAdd(k, sectionOf.TryGetValue(panel, out var s) ? s + ", " + panel : panel);
        return k => index.TryGetValue(k, out var p) ? p : null;
    }

    private static string Describe(C680Light l, IReadOnlyDictionary<string, SimVarDefinition> vars)
    {
        string lit = string.Join(", ", l.Vars.Select(v => l.PluginVars.Contains(v, StringComparer.OrdinalIgnoreCase) ? v + " (set by the vendor plugin)" : v));
        var keyText = l.Coverage.Where(c => c.Keys.Count > 0)
            .Select(c => string.Join(" or ", c.Keys.Select(k => k + (vars[k].IsAnnounced && vars[k].UpdateFrequency == UpdateFrequency.Continuous ? "" : " (on request)")))
                         + (c.Mirror != null ? $" through the mirror {c.Mirror}" : ""))
            .Distinct(StringComparer.Ordinal).ToList();
        string ba = keyText.Count > 0 ? string.Join("; ", keyText) : "none";
        var unread = l.Coverage.Where(c => c.Keys.Count == 0).Select(c => c.Var).ToList();
        string status = l.Status switch
        {
            C680LightStatus.Spoken => "spoken",
            C680LightStatus.ReadableOnly => "readable only",
            _ => unread.Count == l.Vars.Count ? "missing" : "missing, BA does not read " + string.Join(", ", unread),
        };
        string name = l.Tooltip.Length > 0 ? $"{l.Node} ({l.Tooltip})" : l.Node;
        return $"- {name}. Lit by: {lit}. BA key: {ba}. Control: {l.ButtonKey ?? "none"}. Status: {status}." + (l.Note != null ? $" Note: {l.Note}." : "");
    }

    /// <summary>The audit as plain lines for a screen reader: no tables, one light per line, grouped by status then panel.</summary>
    public static string Report(List<C680Light> lights, List<C680AsoboLamp> asobo, List<C680LitSegment> segments,
        IReadOnlyDictionary<string, SimVarDefinition> vars, string package, string generated)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# C680 lights audit");
        sb.AppendLine();
        sb.AppendLine($"Generated {generated} from {package} by tools/c680-gen/enumerate-lights.js and C680LightsAuditTests (set C680_LIGHTS_AUDIT_OUT to write it).");
        sb.AppendLine("Each light is one lit node of the model. Lit by: the variables its emissive or visibility code reads, without the annunciator test, the indicator and backlight dimmers and the panel power circuit 98.");
        sb.AppendLine("Spoken: every one of those variables is in the definition as Continuous and announced. Readable only: the definition reads them all, at least one only on request. Missing: BA reads none, or not all.");
        sb.AppendLine();
        foreach (var st in new[] { C680LightStatus.Missing, C680LightStatus.ReadableOnly, C680LightStatus.Spoken })
            sb.AppendLine($"{st switch { C680LightStatus.Spoken => "Spoken", C680LightStatus.ReadableOnly => "Readable only", _ => "Missing" }}: {lights.Count(l => l.Status == st)} lights.");
        var missing = lights.Where(l => l.Status == C680LightStatus.Missing).ToList();
        sb.AppendLine($"Of the missing, {missing.Count(l => l.ButtonKey != null || l.Coverage.Any(c => c.Keys.Count > 0))} sit on a BA control or are partly read; {missing.Count(l => l.ButtonKey == null && l.Coverage.All(c => c.Keys.Count == 0))} have neither (cabin, screen and floor lighting among them).");
        sb.AppendLine($"Unchecked Asobo templates: {asobo.Count}.");
        sb.AppendLine($"Lights that differ from their button: {lights.Count(l => l.Note != null)}.");

        foreach (var st in new[] { C680LightStatus.Missing, C680LightStatus.ReadableOnly, C680LightStatus.Spoken })
        {
            sb.AppendLine();
            sb.AppendLine("## " + st switch { C680LightStatus.Spoken => "Spoken", C680LightStatus.ReadableOnly => "Readable only", _ => "Missing" });
            foreach (var panel in lights.Where(l => l.Status == st).GroupBy(l => l.Panel).OrderBy(g => g.Key, StringComparer.Ordinal))
            {
                sb.AppendLine();
                sb.AppendLine("### " + panel.Key);
                foreach (var l in panel.OrderBy(l => l.Node, StringComparer.Ordinal)) sb.AppendLine(Describe(l, vars));
            }
        }

        sb.AppendLine();
        sb.AppendLine("## Unchecked: Asobo templates");
        sb.AppendLine("Their lamp code is in Asobo's own includes, which the package does not ship.");
        foreach (var a in asobo.OrderBy(a => a.Node, StringComparer.Ordinal)) sb.AppendLine($"- {a.Node}: {a.Template}.");

        var lit = lights.Select(l => l.Node).ToHashSet(StringComparer.Ordinal);
        var emissiveNodes = segments.Where(s => !s.IsVisibility).Select(s => s.Node).ToHashSet(StringComparer.Ordinal);
        var commonOnly = segments.Where(s => !s.IsVisibility && !lit.Contains(s.Node)).Select(s => s.Node).Distinct().OrderBy(n => n, StringComparer.Ordinal).ToList();
        var visibilityOnly = segments.Where(s => s.IsVisibility && !emissiveNodes.Contains(s.Node)).Select(s => s.Node).Distinct().OrderBy(n => n, StringComparer.Ordinal).ToList();
        sb.AppendLine();
        sb.AppendLine("## Not audited");
        sb.AppendLine($"Panel backlighting and power only, {commonOnly.Count} nodes (they read nothing but the common factors): {string.Join(", ", commonOnly)}.");
        sb.AppendLine($"Model parts shown or hidden, {visibilityOnly.Count} nodes (a visibility code with no emissive code on the node): {string.Join(", ", visibilityOnly)}.");
        return sb.ToString();
    }
}
