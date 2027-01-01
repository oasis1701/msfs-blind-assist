using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using MSFSBlindAssist.Aircraft.Citation680;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// Which announced lights the CAS has a message for ([C680-47]), generated: tools/c680-gen/enumerate-cas.js lists every
/// message the vendor plugin registers, and each announced light whose words name one must be paired with it
/// (<c>SaidByCas</c>), or be listed in <see cref="NotAPair"/> with the reason the two say different things. Found by the
/// live check of 2026-12-06 (21c): the Second Bag Bottle light and the SEC BAG BOTTLE caution came and went together.
/// </summary>
public class C680AnnounceCasPairsTests
{
    /// <summary>A CAS message as the plugin registers it.</summary>
    public sealed record CasMessage(string Message, IReadOnlyList<string> Suffixes);

    /// <summary>
    /// Candidates that are not the same condition, each with why (checked in SovereignMfdPlugins.js 1.0.7, each message's
    /// <c>bind</c>): pairing them would silence a light for a message that says something else.
    /// </summary>
    public static readonly IReadOnlyDictionary<(string lamp, string message), string> NotAPair = new Dictionary<(string, string), string>
    {
        // bound to the GEA's EMER_LIGHT_NOT_ARMED discrete: the switch not at Arm; the light is the lights burning.
        [("C680_EMER_LTS_ON", "EMER LIGHTS OFF")] = "posted for the switch not armed, while the row says whether the emergency lights are on",
        // APU ON is the APU running; the row is the APU generator on line (LINE CONNECTION ON:639, MSFS 2024).
        [("C680_APU_GEN_ON", "APU ON")] = "posted for the APU running, while the row says whether the APU generator is on line",
    };

