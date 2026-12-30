using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using MSFSBlindAssist.Aircraft.DA40;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// A hotkey can only read what is in the cache (DA40A-17). An OnRequest variable is never polled, so
/// GetCachedVariableValue returns null and the key answers "not available yet" for ever, or
/// reports a fuel flow of zero out of a burning engine.
///
/// This scans the hotkey source for every cache read, because a list kept by hand misses the
/// next key somebody adds.
///
/// ⚠️ "Cached" is wider than "batch-covered". Riding the shared 1 Hz batch takes Continuous,
/// IsAnnounced and not ExcludeFromBatch, but SetupDataDefinitions gives an ExcludeFromBatch var
/// its own periodic subscription, and its deliveries land in ProcessIndividualVariableResponse,
/// which writes lastVariableValues exactly as the batch path does (DA40S-1). The radio
/// frequencies and the altimeter subscales are ExcludeFromBatch on purpose, so never add
/// ExcludeFromBatch to the predicate below.
/// </summary>
public class CowsDA40HotkeyCacheTests
{
    private static string HotkeySource()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "MSFSBlindAssist.sln")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        string path = Path.Combine(dir!.FullName, "MSFSBlindAssist", "Aircraft", "DA40",
            "CowsDA40Definition.Hotkeys.cs");
        Assert.True(File.Exists(path), "Not found: " + path);
        return File.ReadAllText(path);
    }

    /// <summary>Every variable key the hotkeys read out of the cache, found in the source.</summary>
    private static List<string> KeysReadFromCache()
    {
        string src = HotkeySource();

        // The roads into the cache: ReadNow(simConnect, "KEY"), the Add(...) helper, which reads
        // through ReadNow itself, and the read("KEY") a composed readout is handed.
        var keys = Regex.Matches(src, @"ReadNow\(simConnect,\s*""([A-Z0-9_]+)""\)|\bread\(""([A-Z0-9_]+)""\)")
            .Select(m => m.Groups[1].Value + m.Groups[2].Value)
            .Concat(Regex.Matches(src, @"Add\((?:bits|rows),\s*simConnect,\s*""([A-Z0-9_]+)""")
                .Select(m => m.Groups[1].Value))
            .Distinct()
            .OrderBy(k => k, StringComparer.Ordinal)
            .ToList();

        Assert.True(keys.Count > 10, "The scan found almost nothing — the pattern has drifted.");
        return keys;
    }

    [Theory]
    [InlineData(DA40Variant.NG)]
    [InlineData(DA40Variant.XLS)]
    public void EveryKeyAHotkeyReadsIsActuallyCached(DA40Variant variant)
    {
        var vars = new CowsDA40Definition(variant).GetVariables();
        var broken = new List<string>();

        foreach (string key in KeysReadFromCache())
        {
            // A key that only exists on one airframe is correct, not a fault: the NG's
            // power lever and the XLS's magnetos are each absent from the other.
            if (!vars.TryGetValue(key, out var v)) continue;

            if (v.UpdateFrequency != UpdateFrequency.Continuous || !v.IsAnnounced)
            {
                broken.Add($"{key} ({v.UpdateFrequency}, announced={v.IsAnnounced}, " +
                           $"excluded={v.ExcludeFromBatch})");
            }
        }

        Assert.True(broken.Count == 0,
            $"{variant}: these are read from the cache by a hotkey but never reach it, so " +
            "that key answers \"not available yet\" for ever — " + string.Join("; ", broken));
    }

    [Theory]
    [InlineData(DA40Variant.NG)]
    [InlineData(DA40Variant.XLS)]
    public void NoTwoBatchedVariablesShareOneSimVarName(DA40Variant variant)
    {
        // ⚠️ The continuous batch sorts by name, so two batched keys on one SimVar shift
        // every later variable's struct slot and quietly corrupt the whole read. Several
        // readouts have a second key on the same SimVar, so never promote one to the batch
        // without checking what else reads its name.
        var vars = new CowsDA40Definition(variant).GetVariables();
        var seen = new Dictionary<string, string>(StringComparer.Ordinal);
        var clashes = new List<string>();

        foreach (var (key, v) in vars)
        {
            // A copy on its own subscription has no struct slot to shift (VAR-7).
            if (v.UpdateFrequency != UpdateFrequency.Continuous || !v.IsAnnounced || v.ExcludeFromBatch)
            {
                continue;
            }

            if (seen.TryGetValue(v.Name, out string? first))
            {
                clashes.Add($"{v.Name} is batched as both {first} and {key}");
            }
            else
            {
                seen[v.Name] = key;
            }
        }

        Assert.True(clashes.Count == 0, $"{variant}: " + string.Join("; ", clashes));
    }

    [Theory]
    [InlineData(DA40Variant.NG)]
    [InlineData(DA40Variant.XLS)]
    public void EveryPromotedReadoutIsSilentAndOutOfTheMonitorManager(DA40Variant variant)
    {
        // They carry IsAnnounced only to earn the batch place. A number that moves several
        // times a second and is spoken every time is unusable, and a Monitor Manager row
        // for something that was never going to speak is a row that lies.
        var vars = new CowsDA40Definition(variant).GetVariables();

        foreach (string key in CowsDA40Definition.HotkeyCachedReadoutKeys)
        {
            if (!vars.TryGetValue(key, out var v)) continue;

            Assert.True(v.ExcludeFromMonitorManager,
                key + " is a silent readout but still offers a Monitor Manager row.");
        }
    }

    [Theory]
    [InlineData(DA40Variant.NG)]
    [InlineData(DA40Variant.XLS)]
    public void EveryFailureEitherSpeaksOrIsDeliberatelyGraded(DA40Variant variant)
    {
        // ⚠️ Every DA40_FAIL_* variable must be an announced flag, or a graded percentage
        // handled by NoteGradedFailure, or a reset button with no state to announce. Anything
        // else is a failure that happens quietly.
        var vars = new CowsDA40Definition(variant).GetVariables();
        var silent = new List<string>();

        foreach (var (key, v) in vars)
        {
            if (!key.StartsWith("DA40_FAIL", StringComparison.Ordinal)) continue;

            // A button: UpdateFrequency.Never, nothing to announce.
            if (v.UpdateFrequency == UpdateFrequency.Never) continue;

            if (CowsDA40Definition.GradedFailureKeys.Contains(key))
            {
                // Graded ones must still be POLLED, or the onset is never seen.
                Assert.Equal(UpdateFrequency.Continuous, v.UpdateFrequency);
                continue;
            }

            if (!v.IsAnnounced) silent.Add(key);
        }

        Assert.True(silent.Count == 0,
            $"{variant}: these failures would happen in silence — " + string.Join(", ", silent));
    }

    [Theory]
    [InlineData(DA40Variant.NG)]
    [InlineData(DA40Variant.XLS)]
    public void EveryAlarmStateActuallyAnnounces(DA40Variant variant)
    {
        // These are the described states a sighted pilot is interrupted by — the engine
        // stopping, an ECU fault latching, the ECU test's result. Unannounced, each would sit
        // silently in a panel scan.
        var vars = new CowsDA40Definition(variant).GetVariables();

        foreach (string key in CowsDA40Definition.AlarmStateKeys)
        {
            // A key absent on one airframe is correct, not a fault: the ECU states are
            // the Austro's FADEC and the XLS's Lycoming has none.
            if (!vars.TryGetValue(key, out var v)) continue;

            Assert.Equal(UpdateFrequency.Continuous, v.UpdateFrequency);
            Assert.True(v.IsAnnounced, key + " would go back to being silent");
            Assert.False(v.ExcludeFromBatch, key + " is excluded from the batch");

            // Silencing one of these anywhere would undo the whole point of the list.
            Assert.DoesNotContain(key, CowsDA40Definition.SilentCachedReadoutKeys);
        }
    }

    [Fact]
    public void EveryEngineHealthReadingIsPolled()
    {
        // ⚠️ The aeroplane accumulates damage and it survives a reload (DA40E-14), so a health
        // reading that never reaches the cache means a pilot can fly a damaged engine and never
        // find out.
        var vars = new CowsDA40Definition(DA40Variant.NG).GetVariables();

        foreach (string key in CowsDA40Definition.HealthKeyNames)
        {
            Assert.True(vars.ContainsKey(key), key + " no longer exists");

            var v = vars[key];
            Assert.Equal(UpdateFrequency.Continuous, v.UpdateFrequency);
            Assert.True(v.IsAnnounced, key + " would never be polled");
            Assert.False(v.ExcludeFromBatch);

            // The model publishes 0 to 1 and a pilot thinks in percent.
            Assert.Equal(100, v.Scale);
        }
    }

    [Fact]
    public void EveryAlarmStateExistsOnAtLeastOneAirframe()
    {
        var known = new CowsDA40Definition(DA40Variant.NG).GetVariables().Keys
            .Concat(new CowsDA40Definition(DA40Variant.XLS).GetVariables().Keys)
            .ToHashSet(StringComparer.Ordinal);

        var missing = CowsDA40Definition.AlarmStateKeys.Where(k => !known.Contains(k)).ToList();
        Assert.True(missing.Count == 0, "alarm states that do not exist — " + string.Join(", ", missing));
    }

    [Fact]
    public void EveryGradedFailureExists()
    {
        var known = new CowsDA40Definition(DA40Variant.NG).GetVariables().Keys
            .Concat(new CowsDA40Definition(DA40Variant.XLS).GetVariables().Keys)
            .ToHashSet(StringComparer.Ordinal);

        var missing = CowsDA40Definition.GradedFailureKeys.Where(k => !known.Contains(k)).ToList();
        Assert.True(missing.Count == 0, "graded failures that do not exist — " + string.Join(", ", missing));
    }

    [Fact]
    public void ThePromotionListDoesNotNameAVariableThatDoesNotExist()
    {
        var known = new CowsDA40Definition(DA40Variant.NG).GetVariables().Keys
            .Concat(new CowsDA40Definition(DA40Variant.XLS).GetVariables().Keys)
            .ToHashSet(StringComparer.Ordinal);

        var missing = CowsDA40Definition.HotkeyCachedReadoutKeys
            .Where(k => !known.Contains(k))
            .ToList();

        Assert.True(missing.Count == 0,
            "promoted keys that no longer exist — " + string.Join(", ", missing));
    }
}
