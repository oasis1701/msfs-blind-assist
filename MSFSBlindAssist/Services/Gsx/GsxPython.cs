using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

namespace MSFSBlindAssist.Services.Gsx;

/// <summary>
/// Reads the few words of Python the installed GSX airport profiles write their stop offsets in (tables, ifs, try,
/// small functions). Not a Python, on purpose: a profile is a downloaded file, so there is no import, no file, no
/// way to change a table, and size, nesting, steps and time are limited.
/// <para>Strict: a word it does not know is <see cref="Unreadable"/>, never an error and never a zero ([DCK-48]).
/// A value it cannot know is <see cref="Unknown"/>; a condition on one is followed both ways, and an offset counts
/// only when every way gives the same one. Add a word only when an installed profile needs it.</para>
/// Free of other app code, so tools/GsxOffsetProbe can link it.
/// </summary>
public sealed class GsxPython
{
    public const int MaxFile = 1_000_000;
    private const int MaxNesting = 40, MaxCalls = 20, MaxText = 200;
    private const int MaxSteps = 500_000, MaxPaths = 256, MaxMilliseconds = 2_000;
    private const string SetOffset = "setStopPositionOffset";

    private readonly Dictionary<string, object?> _globals = new(StringComparer.Ordinal);
    // Every name and text a top-level function mentions, for what it can reach.
    private readonly Dictionary<string, HashSet<string>> _mentions = new(StringComparer.Ordinal);
    private readonly bool _setsOffset, _setsOffsetOutside;   // anywhere; outside the top-level functions

    /// <summary>The file's logical lines, for <see cref="GsxPyProfileReader"/>'s stand tables.</summary>
    internal IReadOnlyList<Line> Lines { get; } = [];

    private GsxPython(string text)
    {
        if (text.Length > MaxFile) throw new InvalidDataException("GSX profile too large");
        var lines = Lexer.Read(text);
        Lines = lines;
        var parser = new Parser(lines);
        var module = new Frame(new Run(null, null, _globals, null), null, _globals);
        while (parser.Next(out var statement, out var tokens))
        {
            bool def = statement.Function != null;
            var mentioned = tokens.Where(t => t.Kind is Kind.Name or Kind.Text).Select(t => t.Text).ToHashSet(StringComparer.Ordinal);
            if (mentioned.Any(IsSetter)) { _setsOffset = true; _setsOffsetOutside |= !def; }
            if (def) _mentions[statement.Function!] = mentioned;
            try { statement.Exec(module); }
            catch (Exception ex) when (ex is Unreadable or PythonError)
            {
                // It may have changed anything it names.
                foreach (string name in def ? [statement.Function!] : mentioned) Spoil(name);
            }
        }
        foreach (string name in ChangedNames(lines)) Spoil(name);
    }

    private static bool IsSetter(string text) => text.Contains(SetOffset, StringComparison.Ordinal);

    // What a line may give a value to: all that stands before its last equals sign, or all of a line that binds names itself.
    private static List<string> Given(List<Token> tokens)
    {
        int depth = 0, end = tokens[0].Text is "for" or "def" or "class" or "del" or "import" or "from" or "with" or "except" ? tokens.Count : 0;
        for (int i = 0; i < tokens.Count; i++)
        {
            if (tokens[i].Kind != Kind.Operator) continue;
            string text = tokens[i].Text;
            depth += text is "(" or "[" or "{" ? 1 : text is ")" or "]" or "}" ? -1 : 0;
            if (depth == 0 && text.EndsWith('=') && text is not ("==" or "!=" or "<=" or ">=") || text == ":=") end = Math.Max(end, i);
        }
        return tokens.Take(end).Select(t => t.Text).ToList();
    }

    // The names a function gives another value, or anything changes in place: what they hold depends on what ran before.
    private static HashSet<string> ChangedNames(List<Line> lines)
    {
        HashSet<string> changed = new(StringComparer.Ordinal), global = new(StringComparer.Ordinal), inFunctions = new(StringComparer.Ordinal);
        foreach (var (indent, tokens) in lines)
        {
            var given = Given(tokens);
            bool inFunction = indent > 0, isGlobal = false;
            for (int i = 0; i < tokens.Count; i++)
            {
                isGlobal &= tokens[i].Text != ";";
                if (tokens[i].Kind != Kind.Name) continue;
                if (isGlobal) global.Add(tokens[i].Text);
                if (i >= 2 && tokens[i - 1].Text == "." && Changes.Contains(tokens[i].Text)) changed.Add(tokens[i - 2].Text);
                if (tokens[i].Text == "global") inFunction = isGlobal = true;
            }
            if (tokens[0].Text == "del" || given.Contains("[")) changed.UnionWith(given);   // "table[key] = value"
            if (inFunction) inFunctions.UnionWith(given);
        }
        global.IntersectWith(inFunctions);
        changed.UnionWith(global);
        return changed;
    }

    private static readonly HashSet<string> Changes =
        ["update", "setdefault", "pop", "popitem", "clear", "append", "extend", "insert", "remove", "discard", "add", "sort", "reverse"];

    private void Spoil(string name)
    {
        var open = new Stack<object?>([_globals.GetValueOrDefault(name)]);
        while (open.TryPop(out object? value))
            if (value is Container { Spoiled: false } container)
            {
                container.Spoiled = true;
                foreach (object? inner in container.Values) open.Push(inner);
            }
        _globals[name] = Spoiled;
    }

    /// <summary>A statement it cannot read is unreadable only where it is used. Throws only for a file too large.</summary>
    public static GsxPython Parse(string text) => new(text ?? string.Empty);

    /// <summary>False only for a name the file gives a plain value: every other one may be a function.</summary>
    public bool MayBeFunction(string name)
        => !_globals.TryGetValue(name, out object? value) || value is Function or Unknown || value == Spoiled;

    /// <summary>What a stop function returns for an aircraft; null when it cannot be read.</summary>
    public GsxOffset? Offset(string function, GsxAircraftId aircraft)
        => Agreed([run =>
        {
            try { return ToOffset(run.Call(_globals.GetValueOrDefault(function, Spoiled), [run.Aircraft], null)); }
            catch (PythonError) { return GsxOffset.Zero; }   // it gives GSX nothing
        }], aircraft, null, out _);

