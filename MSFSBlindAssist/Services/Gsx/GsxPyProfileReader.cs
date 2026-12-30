using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace MSFSBlindAssist.Services.Gsx;

/// <summary>
/// Reads a GSX <c>.py</c> profile: which stop functions a stand lists (from the shape of its
/// <c>parkings</c> tables), and through <see cref="GsxPython"/> what they return. Pure text reading,
/// no Python execution, no app dependencies.
/// </summary>
public sealed class GsxPyProfileReader
{
    private readonly GsxPython _python;
    // Normalized gate key ("66" / "66A") -> its stop functions.
    private readonly Dictionary<string, string[]> _gateToFunc = new(StringComparer.OrdinalIgnoreCase);
    // Group name as the profile writes it ("GATE_E", "E_PARKING", "PARKING", "0") -> stand key, or
    // GroupDefaultKey for the group's None entry -> its stop functions (empty = listed without one).
    private readonly Dictionary<string, Dictionary<string, string[]>> _groups = new(StringComparer.OrdinalIgnoreCase);
    private const string GroupDefaultKey = "None";

    private GsxPyProfileReader(string text)
    {
        _python = GsxPython.Parse(text);
        ParseGroups();
    }

    /// <summary>Loads and parses a profile. Throws only on file I/O errors.</summary>
    public static GsxPyProfileReader Load(string pyPath)
    {
        string text = File.ReadAllText(pyPath);
        return new GsxPyProfileReader(text);
    }

    /// <summary>For tests: build directly from in-memory profile text.</summary>
    public static GsxPyProfileReader FromText(string text) => new(text);

    /// <summary>What one stop function returns for an aircraft; null when it cannot be read.</summary>
    public GsxOffset? Offset(string function, GsxAircraftId aircraft) => _python.Offset(function, aircraft);

    /// <summary>
    /// The stop functions of a gate number + optional suffix, in the order the stand lists them.
    /// Matches a suffix-specific entry first ("66A"), else the bare number ("66").
    /// </summary>
    public IReadOnlyList<string> OffsetFunctions(int number, string? suffix)
    {
        var (full, bare) = StandKeys(number, suffix);
        return _gateToFunc.TryGetValue(full, out var own) || _gateToFunc.TryGetValue(bare, out own) ? own : [];
    }

    /// <summary>
    /// Resolves a stand to its stop functions inside its own group: a profile numbers the
    /// stands of every group from 1 (KATL's GATE_T, GATE_A ...; WSSS's GATE_E and E_PARKING), so
    /// neither the number nor the letter names one stand. A stand its group does not list, or lists
    /// without a function, takes the group's <c>None</c> entry, as GSX does ("valid for all parking
    /// positions in that group, unless the parking position would further override"). A group the
    /// profile does not have shifts nothing. Without a <paramref name="groupName"/> the letter leaves
    /// up to two groups: the only one there is, else the one that lists the number. Without a letter,
    /// or with one the profile has no group for, the groups without a letter are asked for the number
    /// first, then all of them.
    /// </summary>
    public IReadOnlyList<string> OffsetFunctions(string? groupName, string? concourse, int number, string? suffix)
    {
        if (!string.IsNullOrEmpty(groupName) && _groups.Count > 0)
            return _groups.TryGetValue(groupName, out var own) ? FromGroup(own, number, suffix) : [];

        string letter = (concourse ?? string.Empty).Trim().ToUpperInvariant();
        string[] names = letter switch
        {
            "P" => ["GATE_P", "PARKING"],
            "DOCK" => ["DOCK"],
            _ => ["GATE_" + letter, letter + "_PARKING"],
        };
        var present = Present(names);
        bool lettered = letter.Length > 0 && present.Count > 0;
        if (!lettered) present = Present("GATE", "PARKING", "0");
        var chosen = lettered && present.Count == 1
            ? present[0] : present.FirstOrDefault(group => Lists(group, number, suffix));
        if (chosen != null) return FromGroup(chosen, number, suffix);
        return lettered ? [] : OffsetFunctions(number, suffix);
    }

    private List<Dictionary<string, string[]>> Present(params string[] names)
        => names.Where(_groups.ContainsKey).Select(name => _groups[name]).ToList();

    private static (string Full, string Bare) StandKeys(int number, string? suffix)
    {
        string bare = number.ToString(CultureInfo.InvariantCulture);
        return (bare + (suffix ?? string.Empty).Trim().ToUpperInvariant(), bare);
    }

    private static bool Lists(Dictionary<string, string[]> group, int number, string? suffix)
    {
        var (full, bare) = StandKeys(number, suffix);
        return group.ContainsKey(full) || group.ContainsKey(bare);
    }

