using System.Globalization;
using System.Text.RegularExpressions;

namespace MSFSBlindAssist.Aircraft.A350;

/// <summary>
/// A cockpit lamp's state rule, in the cockpit's own RPN (copied from its emissive code by <c>tools/a350-gen</c>):
/// L: variables, numbers, the operators the A350's lamps use (<c>! and or == != &gt; &lt; &lt;= * /</c>), and the
/// <c>if{ … } els{ … }</c> blocks some write through the registers <c>sp0</c> to <c>sp9</c> (store) and
/// <c>l0</c> to <c>l9</c> (load). A two-value operator that finds fewer than two values reads each missing one as 0,
/// the left one first, as the sim's calculator does; <see cref="RunsShort"/> says a rule has one. Lit is a value
/// of 0.5 or more, as the cockpit's own brightness reaches full. Pure.
/// </summary>
public sealed class A350LampRule
{
    private static readonly Regex Token = new(@"\(L:(?<n>[^,)]+?)(?:,\s*[^)]+?)?\)|(?<op>\S+)", RegexOptions.CultureInvariant);

    private abstract record Step;
    private sealed record Read(string Name) : Step;
    private sealed record Push(double Value) : Step;
    private sealed record Op(string Name) : Step;
    private sealed record Store(int Register) : Step;
    private sealed record Load(int Register) : Step;
    private sealed record Branch(IReadOnlyList<Step> Then, IReadOnlyList<Step> Else) : Step;

    private readonly IReadOnlyList<Step> _program;

    private A350LampRule(IReadOnlyList<Step> program, IReadOnlyList<string> inputs, string source, bool runsShort)
    {
        _program = program;
        Inputs = inputs;
        Source = source;
        RunsShort = runsShort;
    }

    /// <summary>True when a two-value operator of the rule finds fewer than two values and reads each missing one as 0.</summary>
    public bool RunsShort { get; }

    /// <summary>Every L:var the rule reads (bare names, units dropped), once each, in the order it first reads them.</summary>
    public IReadOnlyList<string> Inputs { get; }

    /// <summary>The rule as the cockpit writes it: two lamps with the same source are lit by one rule, one light.</summary>
    public string Source { get; }

    /// <summary>Parses a rule; a form the cockpit does not use throws <see cref="FormatException"/>.</summary>
    public static A350LampRule Parse(string state)
    {
        var tokens = Token.Matches(state).Cast<Match>().ToList();
        var inputs = new List<string>();
        int at = 0;
        var program = Block(tokens, ref at, inputs, state, out bool closed);
        if (closed)
            throw new FormatException($"A350 lamp rule: an unopened '}}' ({state})");
        bool runsShort = false;
        if (Depth(program, 0, state, ref runsShort) != 1)
            throw new FormatException($"A350 lamp rule: does not leave one value ({state})");
        return new A350LampRule(program, inputs, state.Trim(), runsShort);
    }

