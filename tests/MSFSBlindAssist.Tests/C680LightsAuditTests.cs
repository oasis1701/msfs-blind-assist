using System.Diagnostics;
using MSFSBlindAssist.Aircraft.Citation680;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The C680 lights audit (<see cref="C680LightsAudit"/>): how a lit segment is classified against the
/// definition's variables, and, where the aircraft is installed, the audit of the real package. Set
/// C680_LIGHTS_AUDIT_OUT to a file path to have that test write the report there.
/// </summary>
public class C680LightsAuditTests
{
    private static SimVarDefinition Lamp(string name, bool spoken, SimVarType type = SimVarType.LVar) => new()
    {
        Name = name, Type = type,
        UpdateFrequency = spoken ? UpdateFrequency.Continuous : UpdateFrequency.OnRequest, IsAnnounced = spoken,
    };

    private static C680LitSegment Seg(string node, params string[] vars)
        => new(node, "EMISSIVE_CODE", string.Join(" ", vars.Select(v => $"({v}, Bool)")), vars, "ASOBO_GT_Material_Emissive_Code", "", Array.Empty<string>());

    private static List<C680Light> Classify(IEnumerable<C680LitSegment> segs, Dictionary<string, SimVarDefinition> vars,
        Dictionary<string, string>? surface = null, IEnumerable<string>? mirror = null, IReadOnlyCollection<string>? silent = null)
        => C680LightsAudit.Classify(segs, vars, silent ?? Array.Empty<string>(), C680LightsAudit.MirrorAliases(mirror ?? Array.Empty<string>()),
            surface ?? new Dictionary<string, string>(), _ => null);

    [Fact]
    public void CommonFactorsDoNotDecideTheStatus()
    {
        var vars = new Dictionary<string, SimVarDefinition> { ["K_LAMP"] = Lamp("SW_SOV_X_EMIS", spoken: true) };
        var light = Assert.Single(Classify(new[] { Seg("X_SEQ1", "L:SW_SOV_TEST_ANNUNCIATOR", "L:SW_SOV_X_EMIS", "L:SW_SOV_LIGHT_PANEL_INDICATOR", "A:CIRCUIT ON:98") }, vars));
        Assert.Equal(C680LightStatus.Spoken, light.Status);
        Assert.Equal(new[] { "L:SW_SOV_X_EMIS" }, light.Vars);
    }

    [Fact]
    public void ALightReadingOnlyCommonFactorsIsNotALight()
        => Assert.Empty(Classify(new[] { Seg("BACKLIGHT", "L:SW_SOV_LIGHT_PANEL_BACKLIGHT", "A:CIRCUIT ON:98") }, new()));

    [Fact]
    public void SpokenReadableAndMissingFollowTheDefinition()
    {
        var vars = new Dictionary<string, SimVarDefinition>
        {
            ["K_SPOKEN"] = Lamp("SPOKEN_LT", spoken: true),
            ["K_READ"] = Lamp("READ_LT", spoken: false),
            ["K_SIM"] = Lamp("GENERAL ENG STARTER:1", spoken: true, SimVarType.SimVar),
        };
        var lights = Classify(new[]
        {
            Seg("A", "L:SPOKEN_LT"), Seg("B", "L:READ_LT"), Seg("C", "L:NOBODY"), Seg("D", "L:SPOKEN_LT", "L:NOBODY"),
            Seg("E", "A:GENERAL ENG STARTER:1"), Seg("F", "L:SPOKEN_LT", "L:READ_LT"),
        }, vars).ToDictionary(l => l.Node);
        Assert.Equal(C680LightStatus.Spoken, lights["A"].Status);
        Assert.Equal(C680LightStatus.ReadableOnly, lights["B"].Status);
        Assert.Equal(C680LightStatus.Missing, lights["C"].Status);
        Assert.Equal(C680LightStatus.Missing, lights["D"].Status);
        Assert.Equal(C680LightStatus.Spoken, lights["E"].Status);
        Assert.Equal(C680LightStatus.ReadableOnly, lights["F"].Status);
    }

    [Fact]
    public void ASilencedCacheIsNotSpoken()
    {
        var vars = new Dictionary<string, SimVarDefinition> { ["K_CACHE"] = Lamp("CACHED_LT", spoken: true) };
        var light = Assert.Single(Classify(new[] { Seg("A", "L:CACHED_LT") }, vars, silent: new[] { "K_CACHE" }));
        Assert.Equal(C680LightStatus.ReadableOnly, light.Status);
    }

    [Fact]
    public void TheSwitchMirrorCoversWhatItCopies()
    {
        // The master caution lamp reads two stock variables the mirror folds into one L:var.
        var vars = new Dictionary<string, SimVarDefinition> { ["K_MC"] = Lamp(C680SwitchMirror.MasterCaut, spoken: true) };
        var light = Assert.Single(Classify(new[] { Seg("SAFETY_Push_Caution_1", "A:MASTER CAUTION ACTIVE", "A:MASTER CAUTION ACKNOWLEDGED") },
            vars, mirror: Enum.GetValues<C680Sim>().Select(C680SwitchMirror.CodeFor)));
        Assert.Equal(C680LightStatus.Spoken, light.Status);
        Assert.All(light.Coverage, c => Assert.Equal("L:" + C680SwitchMirror.MasterCaut, c.Mirror));
    }

