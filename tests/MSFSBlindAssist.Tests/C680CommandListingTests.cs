using System.Globalization;
using System.Text;
using MSFSBlindAssist.Aircraft.Citation680;
using MSFSBlindAssist.Hotkeys;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// [C680-1]: every C680 write is built in <see cref="C680Commands"/>. Each panel control, on each simulator, is pinned as
/// the exact strings it sends for each of its positions, in <c>Fixtures/c680-commands.listing.txt</c>. The key set is
/// generated from the definition's panels (never a typed list), and the values from each row's own positions: its
/// position words, a slider's range, 1 for a button, a fixed sample for a typed field. Rewrite the listing after an
/// intended change by running these tests once with C680_UPDATE_COMMAND_LISTING=1, then read its diff.
/// </summary>
public class C680CommandListingTests
{
    private static readonly SkywardC680Definition Def = new();
    private static readonly Dictionary<string, SimVarDefinition> Vars = Def.GetVariables();
    private static readonly C680Sim[] Sims = { C680Sim.Fs2020, C680Sim.Fs2024 };

    /// <summary>What a typed field is tried with: negative, zero, Mach and inches style, frequencies, a baro, a big altitude.</summary>
    private static readonly double[] TypedSamples = { -1500, -10, 0, 0.78, 29.92, 118.275, 250, 1013.25, 35049 };

    /// <summary>Panel controls that write nothing to the sim, and why.</summary>
    private static readonly Dictionary<string, string> NoWrite = new(StringComparer.Ordinal)
    {
        ["C680_SEAT"] = "a saved MSFSBA setting (which touchscreens and altimeter are the pilot's)",
    };

    private static string? LVarOf(string key) => Vars.TryGetValue(key, out var d) && d.Type == SimVarType.LVar ? d.Name : null;

    /// <summary>
    /// Every control on every panel, as the panels list them (both simulators' keys of a per-simulator control), and the
    /// state rows of the latching pushes (C680Pushes): the panel shows each as its push button, and the First Officer,
    /// the hotkeys and the checklists still set the row to a position.
    /// </summary>
    private static IEnumerable<string> ControlKeys()
        => Def.GetPanelControls().Values.SelectMany(k => k).Concat(C680Pushes.All.SelectMany(C680Pushes.StateRows))
            .Distinct(StringComparer.Ordinal).OrderBy(k => k, StringComparer.Ordinal);

    private static IEnumerable<double> ValuesOf(string key)
    {
        var d = Vars[key];
        if (d.IsMomentary) return new[] { 1.0 };
        if (key.Contains("_SET") && d.UpdateFrequency == UpdateFrequency.Never) return TypedSamples;
        if (d.RenderAsSlider) return new[] { d.SliderMin, Math.Round(d.SliderMax / 3, 4), d.SliderMax };
        if (d.ValueDescriptions is { Count: > 0 } words) return words.Keys.OrderBy(v => v);
        return new[] { 0.0, 1.0 };
    }

    private static string N(double v) => v.ToString("0.####", CultureInfo.InvariantCulture);

    private static string Block(string key, C680Sim sim)
    {
        var sb = new StringBuilder();
        sb.Append("## ").Append(key).Append(" on ").Append(sim).Append('\n');
        foreach (double v in ValuesOf(key))
        {
            var commands = C680Commands.For(key, v, sim, LVarOf);
            sb.Append(N(v)).Append(':');
            if (commands.Count == 0) sb.Append(" (no write)\n");
            else
            {
                sb.Append('\n');
                foreach (var c in commands)
                    sb.Append("  ").Append(c.AfterMs > 0 ? $"+{c.AfterMs.ToString(CultureInfo.InvariantCulture)} ms " : "").Append(c.Code).Append('\n');
            }
        }
        return sb.ToString();
    }

    private static string HotkeyBlock(HotkeyAction action)
        => $"## Hotkey {action}\n" + string.Concat(C680Commands.ForHotkey(action).Select(c => $"  {c.Code}\n"));

    private static IEnumerable<HotkeyAction> WritingHotkeys()
        => Enum.GetValues<HotkeyAction>().Distinct().Where(a => C680Commands.ForHotkey(a).Count > 0).OrderBy(a => a.ToString(), StringComparer.Ordinal);

