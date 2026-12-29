using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.Forms.A350;
using Xunit;

namespace MSFSBlindAssist.Tests.A350;

public class A350NdInputTests
{
    private static readonly A350DrawCapture Empty = new("DU_A350", [], [], [], null, 0);

    /// <summary>A reading that shows a screen on a unit, at an origin (scale 1).</summary>
    internal static A350ScreenReading Shown(A350Screen screen, A350Unit unit, float ox, float oy = 0, bool dark = false) =>
        new(screen, new A350ShownDisplay(screen, unit, A350Half.Left, Empty, ox, oy, 1), A350UnitState.On, dark, null);

    internal static IReadOnlyDictionary<A350Unit, A350UnitView> SixViews() =>
        Enum.GetValues<A350Unit>().ToDictionary(u => u, u => new A350UnitView(u, "VCockpit" + (int)u + " - WasmInstrument", 100 + (int)u, 1638, 1024));

    /// <summary>An ND input for the window's tests: each ND on its home unit at origin 0 (a click's view point is its own point),
    /// every click answered "ok" and passed to <paramref name="clicked"/> with the unit's view.</summary>
    internal static A350NdInput Input(Action<string> send, Action<A350UnitView, float, float>? clicked = null) => new(
        send, (_, _) => Task.CompletedTask,
        screen => Task.FromResult<A350ScreenReading?>(Shown(screen, screen == A350Screen.CaptainNd ? A350Unit.InnerLeft : A350Unit.InnerRight, 0)),
        _ => Task.FromResult<IReadOnlyDictionary<A350Unit, A350UnitView>?>(SixViews()),
        (view, x, y, _) => { clicked?.Invoke(view, x, y); return Task.FromResult("ok"); },
        (_, _, _, _, _, _) => Task.FromResult("ok"));

    private sealed class Rig
    {
        public readonly List<string> Sent = new();
        /// <summary>Every key written and every wait ("wait 600"), in the order they came.</summary>
        public readonly List<string> Steps = new();
        public readonly List<string> Mouse = new();
        public readonly List<A350Screen> Reads = new();
        public int ViewsCalls;
        public bool Reachable = true;
        public TaskCompletionSource? Hold;
        /// <summary>The reading each read answers, by its number; the default is each ND on its home unit.</summary>
        public Func<A350Screen, int, A350ScreenReading?> Reading = (screen, _) =>
            Shown(screen, screen == A350Screen.CaptainNd ? A350Unit.InnerLeft : A350Unit.InnerRight, 0);
        /// <summary>What the unit view answers to a click or drag, by its number; the default is "ok" (a view that took nothing when not Reachable).</summary>
        public Func<int, string>? Answer;
        private string AnswerOf(int n) => Answer?.Invoke(n) ?? (Reachable ? "ok" : "");
        public A350NdInput Input => _input ??= new A350NdInput(
            s => { Sent.Add(s); Steps.Add(s); },
            (ms, _) => { Steps.Add(FormattableString.Invariant($"wait {ms}")); return Task.CompletedTask; },
            screen => { Reads.Add(screen); return Task.FromResult(Reading(screen, Reads.Count - 1)); },
            _ => { ViewsCalls++; return Task.FromResult<IReadOnlyDictionary<A350Unit, A350UnitView>?>(SixViews()); },
            async (view, x, y, _) =>
            {
                Mouse.Add($"click {view.Unit} {view.Guid} {x:0} {y:0}");
                if (Hold != null) await Hold.Task;
                return AnswerOf(Mouse.Count - 1);
            },
            (view, x0, y0, x1, y1, _) =>
            {
                Mouse.Add($"drag {view.Unit} {view.Guid} {x0:0} {y0:0} {x1:0} {y1:0}");
                return Task.FromResult(AnswerOf(Mouse.Count - 1));
            });
        private A350NdInput? _input;
    }

    [Fact]
    public async Task A_click_goes_to_the_unit_showing_the_nd()
    {
        var rig = new Rig { Reading = (screen, _) => Shown(screen, A350Unit.CenterLower, 841, 5) };
        Assert.Equal(MfdAction.Done, await rig.Input.ActAsync(0, 100, 200, null));
        Assert.Equal(new[] { A350Screen.CaptainNd }, rig.Reads.Distinct());
        Assert.Equal(new[] { "click CenterLower 103 941 205" }, rig.Mouse);   // own * scale + origin, into the unit that shows it
    }