    // Words the plugin and the definition write differently.
    private static readonly Dictionary<string, string> Synonyms = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ENG"] = "ENGINE", ["BAG"] = "BAGGAGE", ["SEC"] = "SECOND", ["LEFT"] = "L", ["LH"] = "L", ["RIGHT"] = "R", ["RH"] = "R",
        ["EMER"] = "EMERGENCY", ["LIGHTS"] = "LIGHT", ["LTS"] = "LIGHT", ["EXT"] = "EXTERNAL", ["PWR"] = "POWER",
        ["GEN"] = "GENERATOR", ["GENS"] = "GENERATOR", ["PARKING"] = "PARK", ["HYD"] = "HYDRAULIC", ["XFEED"] = "CROSSFEED",
    };

    // A message's state words: its condition is the rest when the rest is specific (two words or more).
    private static readonly HashSet<string> StateWords = new(StringComparer.OrdinalIgnoreCase) { "ON", "OFF", "OPEN", "CLOSED", "LOW", "HIGH" };

    private static HashSet<string> Words(string s)
        => Regex.Split(s.ToUpperInvariant(), "[^A-Z0-9]+").Where(w => w.Length > 0).Select(w => Synonyms.TryGetValue(w, out var n) ? n : w).ToHashSet();

    private static readonly string[] Sides = { "L", "R", "1", "2" };

    /// <summary>
    /// The messages an announced light's words name: every significant word of the message (all of it when only one is
    /// left without its state word) is in the light's name or its variable's name; a message with suffixes
    /// names the light's side (L/R, or 1/2 from the L:var). Pure.
    /// </summary>
    public static IEnumerable<(string message, string? suffix)> Candidates(SimVarDefinition light, IEnumerable<CasMessage> cas)
    {
        var words = Words(light.DisplayName);
        words.UnionWith(Words(light.Name));
        foreach (var m in cas)
        {
            var need = Words(m.Message);
            var condition = need.Where(w => !StateWords.Contains(w)).ToHashSet();
            if (condition.Count >= 2) need = condition;
            if (!need.IsSubsetOf(words)) continue;
            if (m.Suffixes.Count == 0) { yield return (m.Message, null); continue; }
            foreach (var s in m.Suffixes)
                if (words.Contains(s) && Sides.Contains(s, StringComparer.OrdinalIgnoreCase)) yield return (m.Message, s);
        }
    }

    /// <summary>The definition's announced lights and states: a two-state status row that speaks.</summary>
    private static IEnumerable<KeyValuePair<string, SimVarDefinition>> AnnouncedLights(Dictionary<string, SimVarDefinition> vars)
        => vars.Where(kv => kv.Value.IsAnnounced && kv.Value.UpdateFrequency == UpdateFrequency.Continuous
                            && kv.Value.RenderAsReadOnlyStatus && kv.Value.ValueDescriptions.Count == 2
                            && !SkywardC680Definition.SilentCachedReadoutKeys.Contains(kv.Key));

    public static List<CasMessage> Parse(string jsonLines)
        => jsonLines.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(l => JsonDocument.Parse(l).RootElement)
            .Select(e => new CasMessage(e.GetProperty("message").GetString()!,
                e.GetProperty("suffixes").EnumerateArray().Select(s => s.GetString()!).ToList()))
            .ToList();

    [Fact]
    public void TheMatcherFindsTheLivePairsAndNotTheirNeighbours()
    {
        var cas = new List<CasMessage>
        {
            new("ENGINE FIRE", new[] { "L", "R" }), new("FIRE DETECT FAIL", new[] { "L", "R" }), new("SEC BAG BOTTLE", Array.Empty<string>()),
            new("BAGGAGE FIRE", Array.Empty<string>()), new("APU FIRE", Array.Empty<string>()), new("APU FIRE DETECT FAIL", Array.Empty<string>()),
            new("APU ON", Array.Empty<string>()), new("BUS TIE CLOSED", Array.Empty<string>()),
        };
        var vars = new SkywardC680Definition().GetVariables();
        Assert.Equal(new[] { ("ENGINE FIRE", (string?)"L") }, Candidates(vars["C680_FIRE_L_LIT"], cas));
        Assert.Equal(new[] { ("ENGINE FIRE", (string?)"R") }, Candidates(vars["C680_FIRE_R_LIT"], cas));
        Assert.Equal(new[] { ("SEC BAG BOTTLE", (string?)null) }, Candidates(vars["C680_BAG_BOTTLE_LIT"], cas));
        Assert.Equal(new[] { ("APU FIRE", (string?)null) }, Candidates(vars["C680_FIRE_APU_LIT"], cas));   // not APU ON: one word alone
        Assert.Equal(new[] { ("BUS TIE CLOSED", (string?)null) }, Candidates(vars["C680_BUS_TIE_LIGHT"], cas));
    }

    /// <summary>The installed package's CAS list against the definition: every candidate pair is declared or explained.</summary>
    [Fact]
    public void EveryAnnouncedLightTheCasHasAMessageForIsPaired()
    {
        if (RunGenerator() is not { } output) return;   // only where the aircraft and node are installed
        var cas = Parse(output);
        Assert.Contains(cas, m => m.Message == "ENGINE FIRE" && m.Suffixes.SequenceEqual(new[] { "L", "R" }));

        var paired = SkywardC680Definition.CasVoicedLampKeys;
        var vars = new SkywardC680Definition().GetVariables();
        var problems = new List<string>();
        foreach (var (key, light) in AnnouncedLights(vars))
            foreach (var (message, suffix) in Candidates(light, cas))
            {
                if (NotAPair.ContainsKey((key, message))) continue;
                if (!paired.TryGetValue(key, out var p) || p.message != message || p.suffix != suffix)
                    problems.Add($"{key} ({light.DisplayName}) matches CAS \"{message}{(suffix == null ? "" : " " + suffix)}\": pair it (SaidByCas) or explain it in NotAPair");
            }
        // And every declared pair names a message the plugin registers.
        foreach (var (key, p) in paired)
            if (!cas.Any(m => m.Message == p.message && (p.suffix == null ? m.Suffixes.Count == 0 : m.Suffixes.Contains(p.suffix))))
                problems.Add($"{key} is paired with \"{p.message}\", which the plugin does not register");
        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    private static string? RunGenerator()
    {
        string generator = FindRepoFile(Path.Combine("tools", "c680-gen", "enumerate-cas.js"));
        if (generator.Length == 0) return null;
        var psi = new ProcessStartInfo("node", $"\"{generator}\"") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        Process? p;
        try { p = Process.Start(psi); } catch (System.ComponentModel.Win32Exception) { return null; }   // no node on this machine
        if (p == null) return null;
        using var proc = p;
        var errTask = proc.StandardError.ReadToEndAsync();
        string output = proc.StandardOutput.ReadToEnd(); proc.WaitForExit(); errTask.Wait();
        if (proc.ExitCode == 2) return null;   // the package is not installed here
        Assert.True(proc.ExitCode == 0, "enumerate-cas.js failed: " + errTask.Result);
        return output;
    }

    private static string FindRepoFile(string relative)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            string candidate = Path.Combine(dir.FullName, relative);
            if (File.Exists(candidate)) return candidate;
            dir = dir.Parent;
        }
        return "";
    }
}
