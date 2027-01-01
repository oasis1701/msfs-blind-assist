using System.Text.Json;

namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// The MFD touchscreen's System Tests page (Utilities, Initialization, System Tests), run for the First Officer through
/// the touchscreen agent the way a press does, the result read off the page (the owner, 2026-12-16). The page is the
/// vendor's (SovereignGtcPlugins.js 1.0.7, read 2026-12-16): one value button per test, its label the test's name
/// followed by its state in the page's own words (<c>renderSystemTestStateValue</c>): "___" not run (the agent reads
/// "blank"), "Done" or "Pass" passed, "Fail", "In Progress" while it runs, "Completed".
///
/// The tests are the buttons the page shows, in its order, never a list kept here. Every test takes ONE press and ends
/// by itself (the owner, from the sim, 2026-12-16): a test is never pressed a second time, which would stop it early.
/// It has ended when its button, the page's Status and the vendor's test L:vars (<see cref="TestLVars"/>, 1 while a
/// test runs) all stop saying it runs; one still running after <see cref="GiveUpSeconds"/> is said as "did not finish"
/// and the next test goes on.
/// </summary>
internal static class C680SystemTests
{
    public const string PageTitle = "System Tests";

    /// <summary>The way to the page from anywhere, by the buttons' own labels: the bar's Home, then Utilities,
    /// Initialization and its System Tests task (the vendor's label, "System\nTests").</summary>
    public static readonly IReadOnlyList<string> PathToPage = new[] { "Home", "Utilities", "Initialization", PageTitle };

    /// <summary>The longest a test may run after its one press before it is said as "did not finish".</summary>
    public const int GiveUpSeconds = 60;
    public const int PollMs = 500, PressSettleMs = 700;
    /// <summary>How long a pressed test may take to show it runs.</summary>
    public const int StartSeconds = 3;
    /// <summary>How long the touchscreen may take to show its buttons before the tests are a skip. Measured 2026-12-23
    /// (MSFS 2024): after both AVN buttons go on, the other seat's MFD touchscreen is dark for about 2.5 s, then shows
    /// its page title alone for about 2.5 s more, then its buttons (about 5 s in all).</summary>
    public const int ScreenUpSeconds = 10;

    /// <summary>Whether a scrape shows a lit, connected touchscreen. Pure.</summary>
    public static bool ScreenIsUp(IReadOnlyList<string> rows) => rows.Count > 0 && !rows.Contains("Screen: off");

    /// <summary>The vendor's test outputs (SovereignMfdPlugins.js, read 2026-12-16): 1 while its test runs, set by the
    /// avionics only, never written here. Not every test has one (Traffic, HF1, HF2 do not); those end by the page.</summary>
    public static readonly IReadOnlyList<string> TestLVars = new[]
    {
        "L:SW_SOV_TEST_STICK_SHAKER", "L:SW_SOV_TEST_ENGINE_FIRE", "L:SW_SOV_TEST_SMOKE_DETECT",
        "L:SW_SOV_TEST_ANNUNCIATOR", "L:SW_SOV_TEST_OVERSPEED",
    };

    /// <summary>The page Status words that mean a test runs (the avionics' VALIDATING, the page's Testing).</summary>
    private static readonly string[] StatusRunningWords = { "Testing", "Validating", "In Progress" };

    /// <summary>The highest of the test L:vars, read in the touchscreen's own view.</summary>
    internal static readonly string TestLVarsExpression =
        "String(Math.max(" + string.Join(", ", TestLVars.Select(v => $"SimVar.GetSimVarValue({JsonSerializer.Serialize(v)}, \"number\")")) + "))";

    public enum State { NotRun, Running, Passed, Failed }

    /// <summary>The page's state words, as the agent reads them ("___" reads "blank").</summary>
    private static readonly (string Word, State State)[] Words =
    {
        ("In Progress", State.Running), ("Testing", State.Running), ("Validating", State.Running), ("blank", State.NotRun), ("Done", State.Passed), ("Pass", State.Passed),
        ("Completed", State.Passed), ("Fail", State.Failed),
    };

    /// <summary>One test button: its name, its state, whether it can be pressed, and its full label to press by.</summary>
    public sealed record Test(string Name, State State, bool Enabled, string Label);

    /// <summary>The page title from a scrape's rows ("Page: System Tests"), "" when none. Pure.</summary>
    public static string TitleOf(IReadOnlyList<string> rows)
        => rows.FirstOrDefault(r => r.StartsWith("Page: ", StringComparison.Ordinal))?["Page: ".Length..].Trim() ?? "";

    /// <summary>Whether the page's Status says a test runs ("Status Testing", "Status VALIDATING"). Pure.</summary>
    public static bool StatusRunning(IReadOnlyList<string> rows)
        => rows.Any(r => r.StartsWith("Status ", StringComparison.Ordinal)
            && StatusRunningWords.Any(w => r.Contains(w, StringComparison.OrdinalIgnoreCase)));

    /// <summary>Whether the test L:vars' answer says a test runs; false for no answer. Pure.</summary>
    public static bool LVarRunning(string answer)
        => MSFSBlindAssist.Utils.NumberParsing.TryParseExternal(answer?.Trim('"'), out double v) && v > 0.5;

