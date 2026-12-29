using System.Reflection;
using System.Windows.Forms;
using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.Forms.A350;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>
/// The MFD's list boxes (the aircraft's DropdownTextBox: a box with a text box in it and an arrow at its right end that opens a list
/// under it) [A350-21]. The owner's flight of 2026-11-21, over the Atlantic: the OFFSET page's END WPT would not take RIKAL typed.
/// It is a list of the route's waypoints, and the page takes a choice from the list alone: typing only filters it. MSFSBA read the box
/// as a plain field and clicked its middle, its text box, where the aircraft closes the list again. On 2.0.0 the list box stands for
/// the VERT REV page's SPD CSTR AT (v2_mfd_vert_rev_spd, closed; a temporary one on v2_mfd_vert_rev_spd_cstr_tmpy) beside its plain
/// SPD text box. No 2.0.0 capture holds a list box with its list open: what needs one waits for it (plan 09).
/// </summary>
public class A350MfdListBoxTests
{
    private const string NeedsOpen = "needs a 2.0.0 capture: a list box with its list open (OFFSET END WPT, or SPD CSTR AT), plan 09";

    private static IReadOnlyList<MfdLine> Lines(string fixture) => A350MfdFixtures.Lines(fixture);

    private static MfdLine Box(IReadOnlyList<MfdLine> lines, string label) =>
        lines.Single(l => l.Kind == "field" && l.Spoken.StartsWith(label + ":", StringComparison.Ordinal));

    private const string Closed = "v2_mfd_vert_rev_spd";
    private const string ListBox = "SPD CSTR AT", PlainBox = "SPD";

    [Fact]
    public void A_list_box_is_a_field_that_knows_where_its_list_opens()
    {
        var lines = Lines(Closed);
        var box = Box(lines, ListBox);
        Assert.Equal("SPD CSTR AT: EDHI, cyan", box.Spoken);
        Assert.Equal((503f, 288.5f), (box.ClickX, box.ClickY));   // typing goes to its text box
        Assert.Equal(576.5f, box.ListX);                          // the arrow: right of the text box, inside the box
        Assert.Null(Box(lines, PlainBox).ListX);                  // a plain text box
    }

    [Fact]
    public void A_list_box_says_what_it_is_and_whether_its_list_is_open()
    {
        Assert.Equal("SPD CSTR AT: EDHI, combo box, editable, collapsed", A350MfdPage.Shown(Box(Lines(Closed), ListBox)));
        Assert.Equal("SPD CSTR AT: IDEKO, temporary, combo box, editable, collapsed",
            A350MfdPage.Shown(Box(Lines("v2_mfd_vert_rev_spd_cstr_tmpy"), ListBox)));
        Assert.EndsWith(", edit", A350MfdPage.Shown(Box(Lines(Closed), PlainBox)));
    }

    [Fact(Skip = NeedsOpen)]
    public void An_open_list_box_says_expanded()
    {
    }

    [Fact]
    public void A_closed_list_has_no_entries()
    {
        var lines = Lines(Closed);
        Assert.Empty(A350MfdListBox.Entries(lines, Box(lines, ListBox)));
    }

    [Fact(Skip = NeedsOpen)]
    public void An_open_list_s_entries_are_the_buttons_under_its_box()
    {
    }

    [Fact(Skip = NeedsOpen)]
    public void A_typed_name_is_the_entry_of_that_name()
    {
    }

    [Fact(Skip = NeedsOpen)]
    public void The_entry_is_clicked_where_it_is_drawn()
    {
    }

    // What was typed into a list box's text box was not taken when the box, read again, shows another value: then the list is asked.
    // A box that shows it, or a page that has gone on, is left alone.
    [Fact]
    public void A_typed_name_the_box_does_not_show_was_not_taken()
    {
        var lines = Lines(Closed);
        var box = Box(lines, ListBox);
        Assert.True(A350MfdListBox.NotTaken(lines, box, "IDEKO"));
        Assert.False(A350MfdListBox.NotTaken(lines, box, "edhi"));
        Assert.True(A350MfdListBox.NotTaken(lines, box, "SPD"));    // the box's name is not its value
        Assert.True(A350MfdListBox.NotTaken(lines, box, "CYAN"));   // nor is the colour the reader keeps after it
        // A box whose value changed took the entry, in whatever form it shows it (a figure with its unit, a name in full).
        Assert.False(A350MfdListBox.NotTaken(lines, box with { Spoken = "SPD CSTR AT: NINTU, cyan" }, "IDEKO"));
        Assert.False(A350MfdListBox.NotTaken(Array.Empty<MfdLine>(), box, "IDEKO"));
        Assert.False(A350MfdListBox.NotTaken(lines.Where(l => l != box).ToList(), box, "IDEKO"));
    }

    // "Menu open" after an open list box's value is no part of it.
    [Fact(Skip = NeedsOpen)]
    public void An_open_list_box_s_menu_open_is_no_value()
    {
    }