    /// <summary>Reads steps up to a closing brace (<paramref name="closed"/>) or the end.</summary>
    private static List<Step> Block(List<Match> tokens, ref int at, List<string> inputs, string state, out bool closed)
    {
        var steps = new List<Step>();
        while (at < tokens.Count)
        {
            var m = tokens[at++];
            if (m.Groups["n"].Success)
            {
                string name = m.Groups["n"].Value.Trim();
                if (!inputs.Contains(name))
                    inputs.Add(name);
                steps.Add(new Read(name));
                continue;
            }
            string op = m.Groups["op"].Value;
            if (op == "}")
            {
                closed = true;
                return steps;
            }
            if (op == "if{")
            {
                var then = Block(tokens, ref at, inputs, state, out bool thenClosed);
                if (!thenClosed || at >= tokens.Count || tokens[at].Groups["op"].Value != "els{")
                    throw new FormatException($"A350 lamp rule: an if{{ with no els{{ ({state})");
                at++;
                var otherwise = Block(tokens, ref at, inputs, state, out bool elseClosed);
                if (!elseClosed)
                    throw new FormatException($"A350 lamp rule: an unclosed els{{ ({state})");
                steps.Add(new Branch(then, otherwise));
                continue;
            }
            if (double.TryParse(op, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
            {
                steps.Add(new Push(number));
                continue;
            }
            if (op.Length == 3 && op.StartsWith("sp", StringComparison.Ordinal) && char.IsAsciiDigit(op[2]))
            {
                steps.Add(new Store(op[2] - '0'));
                continue;
            }
            if (op.Length == 2 && op[0] == 'l' && char.IsAsciiDigit(op[1]))
            {
                steps.Add(new Load(op[1] - '0'));
                continue;
            }
            if (op is not ("!" or "and" or "or" or "==" or "!=" or ">" or "<" or "<=" or "*" or "/"))
                throw new FormatException($"A350 lamp rule: '{op}' is not a form the cockpit uses ({state})");
            steps.Add(new Op(op));
        }
        closed = false;
        return steps;
    }

    /// <summary>The stack depth a block leaves from <paramref name="depth"/>; both branches of an if must agree.</summary>
    private static int Depth(IReadOnlyList<Step> steps, int depth, string state, ref bool runsShort)
    {
        foreach (var step in steps)
        {
            int needs = 0, leaves = 1;
            switch (step)
            {
                case Op { Name: "!" }: needs = 1; break;
                case Store: needs = 1; leaves = 0; break;
                case Load: break;
                case Op:
                    // A two-value operator short of a value reads the missing ones as 0 and leaves its one result.
                    if (depth < 2)
                    {
                        runsShort = true;
                        depth = 1;
                        continue;
                    }
                    needs = 2;
                    break;
                case Branch b:
                    if (depth < 1)
                        throw new FormatException($"A350 lamp rule: an if{{ with no condition ({state})");
                    int then = Depth(b.Then, depth - 1, state, ref runsShort), otherwise = Depth(b.Else, depth - 1, state, ref runsShort);
                    if (then != otherwise)
                        throw new FormatException($"A350 lamp rule: branches leave different depths ({state})");
                    depth = then;
                    continue;
            }
            if (depth < needs)
                throw new FormatException($"A350 lamp rule: an operator has too few values ({state})");
            depth += leaves - needs;
        }
        return depth;
    }

    /// <summary>The rule's value, or null while an input it reads on the path taken is unread.</summary>
    public double? Evaluate(Func<string, double?> read)
    {
        var stack = new Stack<double>();
        var registers = new double[10];
        return Run(_program, stack, registers, read) ? stack.Pop() : null;
    }

    private static bool Run(IReadOnlyList<Step> steps, Stack<double> stack, double[] registers, Func<string, double?> read)
    {
        foreach (var step in steps)
        {
            switch (step)
            {
                case Read r:
                    if (read(r.Name) is not double value)
                        return false;
                    stack.Push(value);
                    break;
                case Push p:
                    stack.Push(p.Value);
                    break;
                case Branch b:
                    if (!Run(stack.Pop() != 0 ? b.Then : b.Else, stack, registers, read))
                        return false;
                    break;
                case Op { Name: "!" }:
                    stack.Push(stack.Pop() == 0 ? 1 : 0);
                    break;
                case Store s:
                    registers[s.Register] = stack.Pop();
                    break;
                case Load l:
                    stack.Push(registers[l.Register]);
                    break;
                case Op o:
                    // The sim's calculator reads a missing value as 0: the right operand is taken first.
                    double b2 = stack.Count > 0 ? stack.Pop() : 0, a = stack.Count > 0 ? stack.Pop() : 0;
                    stack.Push(o.Name switch
                    {
                        "and" => a != 0 && b2 != 0 ? 1 : 0,
                        "or" => a != 0 || b2 != 0 ? 1 : 0,
                        "==" => Math.Abs(a - b2) < 1e-6 ? 1 : 0,
                        "!=" => Math.Abs(a - b2) < 1e-6 ? 0 : 1,
                        ">" => a > b2 ? 1 : 0,
                        "<" => a < b2 ? 1 : 0,
                        "<=" => a <= b2 ? 1 : 0,
                        "*" => a * b2,
                        _ => b2 == 0 ? 0 : a / b2,
                    });
                    break;
            }
        }
        return true;
    }

    /// <summary>Whether the state lights the lamp (power aside), or null while an input is unread.</summary>
    public bool? IsLit(Func<string, double?> read) => Evaluate(read) is double v ? v >= 0.5 : null;
}