    [Fact]
    public async Task The_first_officers_nd_needs_no_mirror()
    {
        var rig = new Rig();
        Assert.Equal(MfdAction.Done, await rig.Input.ActAsync(1, 100, 200, null));
        Assert.Equal(new[] { A350Screen.FirstOfficerNd }, rig.Reads.Distinct());
        Assert.Equal(new[] { "click InnerRight 104 100 200" }, rig.Mouse);   // its own point: no 836, no side arithmetic
        var source = File.ReadAllText(Path.Combine(ClaudeContextBudgetTests.RepoRoot(), "MSFSBlindAssist", "Aircraft", "A350", "Display", "A350NdInput.cs"));
        Assert.DoesNotContain("836", source);
        Assert.DoesNotContain("EfisX", source);
    }

    [Fact]
    public async Task A_drag_maps_both_ends_through_one_reading()
    {
        // The ND moves from the center lower unit (origin 841) to the outer left (origin 5) after the first read: the first send
        // answers 'moved', the drag is read again and sent again, both ends through the new reading and never one end through each.
        var rig = new Rig
        {
            Reading = (screen, n) => n == 0 ? Shown(screen, A350Unit.CenterLower, 841) : Shown(screen, A350Unit.OuterLeft, 5),
            Answer = n => n == 0 ? "moved" : "ok",
        };
        Assert.Equal(MfdAction.Done, await rig.Input.DragAsync(0, 404, 450, 404, 630));
        Assert.Equal(new[] { "drag CenterLower 103 1245 450 1245 630", "drag OuterLeft 100 409 450 409 630" }, rig.Mouse);
        Assert.Equal(2, rig.Reads.Count);
        // One send maps both its ends through one reading.
        var one = new Rig { Reading = (screen, _) => Shown(screen, A350Unit.CenterLower, 841) };
        await one.Input.DragAsync(0, 10, 20, 30, 40);
        Assert.Equal(new[] { "drag CenterLower 103 851 20 871 40" }, one.Mouse);
    }