    // Enter on a list box with nothing typed opens its list, so it is not refused as a plain text box is [A350-20].
    [Fact]
    public void A_list_box_with_nothing_typed_is_not_refused()
    {
        var lines = Lines(Closed);
        Assert.Null(A350MfdWindow.EmptyEntryRefusal(Box(lines, ListBox), ""));
        Assert.Equal("Type the entry first", A350MfdWindow.EmptyEntryRefusal(Box(lines, PlainBox), ""));
    }

    /// <summary>The MFD window on the closed page: every draw gives it (no 2.0.0 capture of the list open); its clicks and keys are
    /// recorded in order.</summary>
    private sealed class Rig : IDisposable
    {
        public readonly List<string> Log = new();
        public readonly SpeechCapture Speech = new();
        public readonly A350MfdWindow Window;

        /// <summary>A draw asked for now gives none (a torn reading); the monitor's latest stays the page as it was.</summary>
        public bool DrawFails;

        public Rig()
        {
            var input = new A350MfdInput(rpn => { if (!rpn.Contains("_MFD)", StringComparison.Ordinal)) Log.Add("key " + rpn); },
                (_, _) => Task.CompletedTask,
                (_, x, y, _) =>
                {
                    Log.Add(FormattableString.Invariant($"click {x:0},{y:0}"));
                    return Task.FromResult(true);
                });
            Window = new A350MfdWindow(side => A350MfdFixtures.Own(Closed, side),
                side => Task.FromResult<A350DrawCapture?>(DrawFails ? null : A350MfdFixtures.Own(Closed, side)),
                _ => false, input, Speech) { Wait = _ => Task.CompletedTask };
        }

        public Task Run(string method, params object[] args) =>
            (Task)typeof(A350MfdWindow).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(Window, args)!;

        public async Task SelectAsync(string startsWith, string typed = "")
        {
            await Run("RefreshAsync", true);
            var list = Window.Controls.OfType<ListBox>().First();
            int row = list.Items.Cast<object>().Select(o => o.ToString()!).ToList().FindIndex(s => s.StartsWith(startsWith, StringComparison.Ordinal));
            Assert.True(row >= 0, startsWith + " is listed");
            list.SelectedIndex = row;
            Window.Controls.OfType<TextBox>().First(t => !t.ReadOnly).Text = typed;
        }

        public void Dispose() => Window.Dispose();
    }

    [Fact(Skip = NeedsOpen)]
    public void Enter_on_a_list_box_with_nothing_typed_opens_its_list()
    {
    }

    [Fact(Skip = NeedsOpen)]
    public void A_typed_name_the_box_did_not_take_is_picked_from_its_list()
    {
    }

    [Fact(Skip = NeedsOpen)]
    public void A_typed_name_the_list_does_not_hold_is_said_and_the_list_closed_again()
    {
    }

    // "Not in the list" is said of a list that was read. One that did not open is said as that, and nothing more is clicked.
    [Fact]
    public async Task A_list_that_does_not_open_is_said_as_that()
    {
        using var rig = new Rig();
        await rig.SelectAsync(ListBox + ":", "IDEKO");
        await rig.Run("ActivateAsync");
        var clicks = rig.Log.Where(l => l.StartsWith("click", StringComparison.Ordinal)).ToList();
        Assert.Equal(new[] { "click 503,289", "click 577,289" }, clicks);   // the text box, the arrow
        Assert.Contains("IDEKO not entered: the list did not open", rig.Speech.Interrupts);
        Assert.DoesNotContain(rig.Speech.All, s => s.Contains("not in the list", StringComparison.Ordinal));
    }

    // What the box came to is asked of a draw of its own. The window's last lines can be a page behind (a refresh already running
    // returns at once), and a click placed by them would land on the page that followed: with no good draw nothing more is clicked.
    [Fact]
    public async Task With_no_good_draw_after_the_entry_nothing_more_is_clicked()
    {
        using var rig = new Rig();
        await rig.SelectAsync(ListBox + ":", "IDEKO");
        rig.DrawFails = true;
        await rig.Run("ActivateAsync");
        Assert.Single(rig.Log, l => l.StartsWith("click", StringComparison.Ordinal));   // the text box, for the keys
        Assert.DoesNotContain(rig.Speech.All, s => s.Contains("list", StringComparison.Ordinal));
    }

    // A plain text box is typed into as before, and nothing more.
    [Fact]
    public async Task A_plain_field_is_only_typed_into()
    {
        using var rig = new Rig();
        await rig.SelectAsync(PlainBox + ":", "2");
        await rig.Run("ActivateAsync");
        Assert.Single(rig.Log, l => l.StartsWith("click", StringComparison.Ordinal));
        Assert.Contains("key 1 (>L:INI_MCDU1_2)", rig.Log);
    }
}