    /// <summary>The stand a handler script asks GSX for.</summary>
    public sealed record Stand(string Icao, string Letter, int Number, string Suffix);

    /// <summary>
    /// The offset a handler script gives a stand with <c>gate.setStopPositionOffset</c>, which GSX's manual
    /// says replaces the profile's own stop function. False: it sets none there. True with null: it does,
    /// or may, and the value cannot be read. Every hook that can reach the call is run; they must agree.
    /// </summary>
    public bool TryGetHandlerOffset(Stand stand, GsxAircraftId? aircraft, out GsxOffset? offset)
    {
        offset = null;   // for an aircraft of unknown type: there is one, and nobody can say how much
        return aircraft != null ? TryGetOffset(stand, aircraft, out offset) : _setsOffset;
    }

    private bool TryGetOffset(Stand stand, GsxAircraftId aircraft, out GsxOffset? offset)
    {
        offset = null;
        if (!_setsOffset) return false;
        var mentionedBy = _mentions.SelectMany(m => m.Value.Select(name => (name, By: m.Key))).ToLookup(m => m.name, m => m.By);
        var setters = _mentions.Where(m => m.Value.Any(IsSetter)).Select(m => m.Key).ToList();
        var hooks = Walk(setters, name => mentionedBy[name]).Where(name => name.StartsWith("on", StringComparison.Ordinal)).ToList();
        var reached = Walk(hooks, name => _mentions.GetValueOrDefault(name, []).Where(_mentions.ContainsKey));
        if (hooks.Count == 0 || _setsOffsetOutside || !setters.All(reached.Contains)) return true;
        offset = Agreed(hooks.Select(hook => (Func<Run, GsxOffset?>)(run =>
        {
            object? function = _globals[hook];
            run.Call(function, (function as Function)?.Parameters.Where(p => p is { Kind: ' ', Default: null }).Select(_ => (object?)Unknown.Value).ToArray() ?? [], null);
            return run.HandlerOffset;
        })), aircraft, stand, out bool none);
        return !none;
    }