    private static string[] FromGroup(Dictionary<string, string[]> group, int number, string? suffix)
    {
        var (full, bare) = StandKeys(number, suffix);
        if (!group.TryGetValue(full, out string[]? own) && !group.TryGetValue(bare, out own)) own = [];
        return own.Length > 0 ? own : group.GetValueOrDefault(GroupDefaultKey, []);
    }

    /// <summary>Every gate key with its stop functions, whatever its group: for the sweep probe.</summary>
    public IReadOnlyDictionary<string, string[]> GateMap => _gateToFunc;

    // ---- gate map parsing -------------------------------------------------

    // The simulator's parking names 1 to 11; 12 to 37 are GATE_A to GATE_Z. 0 keeps its number: a stand without a name.
    private static readonly string[] NumberedGroups =
        ["0", "PARKING", "N_PARKING", "NE_PARKING", "E_PARKING", "SE_PARKING", "S_PARKING", "SW_PARKING", "W_PARKING", "NW_PARKING", "GATE", "DOCK"];

    private static string GroupName(string written)
    {
        if (!int.TryParse(written, NumberStyles.None, CultureInfo.InvariantCulture, out int number)) return written;
        if (number < NumberedGroups.Length) return NumberedGroups[number];
        return number <= 37 ? "GATE_" + (char)('A' + number - 12) : written;
    }

    // The header of a group: "GATE_A : {", "PARKING : {", or the simulator's number for it ("14 : {" is GATE_C).
    private static bool IsGroup(string name)
        => name is "GATE" or "PARKING" or "DOCK" || name.Length is 1 or 2 && name.All(char.IsAsciiDigit)
            || name.StartsWith("GATE_", StringComparison.Ordinal) && name.Length is 6 or 7
            || name.EndsWith("_PARKING", StringComparison.Ordinal) && name.Length is 9 or 10;

    // Reads every "stand : (names, stop function, ...)" in the file, however many stand on a line; a stand
    // belongs to the last group header before it.
    private void ParseGroups()
    {
        Dictionary<string, string[]>? group = null;
        foreach (var (_, tokens) in _python.Lines)
            for (int i = 0; i + 2 < tokens.Count; i++)
            {
                if (tokens[i + 1] is not { Kind: GsxPython.Kind.Operator, Text: ":" } || tokens[i + 2].Kind != GsxPython.Kind.Operator) continue;
                string key = tokens[i].Text;
                if (tokens[i + 2].Text == "{" && tokens[i].Kind != GsxPython.Kind.Text && IsGroup(key))
                    // A key written twice, group or stand, keeps its last value, as in Python.
                    group = _groups[GroupName(key)] = new(StringComparer.OrdinalIgnoreCase);
                if (tokens[i + 2].Text != "(") continue;

                bool none = tokens[i] is { Kind: GsxPython.Kind.Name, Text: GroupDefaultKey };
                if (!none && !IsStand(key)) continue;
                string[] functions = FunctionsOf(tokens, i + 3);
                if (none) { if (group != null) group[GroupDefaultKey] = functions; continue; }
                key = NormalizeGateKey(key);
                if (group != null) group[key] = functions;
                // Whatever the group: the first that has a function.
                if (functions.Length > 0) _gateToFunc.TryAdd(key, functions);
            }
    }

    private static bool IsStand(string key) => key.Length > 0 && char.IsAsciiDigit(key[0]) && key.TrimStart("0123456789".ToCharArray()).All(char.IsAsciiLetter);

    private static string NormalizeGateKey(string key) => key.ToUpperInvariant();

    // A stand is (name, stop function, ...). The name may be a call and is never a function; every later part is:
    //   (Terminal1AN, customOffsetA54A58A62A66, )          -> [customOffsetA54A58A62A66]
    //   (AutoGateNames(Intl), Gate_22)                     -> [Gate_22]
    //   (TermC, offset_gatecGeneral, offset_heavyc02, )    -> both (EDDL, see GsxPyOffsetEvaluator)
    //   (ManualGateNames(GA_32,"Satena"), )                -> none (-> base 0)
    // One that is more than a name is kept as it is written: no such function can be read, so its offset is unknown.
    private string[] FunctionsOf(List<GsxPython.Token> tokens, int at)
    {
        var parts = new List<string> { string.Empty };
        for (int depth = 0; at < tokens.Count; at++)
        {
            string text = tokens[at].Text;
            if (tokens[at].Kind == GsxPython.Kind.Operator)
            {
                if (depth == 0 && text == ")") break;
                if (depth == 0 && text == ",") { parts.Add(string.Empty); continue; }
                depth += text is "(" or "[" or "{" ? 1 : text is ")" or "]" or "}" ? -1 : 0;
            }
            parts[^1] += text;
        }
        return parts.Skip(1).Where(p => p.Length > 0 && p != "None" && _python.MayBeFunction(p)).ToArray();
    }
}
