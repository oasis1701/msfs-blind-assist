using System.Text.RegularExpressions;
using MSFSBlindAssist.Aircraft.Citation680;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// [C680-24]: every C680 calculator write goes through the unique path. MobiFlight drops a write byte-identical to
/// the one before it ([VAR-4], [SIM-17]), so a second press of the same button in a row, or the same pick after the
/// switch was moved in the cockpit, would otherwise do nothing.
/// </summary>
public class C680WritePathTests
{
    private static readonly Dictionary<string, SimVarDefinition> Vars = new SkywardC680Definition().GetVariables();

    /// <summary>The C680 code that writes: the definition's folder and its windows.</summary>
    private static IEnumerable<string> C680SourceFiles()
    {
        string root = Bbs757SeamsTests.RepoRoot();
        foreach (string dir in new[] { "MSFSBlindAssist/Aircraft/Citation680", "MSFSBlindAssist/Forms/Citation680" })
            foreach (string f in Directory.EnumerateFiles(Path.Combine(root, dir), "*.cs"))
                yield return f;
    }

    // ExecuteCalculatorCodeUnique( does not match: the name runs on before its parenthesis.
    private static readonly Regex PlainCalculatorCall = new(@"\bExecuteCalculatorCode\(", RegexOptions.Compiled);

    [Fact]
    public void NoC680CodeWritesThroughThePlainCalculatorPath()
    {
        var offenders = C680SourceFiles()
            .SelectMany(f => File.ReadAllLines(f).Select((line, i) => (File: Path.GetFileName(f), Line: i + 1, Text: line)))
            .Where(x => !x.Text.TrimStart().StartsWith("//", StringComparison.Ordinal) && PlainCalculatorCall.IsMatch(x.Text))
            .Select(x => $"{x.File}:{x.Line}")
            .ToList();
        Assert.True(offenders.Count == 0, "Plain ExecuteCalculatorCode in C680 code (use ExecuteCalculatorCodeUnique): "
            + string.Join(", ", offenders));
    }

    /// <summary>
    /// Generated from the definition: a momentary button is valueless (every press writes the same thing), so it is
    /// never a plain value write (its 0 or 1 would say nothing of the press).
    /// </summary>
    [Fact]
    public void NoMomentaryButtonIsAPlainLVarWrite()
    {
        var buttons = Vars.Where(kv => kv.Value.IsMomentary).Select(kv => kv.Key).ToList();
        Assert.NotEmpty(buttons);
        Assert.DoesNotContain(buttons, C680Commands.PlainLVarKeys.Contains);
    }

    [Fact]
    public void APulsePressesAndReleasesTheLVarByCalculator()
        => Assert.Equal(new[] { new C680Command("1 (>L:FADEC_RESET_L)"), new C680Command("0 (>L:FADEC_RESET_L)", 600) },
                        C680Commands.For("C680_FADEC_RESET_L", 1, C680Sim.Fs2024));

    // Any SimConnect write: an L:var or SimVar set, a calculator string, an event, a raw MobiFlight command.
    private static readonly Regex AnyWriteCall =
        new(@"\.(SetLVar|SetSimVar|ExecuteCalculatorCode\w*|SendEvent\w*|TransmitClientEvent\w*|SendMFCommand|Send\w*Pmdg\w*)\(", RegexOptions.Compiled);

    /// <summary>
    /// The only C680 lines allowed to write, each with the number of times it does: the definition's executor
    /// (<c>Send</c>: what <c>C680Commands</c> built, at once or after its delay), and the switch mirror, which copies
    /// B:-only switch positions into L:vars to READ them ([C680-3]), not a control.
    /// </summary>
    private static readonly (string File, string Marker, int Count)[] WriteExemptions =
    {
        ("SkywardC680Definition.cs", "ExecuteCalculatorCodeUnique(c.Code)", 2),
        ("SkywardC680Definition.Cas.cs", "ExecuteCalculatorCodeUnique(part)", 1)
    };

    /// <summary>
    /// [C680-1]: every C680 control writes what <c>C680Commands</c> builds, sent from one place. A write call anywhere
    /// else in the C680 code (a panel handler, a hotkey, a window) fails here; a listed exemption that stops matching does too.
    /// </summary>
    [Fact]
    public void OnlyTheExecutorAndTheMirrorWrite()
    {
        var calls = C680SourceFiles()
            .SelectMany(f => File.ReadAllLines(f).Select((line, i) => (File: Path.GetFileName(f), Line: i + 1, Text: line)))
            .Where(x => !x.Text.TrimStart().StartsWith("//", StringComparison.Ordinal) && !x.Text.TrimStart().StartsWith("///", StringComparison.Ordinal))
            .SelectMany(x => AnyWriteCall.Matches(x.Text).Select(_ => x))
            .ToList();
        var offenders = calls.Where(x => !WriteExemptions.Any(e => e.File == x.File && x.Text.Contains(e.Marker, StringComparison.Ordinal)))
            .Select(x => $"{x.File}:{x.Line}").ToList();
        Assert.True(offenders.Count == 0, "C680 code writes outside C680Commands' executor: " + string.Join(", ", offenders));
        foreach (var e in WriteExemptions)
            Assert.True(calls.Count(x => x.File == e.File && x.Text.Contains(e.Marker, StringComparison.Ordinal)) == e.Count,
                $"exemption {e.File} \"{e.Marker}\" no longer matches {e.Count} call(s)");
    }
}