    private static HashSet<string> Walk(IEnumerable<string> from, Func<string, IEnumerable<string>> next)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var open = new Stack<string>(from);
        while (open.TryPop(out string? name))
            if (seen.Add(name))
                foreach (string other in next(name)) open.Push(other);
        return seen;
    }

    // The offset every way through every one of the calls agrees on; null for none. none: all of them set nothing.
    private GsxOffset? Agreed(IEnumerable<Func<Run, GsxOffset?>> calls, GsxAircraftId aircraft, Stand? stand, out bool none)
    {
        none = false;
        try
        {
            var found = new HashSet<(bool Set, GsxOffset Offset)>();
            var budget = new Budget();
            foreach (var call in calls)
            {
                var decisions = new List<bool>();
                for (int path = 1; ; path++)
                {
                    if (path > MaxPaths) return null;
                    var offset = call(new Run(aircraft, stand, _globals, decisions, budget));
                    found.Add((offset != null, offset ?? GsxOffset.Zero));
                    if (found.Count > 1) return null;
                    while (decisions.Count > 0 && decisions[^1]) decisions.RemoveAt(decisions.Count - 1);
                    if (decisions.Count == 0) break;
                    decisions[^1] = true;
                }
            }
            var (set, value) = found.Single();
            none = !set;
            return set ? value : null;
        }
        catch (Exception ex) when (ex is Unreadable or PythonError) { return null; }
    }

    private static GsxOffset ToOffset(object? value) => value switch
    {
        null or false => GsxOffset.Zero,   // it returns nothing
        Distance d => new(d.Metres, d.Lateral),
        Sequence { Tuple: true, Items: [Distance { Lateral: 0 } along, Distance { Lateral: 0 } lateral] } => new(along.Metres, lateral.Metres),   // SKBO
        _ => throw new Unreadable("not a distance"),
    };

    // ---- values ------------------------------------------------------------

    /// <summary>What cannot be read here. Nothing in a profile can catch it.</summary>
    private sealed class Unreadable(string why) : Exception(why);

    /// <summary>
    /// The two errors of Python that profiles count on: a key a table does not have, and counting with the None
    /// a table's get gave. Anything else that would be an error in Python is <see cref="Unreadable"/>.
    /// </summary>
    private sealed class PythonError(bool key) : Exception { public bool Key { get; } = key; }

    private sealed class Unknown { public static readonly Unknown Value = new(); }

    /// <summary>The value of a name something unreadable may have changed.</summary>
    private static readonly object Spoiled = new();

    /// <summary>One value profiles write in several ways: it is equal to any of them, and matches a table under the first it lists.</summary>
    private sealed record Choice(object[] Ways);

    private sealed record Distance(double Metres, double Lateral);

    private abstract class Container
    {
        public bool Spoiled;
        public abstract IEnumerable<object?> Values { get; }
        protected void Check() { if (Spoiled) throw new Unreadable("changed"); }
    }

    /// <summary>A tuple, a list or a set: only its elements are ever asked for.</summary>
    private sealed class Sequence(object?[] items, bool tuple) : Container
    {
        public bool Tuple { get; } = tuple;
        public object?[] Items { get { Check(); return items; } }
        public override IEnumerable<object?> Values => items;
    }

    private sealed class Table(Dictionary<object, object?> map, bool incomplete) : Container
    {
        public override IEnumerable<object?> Values => map.Values;
        public int Count { get { Check(); return incomplete ? throw new Unreadable("a key") : map.Count; } }

        /// <summary>Null: it cannot be known, for the key or one in the table is not.</summary>
        public bool? TryGet(object? key, out object? value)
        {
            Check();
            value = Unknown.Value;
            if (incomplete || key is Unknown) return null;
            foreach (object? way in key is Choice c ? c.Ways : [key])
                if (map.TryGetValue(Key(way), out value)) return true;
            return false;
        }
    }

    /// <summary>The gate, the airport, the aircraft.</summary>
    private sealed class PyObject { public Dictionary<string, object?> Attributes { get; } = new(StringComparer.Ordinal); }

    private delegate object? Builtin(Run run, object?[] args);

    private sealed record Parameter(string Name, Expr? Default, char Kind);

    private sealed record Function(List<Parameter> Parameters, object?[] Defaults, List<Stmt> Body, HashSet<string> Assigned, Frame? Outer);

    // 1, 1.0 and True are one key in Python.
    private static object Key(object? value) => value switch
    {
        null => typeof(void),
        string => value,
        _ => Number(value),
    };

    private static double Number(object? value) => value switch
    {
        long l => l,
        double d => d,
        bool b => b ? 1 : 0,
        _ => throw new Unreadable("not a number"),
    };

    // ---- running -----------------------------------------------------------

    /// <summary>What one question may cost, all its paths together.</summary>
    private sealed class Budget
    {
        private readonly long _end = Environment.TickCount64 + MaxMilliseconds;
        private int _steps, _nextLook;

        public void Step(int count)
        {
            _steps += count;
            if (_steps > MaxSteps) throw new Unreadable("too long");
            if (_steps >= _nextLook)
            {
                _nextLook = _steps + 256;
                if (Environment.TickCount64 > _end) throw new Unreadable("too long");
            }
            if (!RuntimeHelpers.TryEnsureSufficientExecutionStack()) throw new Unreadable("too deep");
        }
    }

    private sealed class Frame(Run run, Frame? outer, Dictionary<string, object?> names)
    {
        public Run Run { get; } = run;
        public Dictionary<string, object?> Names { get; } = names;
        public object? Result;

        public object? Get(string name)
        {
            object? value = null;
            Frame? f = this;
            while (f != null && !f.Names.TryGetValue(name, out value)) f = f.Outer;
            if (f == null && !Run.Globals.TryGetValue(name, out value) && !Run.Builtins.TryGetValue(name, out value)) return Unknown.Value;
            return value != Spoiled ? value : throw new Unreadable(name);
        }

        private Frame? Outer { get; } = outer;
    }

    private sealed class Run
    {
        private readonly List<bool>? _decisions;
        private readonly Budget _budget;
        private int _decision, _calls;

        public Dictionary<string, object?> Globals { get; }
        public Dictionary<string, object?> Builtins { get; } = new(StringComparer.Ordinal);
        public PyObject Aircraft { get; } = new();
        public GsxOffset? HandlerOffset { get; private set; }
        /// <summary>Counts what the script did to the gate, the airport or the aircraft.</summary>
        public int Effects;

        /// <param name="ac">Null while the file itself is read, once for every aircraft.</param>
        /// <param name="decisions">The ways taken at unknown conditions so far; null: such a condition cannot be read.</param>
        public Run(GsxAircraftId? ac, Stand? stand, Dictionary<string, object?> globals, List<bool>? decisions, Budget? budget = null)
        {
            Globals = globals;
            _decisions = decisions;
            _budget = budget ?? new();
            foreach (var (name, function) in Functions) Builtins[name] = function;
            Builtins["Distance"] = DistanceType;
            Builtins["tuple"] = TupleType;
            if (ac == null) return;

            var groups = new List<object>();
            if (!string.IsNullOrEmpty(ac.ArcCode))
            {
                groups.Add(ac.ArcCode);
                if (ac.ArcCode.StartsWith("ARC-", StringComparison.OrdinalIgnoreCase) && ac.ArcCode.Length > 4) groups.Add(ac.ArcCode[4..]);
            }
            if (!string.IsNullOrEmpty(ac.Group) || groups.Count == 0) groups.Add(ac.Group ?? string.Empty);
            Aircraft.Attributes["idMajor"] = (long)ac.IdMajor;
            Aircraft.Attributes["idMinor"] = ac.AlternateIdMinor is { } other ? new Choice([(long)ac.IdMinor, (long)other]) : (long)ac.IdMinor;
            Aircraft.Attributes["icaoTypeDesignator"] = Aircraft.Attributes["icaoType"] = ac.Icao ?? string.Empty;
            Aircraft.Attributes["aircraftGroup"] = new Choice(groups.ToArray());
            Builtins["aircraftData"] = Builtins["aircraft"] = Aircraft;
            if (stand == null) return;

            var gate = new PyObject();
            gate.Attributes["number"] = (long)stand.Number;
            gate.Attributes["suffix"] = stand.Suffix;   // never a lettered group's letter: GSX does not give it there ([DCK-48])
            gate.Attributes["uiGateName"] = $"Gate {stand.Letter}{stand.Number.ToString(CultureInfo.InvariantCulture)}{stand.Suffix}";
            gate.Attributes[SetOffset] = (Builtin)((run, args) =>
            {
                if (args.Length is not (1 or 2)) throw new Unreadable(SetOffset);
                run.Effects++;
                run.HandlerOffset = new(Number(args[0]), args.Length == 2 ? Number(args[1]) : 0);
                return null;
            });
            var airport = new PyObject();
            airport.Attributes["icao"] = stand.Icao.ToUpperInvariant();
            Builtins["getGate"] = (Builtin)((_, _) => gate);
            Builtins["getAirport"] = (Builtin)((_, _) => airport);
        }

        public void Step(int count = 1) => _budget.Step(count);

        public object?[] Items(object? value)
        {
            object?[] items = value switch
            {
                Sequence s => s.Items,
                string s when s.All(char.IsAscii) => s.Select(c => (object?)c.ToString()).ToArray(),
                _ => throw new Unreadable("not a list"),
            };
            Step(items.Length);
            return items;
        }

        public bool Truth(object? value)
        {
            switch (value)
            {
                case Unknown:
                    if (_decisions == null) throw new Unreadable("a condition");
                    if (_decision == _decisions.Count) _decisions.Add(false);
                    return _decisions[_decision++];
                case null: return false;
                case string s: return s.Length > 0;
                case Sequence s: return s.Items.Length > 0;
                case Table t: return t.Count > 0;
                case PyObject: return true;
                default: return Number(value) != 0;
            }
        }

        public object? Call(object? callee, object?[] args, Dictionary<string, object?>? named)
        {
            Step();
            if (callee is Builtin builtin && named == null) return builtin(this, args);
            if (callee == DistanceType && args.Length == 0 && named == null) return new Distance(0, 0);
            // Something of GSX's own: it may change what it is given, or call it.
            if (callee is Unknown && args.Concat(named?.Values ?? Enumerable.Empty<object?>()).All(a => a is not (Function or Container or PyObject))) return callee;
            if (callee is not Function f || _calls == MaxCalls) throw new Unreadable("a call");
            var frame = new Frame(this, f.Outer, Bind(f, args, named));
            _calls++;
            try { return Execute(f.Body, frame) == Flow.Return ? frame.Result : null; }
            finally { _calls--; }
        }

        private static Dictionary<string, object?> Bind(Function f, object?[] args, Dictionary<string, object?>? named)
        {
            // Its own names hide those outside it from the start, as in Python.
            var names = f.Assigned.ToDictionary(name => name, _ => (object?)Spoiled, StringComparer.Ordinal);
            int next = 0, used = 0;
            for (int i = 0; i < f.Parameters.Count; i++)
            {
                var p = f.Parameters[i];
                if (p.Kind == '*') { names[p.Name] = new Sequence(args[next..], true); next = args.Length; }
                else if (p.Kind == 'k') names[p.Name] = Unknown.Value;
                else if (named != null && next == args.Length && named.TryGetValue(p.Name, out object? value)) { names[p.Name] = value; used++; }
                else if (next < args.Length) names[p.Name] = args[next++];
                else names[p.Name] = p.Default != null ? f.Defaults[i] : throw new Unreadable("an argument missing");
            }
            return next == args.Length && used == (named?.Count ?? 0) ? names : throw new Unreadable("too many arguments");
        }
    }

    private enum Flow { Next, Return }

    /// <param name="Function">The name, for a def.</param>
    private sealed record Stmt(Func<Frame, Flow> Exec, string? Function = null);

    private static Flow Execute(List<Stmt> body, Frame f)
    {
        foreach (var statement in body)
        {
            f.Run.Step();
            if (statement.Exec(f) == Flow.Return) return Flow.Return;
        }
        return Flow.Next;
    }

    // bool, or Unknown.
    private static object Same(object? a, object? b)
    {
        if (a is Unknown || b is Unknown) return Unknown.Value;
        if (a is Choice ways) return ways.Ways.Any(way => Same(way, b) is true);
        if (b is Choice) return Same(b, a);
        if (a == null || b == null) return a == b;
        if (a is string s && b is string t) return s == t;
        if (a is string || b is string) { Number(a is string ? b : a); return false; }
        return Number(a) == Number(b);
    }

    private static object Contains(Run run, object? container, object? item)
    {
        if (container is Unknown) return container;
        if (container is Table table)
        {
            return table.TryGet(item, out _) is { } found ? found : Unknown.Value;
        }
        if (container is not Sequence) throw new Unreadable("in");
        object result = false;
        foreach (object? element in run.Items(container))
        {
            object same = Same(element, item);
            if (same is true) return true;
            if (same is Unknown) result = same;
        }
        return result;
    }

    private static object Compare(Run run, string op, object? a, object? b)
    {
        object result = op switch
        {
            "is" or "is not" when b != null => throw new Unreadable(op),
            "==" or "is" or "!=" or "is not" => Same(a, b),
            "in" or "not in" => Contains(run, b, a),
            _ when a is Unknown || b is Unknown => Unknown.Value,
            "<" => Number(a) < Number(b),
            ">" => Number(a) > Number(b),
            "<=" => Number(a) <= Number(b),
            _ => Number(a) >= Number(b),
        };
        return result is bool known && op is "!=" or "is not" or "not in" ? !known : result;
    }

    private static object Arithmetic(string op, object? a, object? b)
    {
        if (op == "%" && a is string text)   // a text to print
        {
            string rest = text.Replace("%s", "").Replace("%r", "").Replace("%d", "");
            int wanted = (text.Length - rest.Length) / 2, given = b is Sequence { Tuple: true } many ? many.Items.Length : 1;
            return wanted == given && !rest.Contains('%') ? Unknown.Value : throw new Unreadable(op);
        }
        if (a is Unknown || b is Unknown) return Unknown.Value;
        if (op == "+" && a is string s && b is string t) return s.Length + t.Length <= MaxText ? s + t : throw new Unreadable("a long text");
        if (a == null && b is long or double || b == null && a is long or double) throw new PythonError(key: false);
        double x = Number(a), y = Number(b);
        double result = op switch { "+" => x + y, "-" => x - y, "*" => x * y, _ => throw new Unreadable(op) };
        return a is double || b is double ? result : Math.Abs(result) < 1e15 ? (long)result : throw new Unreadable("a large number");
    }

    private static object? Index(object? target, object? key) => target switch
    {
        Unknown => target,
        Table table => table.TryGet(key, out object? value) switch
        {
            true => value,
            false => throw new PythonError(key: true),
            null => throw new Unreadable("a key"),   // it may be missing
        },
        Sequence s when key is long i && i >= 0 && i < s.Items.Length => s.Items[i],
        _ => throw new Unreadable("an index"),
    };

    // ---- what the profiles call --------------------------------------------

    private static readonly PyObject DistanceType = new()
    {
        Attributes =
        {
            ["fromMeters"] = (Builtin)((_, args) =>
            {
                if (args is [Unknown]) return Unknown.Value;
                if (args is [null]) return new Distance(0, 0);   // no entry for the aircraft
                if (args is [Sequence { Tuple: true, Items: [var along, var lateral] }])
                    return along is Unknown || lateral is Unknown ? Unknown.Value : new Distance(Finite(along), Finite(lateral));
                return args.Length == 1 ? new Distance(Finite(args[0]), 0) : throw new Unreadable("fromMeters");
            }),
        },
    };

    private static readonly PyObject TupleType = new();

    private static double Finite(object? value) => Number(value) is var n && double.IsFinite(n) ? n : throw new Unreadable("not finite");

    private static readonly Dictionary<string, Builtin> Functions = new(StringComparer.Ordinal)
    {
        ["print"] = (_, _) => null,
        ["isinstance"] = (_, args) => args.Length != 2 || args[1] != TupleType ? throw new Unreadable("isinstance")
            : args[0] is Unknown ? args[0] : args[0] is Sequence { Tuple: true },
        ["len"] = (_, args) => args is [Sequence s] ? (long)s.Items.Length : args is [Table t] ? (long)t.Count : args is [Unknown] ? args[0] : throw new Unreadable("len"),
        ["bool"] = (run, args) => args is [Unknown] ? args[0] : args.Length == 1 ? run.Truth(args[0]) : throw new Unreadable("bool"),
        ["str"] = (_, args) => args switch
        {
            [string or Unknown] => args[0],
            [long l] => l.ToString(CultureInfo.InvariantCulture),
            _ => throw new Unreadable("str"),
        },
        ["int"] = (_, args) => args switch
        {
            [long or Unknown] => args[0],
            [string s] when s.Length is > 0 and < 10 && s.All(char.IsAsciiDigit) => long.Parse(s, CultureInfo.InvariantCulture),
            _ => throw new Unreadable("int"),
        },
        ["all"] = (run, args) => args is [Unknown] ? args[0] : args.Length == 1 ? run.Items(args[0]).All(run.Truth) : throw new Unreadable("all"),
        ["getattr"] = (_, args) => args is [_, string] or [_, string, _]
            ? Attribute(args[0], (string)args[1]!) : throw new Unreadable("getattr"),
    };

    private static object? Attribute(object? target, string name)
    {
        switch (target)
        {
            // On a gate that is not known here the call would be missed.
            case Unknown when name != SetOffset: return target;
            case PyObject o: return o.Attributes.TryGetValue(name, out object? value) ? value : Unknown.Value;
            case Table table when name == "get":
                return (Builtin)((_, args) => args.Length is not (1 or 2) ? throw new Unreadable("get")
                    : table.TryGet(args[0], out object? found) != false ? found : args.Length == 2 ? args[1] : null);
            case string s: return (Builtin)((run, args) => TextMethod(run, s, name, args));
            default: throw new Unreadable(name);
        }
    }

    private static object? TextMethod(Run run, string s, string name, object?[] args)
    {
        if (name == "join" && args is [Unknown]) return args[0];
        if (name == "join" && args.Length == 1)
        {
            object?[] parts = run.Items(args[0]);
            if (parts.Any(p => p is Unknown)) return Unknown.Value;
            return parts.All(p => p is string) && parts.Sum(p => (long)((string)p!).Length + s.Length) <= MaxText ? string.Join(s, parts) : throw new Unreadable(name);
        }
        if (args.Length > 0 || !s.All(char.IsAscii)) throw new Unreadable(name);
        return name switch
        {
            "upper" => s.ToUpperInvariant(),
            "lower" => s.ToLowerInvariant(),
            "strip" => s.Trim(),
            "isdigit" => s.Length > 0 && s.All(char.IsAsciiDigit),
            "isalpha" => s.Length > 0 && s.All(char.IsAsciiLetter),
            "isalnum" => s.Length > 0 && s.All(char.IsAsciiLetterOrDigit),
            _ => throw new Unreadable(name),
        };
    }

    // ---- lines and tokens --------------------------------------------------

    internal enum Kind { Name, Number, Text, Operator, End }

    internal readonly record struct Token(Kind Kind, string Text, object? Value = null);

    /// <summary>One logical line: brackets and triple quotes already joined, comments gone.</summary>
    internal sealed record Line(int Indent, List<Token> Tokens);

    private static class Lexer
    {
        private static readonly string[] Operators =
            ["**=", "//=", "<<=", ">>=", "...", "**", "//", "==", "!=", "<=", ">=", "+=", "-=", "*=", "/=", "%=", "&=", "|=", "^=", "@=", "->", ":=", "<<", ">>"];

        public static List<Line> Read(string text)
        {
            var lines = new List<Line>();
            int i = text.StartsWith('\uFEFF') ? 1 : 0;
            while (i < text.Length)
            {
                int indent = 0;
                for (; i < text.Length && text[i] is ' ' or '\t' or '\f'; i++)
                    indent = text[i] == '\t' ? (indent / 8 + 1) * 8 : indent + 1;
                var tokens = new List<Token>();
                int depth = 0;
                while (i < text.Length)
                {
                    char c = text[i];
                    if (c is '\n' or '\r')
                    {
                        i++;
                        if (depth == 0) break;
                    }
                    else if (c == '#') { while (i < text.Length && text[i] is not ('\n' or '\r')) i++; }
                    else if (char.IsWhiteSpace(c)) i++;
                    else if (c == '\\')
                    {
                        i++;
                        if (i < text.Length && text[i] == '\r') i++;
                        if (i < text.Length && text[i] == '\n') i++;
                    }
                    else
                    {
                        var token = Next(text, ref i);
                        if (token.Kind == Kind.Operator && token.Text is "(" or "[" or "{") depth++;
                        if (token.Kind == Kind.Operator && token.Text is ")" or "]" or "}") depth = Math.Max(0, depth - 1);
                        tokens.Add(token);
                    }
                }
                if (tokens.Count > 0) lines.Add(new(indent, tokens));
            }
            return lines;
        }

        private static Token Next(string text, ref int i)
        {
            int start = i;
            char c = text[i];
            if (char.IsLetter(c) || c == '_')
            {
                while (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] == '_')) i++;
                string word = text[start..i];
                return i < text.Length && text[i] is '"' or '\'' && word.Length <= 2 ? Quoted(text, ref i, word) : new(Kind.Name, word);
            }
            if (c is '"' or '\'') return Quoted(text, ref i, string.Empty);
            if (char.IsAsciiDigit(c) || c == '.' && i + 1 < text.Length && char.IsAsciiDigit(text[i + 1]))
            {
                while (i < text.Length && (char.IsAsciiLetterOrDigit(text[i]) || text[i] is '.' or '_')) i++;
                string digits = text[start..i];
                return new(Kind.Number, digits,
                    digits.Length > 15 ? null
                    : long.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out long whole) ? whole
                    : double.TryParse(digits, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double number) ? number : null);
            }
            foreach (string op in Operators)
                if (string.CompareOrdinal(text, i, op, 0, op.Length) == 0) { i += op.Length; return new(Kind.Operator, op); }
            i++;
            return new(Kind.Operator, c.ToString());
        }

        // Value: the text, Unknown for one written in a way not read here, null for one never closed or with code in it (f"...").
        private static Token Quoted(string text, ref int i, string prefix)
        {
            char quote = text[i];
            bool triple = i + 2 < text.Length && text[i + 1] == quote && text[i + 2] == quote;
            bool plain = prefix.Length == 0, closed = false;
            i += triple ? 3 : 1;
            var value = new StringBuilder();
            for (; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '\\' && i + 1 < text.Length) { value.Append(text[++i]); plain &= text[i] is '\\' or '"' or '\''; }
                else if (c == quote && (!triple || i + 2 < text.Length && text[i + 1] == quote && text[i + 2] == quote)) { i += triple ? 3 : 1; closed = true; break; }
                else if (!triple && c is '\n' or '\r') break;
                else value.Append(c);
            }
            string read = value.ToString();
            return new(Kind.Text, read, !closed || prefix.Contains('f', StringComparison.OrdinalIgnoreCase) ? null : plain && read.Length <= MaxText ? read : Unknown.Value);
        }
    }

    // ---- parsing -----------------------------------------------------------

    /// <param name="Names">What it gives a value to when it stands left of an equals sign; null: it cannot stand there.</param>
    /// <param name="Store">The same for "gate.name", the only other thing that can.</param>
    private sealed record Expr(Func<Frame, object?> Read, string[]? Names = null, bool Tuple = false, Action<Frame, object?>? Store = null)
    {
        public object? Eval(Frame f) { f.Run.Step(); return Read(f); }

        public void Assign(Frame f, object? value)
        {
            if (Store != null) { Store(f, value); return; }
            if (!Tuple) { f.Names[Names![0]] = value; return; }
            object?[]? items = value is Unknown ? null : f.Run.Items(value);
            if (items != null && items.Length != Names!.Length) throw new Unreadable("unpacking");
            for (int i = 0; i < Names!.Length; i++) f.Names[Names[i]] = items == null ? value : items[i];
        }
    }

    private sealed class Parser(List<Line> lines)
    {
        private static readonly HashSet<string> Keywords =
        [
            "and", "as", "assert", "async", "await", "break", "class", "continue", "def", "del", "elif", "else", "except", "finally", "for",
            "from", "global", "if", "import", "in", "is", "lambda", "nonlocal", "not", "or", "pass", "raise", "return", "try", "while", "with", "yield",
        ];

        private int _line, _nesting, _at;
        private List<Token> _tokens = [];
        // What the function being read gives a value to; null at the top level.
        private HashSet<string>? _assigned;

        private Token Now => _at < _tokens.Count ? _tokens[_at] : new(Kind.End, string.Empty);
        private bool Is(string text) => Now.Kind is Kind.Operator or Kind.Name && Now.Text == text;
        private bool Take(string text) { if (!Is(text)) return false; _at++; return true; }
        private void Need(string text) { if (!Take(text)) throw new Unreadable("expected " + text); }
        private string Name()
            => Now.Kind == Kind.Name && !Keywords.Contains(Now.Text) ? _tokens[_at++].Text : throw new Unreadable("expected a name");

        // One level of brackets, blocks or signs: the limit keeps reading and running it from the end of the stack.
        private T Nested<T>(Func<T> read)
        {
            if (_nesting == MaxNesting) throw new Unreadable("too deep");
            _nesting++;
            try { return read(); }
            finally { _nesting--; }
        }

        /// <summary>The next top-level statement, with all its tokens.</summary>
        public bool Next(out Stmt statement, out IEnumerable<Token> tokens)
        {
            int start = _line;
            statement = start < lines.Count ? Statement() : null!;
            tokens = lines.Skip(start).Take(_line - start).SelectMany(line => line.Tokens);
            return start < lines.Count;
        }

        // One statement and its block. What cannot be read becomes a statement that says so when it runs.
        private Stmt Statement()
        {
            int start = _line;
            var line = lines[_line++];
            _tokens = line.Tokens;
            _at = 0;
            try { return Nested(() => Compound(line.Indent) ?? Simple()); }
            catch (Unreadable ex)
            {
                _line = start + 1;
                while (_line < lines.Count && lines[_line].Indent > line.Indent) _line++;
                string? def = line.Tokens is [{ Kind: Kind.Name, Text: "def" }, { Kind: Kind.Name } name, ..] ? name.Text : null;
                // It may give any of its names a value, and a name given one anywhere in a function is the function's own.
                _assigned?.UnionWith(def != null ? [def] : lines.Skip(start).Take(_line - start).SelectMany(l => Given(l.Tokens)));
                return new(_ => throw new Unreadable(ex.Message), def);
            }
        }

        private List<Stmt> Block(int indent)
        {
            Need(":");
            if (Now.Kind != Kind.End) return [Simple()];
            var body = new List<Stmt>();
            while (_line < lines.Count && lines[_line].Indent > indent) body.Add(Statement());
            return body.Count > 0 ? body : throw new Unreadable("an empty block");
        }

        private bool Continues(int indent, string word)
        {
            if (_line >= lines.Count || lines[_line].Indent != indent || lines[_line].Tokens[0] is not { Kind: Kind.Name } first || first.Text != word) return false;
            _tokens = lines[_line++].Tokens;
            _at = 1;
            return true;
        }

        private Stmt? Compound(int indent)
        {
            if (Take("if"))
            {
                var ways = new List<(Expr Test, List<Stmt> Body)>();
                do ways.Add((Expression(), Block(indent))); while (Continues(indent, "elif"));
                List<Stmt> no = Continues(indent, "else") ? Block(indent) : [];
                return new(f =>
                {
                    foreach (var (test, body) in ways)
                        if (f.Run.Truth(test.Eval(f))) return Execute(body, f);
                    return Execute(no, f);
                });
            }
            if (Take("for"))
            {
                var target = Target(Names());
                Need("in");
                var items = Expression();
                var body = Block(indent);
                return new(f =>
                {
                    foreach (object? item in f.Run.Items(items.Eval(f)))
                    {
                        target.Assign(f, item);
                        if (Execute(body, f) == Flow.Return) return Flow.Return;
                    }
                    return Flow.Next;
                });
            }
            if (Take("try")) return Try(indent);
            if (Take("def")) return Def(indent);
            if (Take("@")) return Name() == "AlternativeStopPositions" && Now.Kind == Kind.End ? new(_ => Flow.Next) : throw new Unreadable("a decorator");
            return null;
        }

        private Stmt Try(int indent)
        {
            var body = Block(indent);
            if (!Continues(indent, "except")) throw new Unreadable("try");
            string kind = Is(":") ? "Exception" : Name();
            if (kind is not ("Exception" or "KeyError")) throw new Unreadable("another error");
            var error = Take("as") ? Target(Variable(Name())) : null;
            var handler = Block(indent);
            if (Continues(indent, "except") || Continues(indent, "else") || Continues(indent, "finally")) throw new Unreadable("more than one handler");
            return new(f =>
            {
                try { return Execute(body, f); }
                catch (PythonError ex) when (ex.Key || kind == "Exception")
                {
                    error?.Assign(f, Unknown.Value);
                    return Execute(handler, f);
                }
            });
        }

        private Stmt Def(int indent)
        {
            string name = Name();
            var self = Target(Variable(name));
            Need("(");
            var parameters = new List<Parameter>();
            while (!Take(")"))
            {
                char kind = Take("**") ? 'k' : Take("*") ? '*' : ' ';
                parameters.Add(new(Name(), Take("=") ? Expression() : null, kind));
                if (!Is(")")) Need(",");
            }
            var outer = _assigned;
            var assigned = _assigned = new(StringComparer.Ordinal);
            List<Stmt> body;
            try { body = Block(indent); }
            finally { _assigned = outer; }
            return new(f =>
            {
                self.Assign(f, new Function(parameters, parameters.Select(p => p.Default?.Eval(f)).ToArray(), body, assigned, outer == null ? null : f));
                return Flow.Next;
            }, name);
        }

        private Stmt Simple()
        {
            var statements = new List<Stmt>();
            while (Now.Kind != Kind.End)
            {
                statements.Add(Small());
                if (Now.Kind != Kind.End) Need(";");
            }
            return statements.Count == 1 ? statements[0] : new(f => Execute(statements, f));
        }

        private Stmt Small()
        {
            if (Take("pass")) return new(_ => Flow.Next);
            if (Take("return"))
            {
                var result = Now.Kind == Kind.End || Is(";") ? null : ExpressionList();
                return new(f => { f.Result = result?.Eval(f); return Flow.Return; });
            }
            if (Take("global"))
            {
                do Name(); while (Take(","));   // see ChangedNames
                return new(_ => Flow.Next);
            }
            var targets = new List<Expr>();
            var last = ExpressionList();
            for (; Take("="); last = ExpressionList()) targets.Add(Target(last));
            return new(f =>
            {
                object? value = last.Eval(f);
                foreach (var target in targets) target.Assign(f, value);
                return Flow.Next;
            });
        }

        private Expr Target(Expr target)
        {
            if (target.Names == null && target.Store == null) throw new Unreadable("assignment");
            _assigned?.UnionWith(target.Names ?? []);
            return target;
        }

        private static Expr Variable(string name) => new(f => f.Get(name), [name]);

        // The names of a for, up to its "in".
        private Expr Names()
        {
            var names = new List<Expr>();
            do names.Add(Variable(Name())); while (Take(","));
            return names.Count == 1 ? names[0] : TupleOf(names);
        }

        private static Expr TupleOf(List<Expr> items)
            => new(f => new Sequence(items.Select(i => i.Eval(f)).ToArray(), true),
                items.Count > 0 && items.All(i => i is { Names: not null, Tuple: false }) ? items.Select(i => i.Names![0]).ToArray() : null, true);

        // "a" or "a, b", up to what cannot start another
        private Expr ExpressionList()
        {
            var first = Expression();
            if (!Is(",")) return first;
            var items = new List<Expr> { first };
            while (Take(",") && Now.Kind != Kind.End && !Is("=") && !Is(")") && !Is(";")) items.Add(Expression());
            return TupleOf(items);
        }

        private Expr Expression() => Nested(() =>
        {
            var value = Or();
            if (!Take("if")) return value;
            var test = Or();
            Need("else");
            var other = Expression();
            return new Expr(f => (f.Run.Truth(test.Eval(f)) ? value : other).Eval(f));
        });

        private Expr Or() => Logic("or", () => Logic("and", Not));

        private Expr Logic(string word, Func<Expr> operand)
        {
            var first = operand();
            if (!Is(word)) return first;
            var all = new List<Expr> { first };
            while (Take(word)) all.Add(operand());
            return new(f =>
            {
                object? value = null;
                bool maybe = false;   // whether the rest is looked at is not known
                int effects = 0;
                foreach (var one in all)
                {
                    try { value = one.Eval(f); }
                    catch (PythonError) when (maybe) { throw new Unreadable("an error that may be"); }
                    if (maybe && effects != f.Run.Effects) throw new Unreadable("done or not");
                    effects = f.Run.Effects;
                    if (value is Unknown) maybe = true;
                    else if (f.Run.Truth(value) == (word == "or")) break;
                }
                return maybe ? Unknown.Value : value;
            });
        }

        private Expr Not()
        {
            if (!Take("not")) return Comparison();
            var value = Nested(Not);
            return new(f => value.Eval(f) is var v && v is Unknown ? v : !f.Run.Truth(v));
        }

        private Expr Comparison()
        {
            var first = Sum();
            if (Now is not ({ Kind: Kind.Operator, Text: "==" or "!=" or "<" or ">" or "<=" or ">=" } or { Kind: Kind.Name, Text: "in" or "is" or "not" })) return first;
            string op = _tokens[_at++].Text;
            if (op == "not") { Need("in"); op = "not in"; }
            else if (op == "is" && Take("not")) op = "is not";
            var second = Sum();
            return new(f => Compare(f.Run, op, first.Eval(f), second.Eval(f)));
        }

        private Expr Sum() => Binary(() => Binary(Unary, "*", "%"), "+", "-");

        private Expr Binary(Func<Expr> operand, params string[] operators)
        {
            var first = operand();
            var rest = new List<(string Op, Expr Right)>();
            while (Now.Kind == Kind.Operator && operators.Contains(Now.Text)) rest.Add((_tokens[_at++].Text, operand()));
            return rest.Count == 0 ? first : new(f =>
            {
                object? value = first.Eval(f);
                foreach (var (op, right) in rest) value = Arithmetic(op, value, right.Eval(f));
                return value;
            });
        }

        private Expr Unary()
        {
            if (!Is("-") && !Is("+")) return Postfix();
            string sign = _tokens[_at++].Text;
            var value = Nested(Unary);
            return new(f => Arithmetic(sign, 0L, value.Eval(f)));
        }

        private Expr Postfix()
        {
            var first = Atom();
            var rest = new List<Func<Frame, object?, object?>>();
            string? attribute = null;
            while (true)
            {
                if (Take("."))
                {
                    string name = attribute = Name();
                    rest.Add((_, value) => Attribute(value, name));
                    continue;
                }
                if (Take("["))
                {
                    var key = Expression();
                    Need("]");
                    rest.Add((f, value) => Index(value, key.Eval(f)));
                }
                else if (Take("(")) rest.Add(Arguments());
                else break;
                attribute = null;
            }
            return rest.Count == 0 ? first : new(f => Up(f, rest.Count), null, false, attribute == null ? null : (f, value) =>
            {
                object? target = Up(f, rest.Count - 1);
                f.Run.Effects++;
                if (target is PyObject o && o != DistanceType && o != TupleType) o.Attributes[attribute] = value;
                else if (target is not Unknown) throw new Unreadable("assignment");
            });

            object? Up(Frame f, int count)
            {
                object? value = first.Eval(f);
                for (int i = 0; i < count; i++) { f.Run.Step(); value = rest[i](f, value); }
                return value;
            }
        }

        private Func<Frame, object?, object?> Arguments()
        {
            var args = new List<Expr>();
            var named = new List<(string Name, Expr Value)>();
            while (!Take(")"))
            {
                if (Now.Kind == Kind.Name && _at + 1 < _tokens.Count && _tokens[_at + 1] is { Kind: Kind.Operator, Text: "=" })
                {
                    string name = Name();
                    Need("=");
                    named.Add((name, Expression()));
                }
                else if (named.Count > 0) throw new Unreadable("an argument after a named one");
                else args.Add(Element(out _));
                if (!Is(")")) Need(",");
            }
            return (f, callee) => f.Run.Call(callee, args.Select(a => a.Eval(f)).ToArray(),
                named.Count == 0 ? null : named.ToDictionary(n => n.Name, n => n.Value.Eval(f), StringComparer.Ordinal));
        }

        // An expression, or "x for a in b if c": read at once, to a list.
        private Expr Element(out bool made)
        {
            var value = Expression();
            made = Take("for");
            if (!made) return value;
            var target = Names();
            Need("in");
            var over = Or();
            var test = Take("if") ? Or() : null;
            return new(f =>
            {
                var inner = new Frame(f.Run, f, new(StringComparer.Ordinal));
                var list = new List<object?>();
                object? items = over.Eval(f);
                bool known = items is not Unknown;
                int effects = f.Run.Effects;
                foreach (object? item in known ? f.Run.Items(items) : [items])
                {
                    target.Assign(inner, item);
                    object? wanted = test == null ? true : test.Eval(inner);
                    known &= wanted is not Unknown;
                    try { if (wanted is Unknown || f.Run.Truth(wanted)) list.Add(value.Eval(inner)); }
                    catch (PythonError) when (!known) { throw new Unreadable("an error that may be"); }
                }
                if (known) return new Sequence(list.ToArray(), false);
                return effects == f.Run.Effects ? Unknown.Value : throw new Unreadable("done for each");
            });
        }

        private Expr Atom()
        {
            var token = Now;
            if (token.Kind == Kind.Name)
            {
                string name = Name();
                return name switch { "None" => new(_ => null), "True" => new(_ => true), "False" => new(_ => false), _ => Variable(name) };
            }
            _at++;
            if (token.Kind is Kind.Number or Kind.Text)
            {
                object value = token.Value ?? throw new Unreadable("a value");
                for (; Now.Kind == Kind.Text; _at++) value = Unknown.Value;   // texts put together
                return new(_ => value);
            }
            switch (token.Text)
            {
                case "(":
                    if (Take(")")) return TupleOf([]);
                    var inner = ExpressionList();
                    Need(")");
                    return inner;
                case "[":
                    if (Take("]")) return ListOf([]);
                    var element = Element(out bool made);
                    if (!made) return ListOf(Rest(element, "]"));
                    Need("]");
                    return element;
                case "{": return Braces();
                default: throw new Unreadable("unexpected " + token.Text);
            }
        }

        private static Expr SetOf(List<Expr> items) => new(f =>
        {
            var values = items.Select(i => i.Eval(f)).ToArray();
            foreach (object? value in values)
                if (value is not Unknown) Key(value);   // only what a set can hold
            return new Sequence(values, false);
        });

        private static Expr ListOf(List<Expr> items) => new(f => new Sequence(items.Select(i => i.Eval(f)).ToArray(), false));

        private List<Expr> Rest(Expr first, string end)
        {
            var items = new List<Expr> { first };
            while (Take(",") && !Is(end)) items.Add(Expression());
            Need(end);
            return items;
        }

        // A table, or a set.
        private Expr Braces()
        {
            var entries = new List<(Expr Key, Expr Value)>();
            while (!Take("}"))
            {
                var key = Expression();
                if (entries.Count == 0 && !Is(":")) return SetOf(Rest(key, "}"));
                Need(":");
                entries.Add((key, Expression()));
                if (!Is("}")) Need(",");
            }
            return new(f =>
            {
                var map = new Dictionary<object, object?>();
                bool incomplete = false;
                foreach (var (key, value) in entries)
                {
                    object? k = key.Eval(f), v = value.Eval(f);
                    if (k is Unknown) incomplete = true;
                    else map[Key(k)] = v;
                }
                return new Table(map, incomplete);
            });
        }
    }
}