    /// <summary>The test buttons of a scrape's rows: every button whose label ends in a state word. Pure.</summary>
    public static IReadOnlyList<Test> TestsOf(IReadOnlyList<string> rows)
    {
        var tests = new List<Test>();
        foreach (string row in rows)
        {
            if (!row.StartsWith('[')) continue;
            int close = row.LastIndexOf(']');
            if (close < 0) continue;
            string label = row[1..close];
            bool enabled = !row[close..].Contains("(disabled)", StringComparison.Ordinal);
            foreach (var (word, state) in Words)
                if (label.EndsWith(" " + word, StringComparison.Ordinal))
                {
                    tests.Add(new Test(label[..^(word.Length + 1)].Trim(), state, enabled, label));
                    break;
                }
        }
        return tests;
    }

    /// <summary>The rows of the agent's scrape answer; empty for an error or no answer. Pure.</summary>
    public static IReadOnlyList<string> RowsOf(string scrape)
    {
        if (string.IsNullOrWhiteSpace(scrape)) return Array.Empty<string>();
        try
        {
            using var doc = JsonDocument.Parse(scrape);
            if (!doc.RootElement.TryGetProperty("rows", out var rows) || rows.ValueKind != JsonValueKind.Array) return Array.Empty<string>();
            return rows.EnumerateArray().Where(r => r.ValueKind == JsonValueKind.String).Select(r => r.GetString()!).ToList();
        }
        catch (JsonException) { return Array.Empty<string>(); }
    }

    /// <summary>
    /// The result a stopped test's button shows, when this run made it: the test was seen running since its press, or
    /// its button changed from what it showed before the press (a test quicker than a poll). Null when the button still
    /// shows what it showed before, which may be an earlier run's result. Pure.
    /// </summary>
    public static State? ResultOfThisRun(State before, State now, bool seenRunning)
        => seenRunning || now != before ? now : null;

    /// <summary>"Stall Warn test: passed." — a test's result as said.</summary>
    public static string ResultLine(string name, State state) => state switch
    {
        State.Passed => $"{name} test: passed.",
        State.Failed => $"{name} test: failed.",
        State.Running => $"{name} test: did not finish.",
        _ => $"{name} test: did not run.",
    };

    /// <summary>
    /// Opens the page and runs every test it shows, saying each result as it comes; then goes back Home. False (nothing
    /// said) when the page cannot be reached: the touchscreen not connected or not powered, or a button on the way missing.
    /// </summary>
    public static Task<bool> RunAsync(Func<string, Task<string>> invoke, Action<string> say, CancellationToken stop)
        => RunAsync(invoke, say, stop, Task.Delay, () => DateTime.UtcNow);

    /// <summary>The runner on a given clock: a test's clock can jump, so the time limit is reached at once.</summary>
    internal static async Task<bool> RunAsync(Func<string, Task<string>> invoke, Action<string> say, CancellationToken stop,
        Func<int, CancellationToken, Task> delay, Func<DateTime> utcNow)
    {
        async Task<IReadOnlyList<string>> Scrape() => RowsOf(await invoke("__MSFSBA_GTC.scrape()"));
        async Task<bool> Press(string label) => await invoke($"__MSFSBA_GTC.press({JsonSerializer.Serialize(label)})") == "ok";

        async Task<bool> Navigate()
        {
            foreach (string button in PathToPage)
            {
                if (!await Press(button) && button != PathToPage[0]) return false;
                await delay(PressSettleMs, stop);
            }
            return true;
        }

        // After the AVN buttons go on the touchscreen is dark, then shows its page title with no button on it (see
        // ScreenUpSeconds), and APU Start asks 2 s after it pressed them: the way to the page is tried until it is there.
        var asked = utcNow();
        IReadOnlyList<string> rows;
        while (true)
        {
            rows = await Scrape();
            if (ScreenIsUp(rows) && TitleOf(rows) != PageTitle && await Navigate()) rows = await Scrape();
            if (ScreenIsUp(rows) && TitleOf(rows) == PageTitle) break;
            if ((utcNow() - asked).TotalSeconds >= ScreenUpSeconds) return false;
            await delay(PollMs, stop);
        }

        foreach (var test in TestsOf(rows))
        {
            stop.ThrowIfCancellationRequested();
            if (!test.Enabled) { say($"{test.Name} test: not available."); continue; }
            // ONE press: every test ends by itself, and a second press would stop it. A test already running is
            // never pressed: it is watched to its end like a pressed one.
            bool alreadyRunning = test.State == State.Running;
            if (!alreadyRunning && !await Press(test.Label)) { say($"{test.Name} test: did not run."); continue; }
            var start = utcNow();
            bool seenRunning = alreadyRunning;
            State state = State.Running;
            while (true)
            {
                await delay(PollMs, stop);
                var page = await Scrape();
                var now = TestsOf(page).FirstOrDefault(t => t.Name == test.Name);
                if (now == null) { state = State.NotRun; break; }
                bool running = now.State == State.Running || StatusRunning(page) || LVarRunning(await invoke(TestLVarsExpression));
                double elapsed = (utcNow() - start).TotalSeconds;
                seenRunning |= running;
                if (!running && ResultOfThisRun(test.State, now.State, seenRunning) is { } result) { state = result; break; }
                // Nothing of this run within StartSeconds: the press did not start it, and the button's old state
                // is not this run's result.
                if (!running && elapsed > StartSeconds) { state = State.NotRun; break; }
                if (elapsed > GiveUpSeconds) { state = State.Running; break; }
            }
            say(ResultLine(test.Name, state));
        }
        await Press(PathToPage[0]);
        return true;
    }
}