    private static string Listing()
        => string.Concat(ControlKeys().SelectMany(k => Sims.Select(s => Block(k, s))))
           + string.Concat(WritingHotkeys().Select(HotkeyBlock));

    private static string ListingPath()
        => Path.Combine(Bbs757SeamsTests.RepoRoot(), "tests", "MSFSBlindAssist.Tests", "Fixtures", "c680-commands.listing.txt");

    private static Dictionary<string, string> Pinned()
    {
        string text = File.ReadAllText(ListingPath()).Replace("\r\n", "\n");
        return text.Split("## ", StringSplitOptions.RemoveEmptyEntries)
            .ToDictionary(b => b[..b.IndexOf('\n')], b => "## " + b, StringComparer.Ordinal);
    }

    public static IEnumerable<object[]> KeysAndSims() => ControlKeys().SelectMany(k => Sims.Select(s => new object[] { k, s }));

    /// <summary>One test per control and simulator: the strings it sends now are the ones pinned.</summary>
    [Theory]
    [MemberData(nameof(KeysAndSims))]
    public void EachControlSendsItsPinnedStrings(string key, C680Sim sim)
    {
        if (Environment.GetEnvironmentVariable("C680_UPDATE_COMMAND_LISTING") == "1") return;
        Assert.True(Pinned().TryGetValue($"{key} on {sim}", out var pinned), $"{key} on {sim} is not in the listing: run once with C680_UPDATE_COMMAND_LISTING=1");
        Assert.Equal(pinned, Block(key, sim));
    }

    /// <summary>The whole listing, hotkeys included, and nothing stale in it; it writes the file in update mode.</summary>
    [Fact]
    public void TheListingIsExactlyTheGeneratedOne()
    {
        string actual = Listing();
        if (Environment.GetEnvironmentVariable("C680_UPDATE_COMMAND_LISTING") == "1")
        {
            File.WriteAllText(ListingPath(), actual, new UTF8Encoding(false));
            return;
        }
        Assert.Equal(File.ReadAllText(ListingPath()).Replace("\r\n", "\n"), actual);
    }

    /// <summary>
    /// No Windows culture changes a string (CI runs under en-US only): de-DE's decimal comma, and sv-SE's U+2212
    /// minus, which the RPN parser does not take (the reverser writes sent "−1638" under sv-SE until 2026-12-06).
    /// </summary>
    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void NoCultureChangesAString(string culture)
        => Assert.Equal(Listing(), TestCulture.Run(culture, Listing));

    /// <summary>
    /// Every panel control writes, on both simulators, except the listed settings: nothing falls through to a handler.
    /// A control the 2020 package lacks (C680ElectricalSources.Fs2024OnlyControls) is hidden there and writes nothing.
    /// </summary>
    [Fact]
    public void EveryControlWritesThroughC680Commands()
    {
        var silent = ControlKeys().Where(k => !NoWrite.ContainsKey(k))
            .SelectMany(k => Sims.Select(s => (k, s)))
            .Where(ks => !(ks.s == C680Sim.Fs2020 && C680ElectricalSources.LacksFs2020Control(ks.k)))
            .Where(ks => ValuesOf(ks.k).Any(v => C680Commands.For(ks.k, v, ks.s, LVarOf).Count == 0))
            .Select(ks => $"{ks.k} on {ks.s}").ToList();
        Assert.True(silent.Count == 0, "controls with a position that writes nothing: " + string.Join(", ", silent));
        Assert.All(NoWrite.Keys, k => Assert.Contains(k, ControlKeys()));
    }

    /// <summary>A plain switch writes its row's own L:var, so each one must be an L:var row on a panel.</summary>
    [Fact]
    public void EveryPlainKeyIsAnLVarControl()
    {
        var controls = ControlKeys().ToHashSet(StringComparer.Ordinal);
        Assert.All(C680Commands.PlainLVarKeys, k =>
        {
            Assert.Contains(k, controls);
            Assert.Equal(SimVarType.LVar, Vars[k].Type);
        });
    }
}