    [Fact]
    public void AButtonThatSpeaksAnotherVariableIsNoted()
    {
        var vars = new Dictionary<string, SimVarDefinition>
        {
            ["K_BTN"] = Lamp("SW_SOV_ELEC_ELEC_L", spoken: true),
            ["K_LAMP"] = Lamp("SW_SOV_ELEC_ELEC_L_EMIS", spoken: false),
        };
        var surface = new Dictionary<string, string> { ["ELECTRICAL_Switch_Connection_ELEC_1"] = "K_BTN" };
        var light = Assert.Single(Classify(new[] { Seg("ELECTRICAL_Switch_Connection_ELEC_1_SEQ1", "L:SW_SOV_ELEC_ELEC_L_EMIS") }, vars, surface));
        Assert.Equal("K_BTN", light.ButtonKey);
        Assert.Contains("speaks L:SW_SOV_ELEC_ELEC_L;", light.Note);
        Assert.Equal(C680LightStatus.ReadableOnly, light.Status);
    }

    [Fact]
    public void AButtonThatSpeaksItsOwnLampIsNotNoted()
    {
        var vars = new Dictionary<string, SimVarDefinition> { ["K_BTN"] = Lamp("SW_SOV_AI_PITOT_L", spoken: true) };
        var surface = new Dictionary<string, string> { ["DEICE_Push_Pitot_L"] = "K_BTN" };
        var light = Assert.Single(Classify(new[] { Seg("DEICE_Push_Pitot_L_SEQ1", "L:SW_SOV_AI_PITOT_L") }, vars, surface));
        Assert.Null(light.Note);
    }

    [Fact]
    public void AVisibilityCodeAloneIsAModelPartNotALight()
    {
        var vis = new C680LitSegment("Static_Wing_L_1", "VISIBILITY_CODE", "(L:Static_Wing_L_1)", new[] { "L:Static_Wing_L_1" }, "ASOBO_GT_Visibility_Code", "", Array.Empty<string>());
        Assert.Empty(Classify(new[] { vis }, new()));
    }

    [Fact]
    public void ParsesTheGeneratorsLines()
    {
        var (segs, asobo) = C680LightsAudit.Parse(
            "{\"kind\":\"lit\",\"node\":\"N\",\"param\":\"SEQ1_EMISSIVE_CODE\",\"code\":\"(L:X, Bool)\",\"vars\":[\"L:X\"],\"template\":\"T\",\"tooltip\":\"Tip\",\"jsWritten\":[\"L:X\"]}\n" +
            "{\"kind\":\"asobo\",\"node\":\"SAFETY_Switch_ELT_Indicator\",\"template\":\"ASOBO_SAFETY_Switch_ELT_Template\",\"tooltip\":\"\"}\n");
        var s = Assert.Single(segs);
        Assert.Equal(("N", "SEQ1_EMISSIVE_CODE", "Tip"), (s.Node, s.Param, s.Tooltip));
        Assert.Equal(new[] { "L:X" }, s.PluginVars);
        Assert.Equal("ASOBO_SAFETY_Switch_ELT_Template", Assert.Single(asobo).Template);
    }

    /// <summary>The real audit: the installed package against the real definition. Writes the report when asked.</summary>
    [Fact]
    public void TheInstalledPackageAudits()
    {
        string pkg = Environment.GetEnvironmentVariable("C680_PKG")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Packages", "Microsoft.Limitless_8wekyb3d8bbwe", "LocalCache", "Packages", "Community", "skyward-cessna-citation-c680");
        string generator = FindRepoFile(Path.Combine("tools", "c680-gen", "enumerate-lights.js"));
        if (!Directory.Exists(pkg) || generator.Length == 0) return;   // only where the aircraft is installed

        var psi = new ProcessStartInfo("node", $"\"{generator}\"") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        psi.Environment["C680_PKG"] = pkg;
        Process? p;
        try { p = Process.Start(psi); } catch (System.ComponentModel.Win32Exception) { return; }   // no node on this machine
        if (p == null) return;
        using var proc = p;
        var errTask = proc.StandardError.ReadToEndAsync();
        string output = proc.StandardOutput.ReadToEnd(); proc.WaitForExit(); errTask.Wait();
        Assert.True(proc.ExitCode == 0, "enumerate-lights.js failed: " + errTask.Result);

        var def = new SkywardC680Definition();
        var vars = def.GetVariables();
        var (segments, asobo) = C680LightsAudit.Parse(output);
        var lights = C680LightsAudit.Classify(segments, vars, SkywardC680Definition.SilentCachedReadoutKeys,
            C680LightsAudit.MirrorAliases(Enum.GetValues<C680Sim>().Select(C680SwitchMirror.CodeFor)),
            C680InteractionSurfaceTests.Surface, C680LightsAudit.PanelIndex(def.GetPanelStructure(), def.GetPanelControls()));
        Assert.NotEmpty(lights);
        Assert.Contains(lights, l => l.Status == C680LightStatus.Spoken);

        string? outPath = Environment.GetEnvironmentVariable("C680_LIGHTS_AUDIT_OUT");
        if (!string.IsNullOrEmpty(outPath))
            File.WriteAllText(outPath, C680LightsAudit.Report(lights, asobo, segments, vars, pkg, DateTime.Now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)));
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