    [Fact]
    public async Task A_view_that_moved_twice_gives_up_as_unreachable()
    {
        var rig = new Rig { Answer = _ => "moved" };
        Assert.Equal(MfdAction.Unreachable, await rig.Input.ActAsync(0, 100, 200, "25"));
        Assert.Equal(2, rig.Mouse.Count);
        Assert.Equal(2, rig.ViewsCalls);   // the views were found again once
        Assert.DoesNotContain(rig.Sent, s => s.Contains("INI_MCDU1_2", StringComparison.Ordinal));
        Assert.DoesNotContain(rig.Sent, s => s.Contains("ESC", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_dark_nd_takes_no_click_and_says_so()
    {
        var rig = new Rig { Reading = (screen, _) => Shown(screen, A350Unit.InnerLeft, 0, dark: true) };
        Assert.Equal(MfdAction.Unreachable, await rig.Input.ActAsync(0, 100, 200, "25"));
        Assert.Equal(MSFSBlindAssist.Aircraft.IniBuildsA350Definition.DarkScreen, rig.Input.Said);
        Assert.Equal(MfdAction.Unreachable, await rig.Input.DragAsync(0, 1, 2, 3, 4));
        Assert.Empty(rig.Mouse);
        Assert.Empty(rig.Sent);
    }

    [Fact]
    public async Task A_starting_unit_and_an_nd_shown_nowhere_take_nothing_and_say_why()
    {
        var starting = new Rig { Reading = (screen, _) => new(screen, null, A350UnitState.Starting, false, "Starting.") };
        Assert.Equal(MfdAction.Unreachable, await starting.Input.ActAsync(0, 1, 2, null));
        Assert.Equal("Starting.", starting.Input.Said);
        var nowhere = new Rig { Reading = (screen, _) => new(screen, null, A350UnitState.On, false, A350ScreenReading.NotShown) };
        Assert.Equal(MfdAction.Unreachable, await nowhere.Input.DragAsync(1, 1, 2, 3, 4));
        Assert.Equal(A350ScreenReading.NotShown, nowhere.Input.Said);
        Assert.Empty(starting.Mouse.Concat(nowhere.Mouse));
        Assert.Empty(starting.Sent.Concat(nowhere.Sent));
    }

    [Fact]
    public async Task An_unread_nd_takes_nothing()
    {
        var rig = new Rig { Reading = (_, _) => null };
        Assert.Equal(MfdAction.Unreachable, await rig.Input.ActAsync(0, 1, 2, null));
        Assert.Empty(rig.Mouse);
        Assert.Empty(rig.Sent);
    }

    [Fact]
    public async Task A_typed_entry_still_ends_with_esc()
    {
        var rig = new Rig();
        Assert.Equal(MfdAction.Done, await rig.Input.ActAsync(0, 100, 200, "900"));
        int enter = rig.Steps.IndexOf("1 (>L:INI_MCDU1_ENTER)"), esc = rig.Steps.IndexOf("1 (>L:INI_MCDU1_ESC)");
        Assert.True(enter >= 0 && esc > enter, "ENTER, then ESC");   // [A350-18]
        Assert.Contains("wait 600", rig.Steps.Skip(enter + 1).Take(esc - enter - 1));
    }

    [Fact]
    public async Task A_click_brings_the_sides_cursor_to_the_nd_first()
    {
        var rig = new Rig();
        Assert.Equal(MfdAction.Done, await rig.Input.ActAsync(1, 100, 200, null));
        Assert.Equal(new[] { "1 (>L:INI_MCDU2_ND)", "0 (>L:INI_MCDU2_ND)" }, rig.Sent);   // [A350-4]; the cursor keys are let go
        Assert.Equal(new[] { "click InnerRight 104 100 200" }, rig.Mouse);
    }

    // An ND text box keeps the focus after ENTER (1.2.8: the aircraft's request for the next input is read for the MFD only), and a
    // focused text box switches the side's MFD mouse off: every MFD click is then dropped (the owner's flight, 2026-11-20: BTV armed
    // at 22:16, the PERF page's DES tab would not press at 22:37). The KCCU's ESC lets the box go [A350-18].
    [Fact]
    public async Task A_field_takes_its_text_on_the_kccu_and_enter_and_is_let_go_with_esc()
    {
        var rig = new Rig();
        Assert.Equal(MfdAction.Done, await rig.Input.ActAsync(0, 100, 200, "2.5"));
        Assert.Equal(new[] { "1 (>L:INI_MCDU1_2)", "1 (>L:INI_MCDU1_DECIMAL)", "1 (>L:INI_MCDU1_5)", "1 (>L:INI_MCDU1_ENTER)", "1 (>L:INI_MCDU1_ESC)" },
            rig.Sent.Skip(3));   // no 0 after the ESC: the aircraft resets it itself [A350-3]
    }

    // The aircraft checks an entry 0.15 s after ENTER (its TextIsValidatingTimer) and only then takes it: an ESC before that empties
    // the box unentered.
    [Fact]
    public async Task The_esc_waits_until_the_aircraft_has_checked_the_entry()
    {
        var rig = new Rig();
        await rig.Input.ActAsync(0, 100, 200, "1900");
        int enter = rig.Steps.IndexOf("1 (>L:INI_MCDU1_ENTER)"), esc = rig.Steps.IndexOf("1 (>L:INI_MCDU1_ESC)");
        Assert.True(enter >= 0 && esc > enter, "ENTER, then ESC");
        int waited = rig.Steps.Skip(enter + 1).Take(esc - enter - 1).Where(s => s.StartsWith("wait ", StringComparison.Ordinal))
            .Sum(s => int.Parse(s[5..], System.Globalization.CultureInfo.InvariantCulture));
        Assert.True(waited >= 450, $"waited {waited} ms");   // three times the aircraft's 150 ms
    }

    // The MFD takes every KCCU digit wherever the cursor is, into its active field (live 2026-11-03, 1.2.8: the cursor on the ND,
    // "8" went into INIT's FLT NBR; the BTV exit's "900" and ENTER set the decision height to 900). Its F-PLN page has no field to
    // take them, so the side's MFD goes there before the ND is typed into; a click alone moves no page.
    [Fact]
    public async Task A_text_for_the_nd_first_puts_the_sides_mfd_on_its_flight_plan()
    {
        var rig = new Rig();
        Assert.Equal(MfdAction.Done, await rig.Input.ActAsync(1, 100, 200, "900"));
        Assert.Equal(new[] { "1 (>L:INI_MCDU2_FPLAN)", "1 (>L:INI_MCDU2_ND)", "0 (>L:INI_MCDU2_ND)" }, rig.Sent.Take(3));
        Assert.DoesNotContain("FPLAN", string.Join(" ", rig.Sent.Skip(3)));
        var click = new Rig();
        await click.Input.ActAsync(1, 100, 200, null);
        Assert.DoesNotContain(click.Sent, s => s.Contains("FPLAN", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_text_no_key_types_is_refused_before_anything_is_clicked()
    {
        var rig = new Rig();
        Assert.Equal(MfdAction.NoKey, await rig.Input.ActAsync(0, 100, 200, "2,5"));
        Assert.Empty(rig.Mouse);
        Assert.Empty(rig.Sent);
    }

    [Fact]
    public async Task An_unreachable_nd_types_nothing()
    {
        var rig = new Rig { Reachable = false };
        Assert.Equal(MfdAction.Unreachable, await rig.Input.ActAsync(0, 100, 200, "25"));
        Assert.DoesNotContain(rig.Sent, s => s.Contains("INI_MCDU1_2", StringComparison.Ordinal));
        Assert.DoesNotContain(rig.Sent, s => s.Contains("ESC", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_second_action_while_one_runs_is_busy()
    {
        var rig = new Rig { Hold = new TaskCompletionSource() };
        var first = rig.Input.ActAsync(0, 100, 200, null);
        Assert.True(rig.Input.Busy);
        Assert.Equal(MfdAction.Busy, await rig.Input.ActAsync(0, 300, 400, null));
        Assert.Equal(MfdAction.Busy, await rig.Input.DragAsync(0, 1, 2, 3, 4));
        rig.Hold.SetResult();
        Assert.Equal(MfdAction.Done, await first);
        Assert.False(rig.Input.Busy);
        Assert.Single(rig.Mouse);
    }

    [Fact]
    public async Task A_drag_brings_the_cursor_too()
    {
        var rig = new Rig();
        Assert.Equal(MfdAction.Done, await rig.Input.DragAsync(0, 404, 450, 404, 630));
        Assert.StartsWith("1 (>L:INI_MCDU1_ND)", rig.Sent[0]);
        Assert.Equal(new[] { "drag InnerLeft 101 404 450 404 630" }, rig.Mouse);
    }

    [Fact]
    public void No_capture_and_a_dark_screen_have_nothing_to_click()
    {
        var none = A350NdWindow.PageLines(null, false);
        Assert.Empty(none.Lines);
        Assert.Equal(new[] { MSFSBlindAssist.Aircraft.IniBuildsA350Definition.NotAvailableYet }, none.Shown);
        var dark = A350NdWindow.PageLines(A350Fixtures.OwnOf("v2_nd_cpt_arc_anf_1.json", "ND"), true);
        Assert.Empty(dark.Lines);
        Assert.Equal(new[] { MSFSBlindAssist.Aircraft.IniBuildsA350Definition.DarkScreen }, dark.Shown);
    }

    // Final review M6: the ND's views are found by the clicks' one search (A350UnitViews.FindLiveAsync, which never throws: a page list
    // that is no JSON list finds nothing), never by a copy of its own parsing the page list outside a guard. Views not found: the click
    // is Unreachable with nothing of its own to say, which the window speaks as "The ND cannot be reached".
    [Fact]
    public async Task The_views_come_from_the_clicks_one_search_and_none_found_is_unreachable()
    {
        var source = File.ReadAllText(Path.Combine(ClaudeContextBudgetTests.RepoRoot(), "MSFSBlindAssist", "Aircraft", "A350", "Display", "A350NdInput.cs"));
        Assert.Contains("A350UnitViews.FindLiveAsync", source);
        Assert.DoesNotContain("pagelist.json", source);
        Assert.DoesNotContain("JsonDocument", source);

        var sent = new List<string>();
        var input = new A350NdInput(sent.Add, (_, _) => Task.CompletedTask,
            screen => Task.FromResult<A350ScreenReading?>(Shown(screen, A350Unit.InnerLeft, 0)),
            _ => Task.FromResult<IReadOnlyDictionary<A350Unit, A350UnitView>?>(null),
            (_, _, _, _) => throw new InvalidOperationException("nothing is clicked"), (_, _, _, _, _, _) => throw new InvalidOperationException("nothing is dragged"));
        Assert.Equal(MfdAction.Unreachable, await input.ActAsync(0, 100, 200, null));
        Assert.Null(input.Said);
        Assert.Equal(MfdAction.Unreachable, await input.DragAsync(0, 1, 2, 3, 4));
        Assert.Empty(sent);   // not even the cursor key
    }

    // Plan 26 (the owner, 2026-11-13: "remove control shift b, cause the whole point is to have the nd plus all its functions in one
    // place"): the ND window is Alt+N's; the A380's airport map key is left to MainForm, which points the pilot to Alt+N.
    [Fact]
    public void The_key_of_the_a380s_airport_map_no_longer_opens_it_on_the_a350()
    {
        string Source(params string[] path) => File.ReadAllText(Path.Combine(new[] { ClaudeContextBudgetTests.RepoRoot(), "MSFSBlindAssist" }.Concat(path).ToArray()));
        Assert.DoesNotContain("HotkeyAction.ShowOANS", Source("Aircraft", "IniBuildsA350Definition.Hotkeys.cs"));
        Assert.DoesNotContain("HotkeyAction.ShowOANS", Source("Aircraft", "IniBuildsA350Definition.DisplayWindows.cs"));
        Assert.Contains("on the A350 it is in the ND window, output Alt+N", Source("MainForm.Hotkeys.cs"));
    }
}
