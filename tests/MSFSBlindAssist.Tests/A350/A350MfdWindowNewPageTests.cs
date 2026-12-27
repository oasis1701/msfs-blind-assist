using System.Reflection;
using System.Windows.Forms;
using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.Forms.A350;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>
/// A new page puts the pilot on its first line below the title bar (the owner, 2026-11-27: the menus at the top of every page made
/// the window "a bit cluttered"). Above the title stands the page frame, the same on every page of a system: the system's menu
/// (FMS 1, ATC COM, SURV, C/L MENU, FCU BKUP), the flight number, and the FMS's ACTIVE, POSITION, SEC INDEX and DATA menus or
/// another system's page keys. A new page landed on the frame's first row, the system's menu, six rows above an FMS page's own first
/// line. The frame stays in the list, above the line the pilot lands on: it is the cockpit's own way to a page with no KCCU key
/// [A350-28], and what a sighted pilot sees there. The fixtures are his MFD's pages.
/// </summary>
public class A350MfdWindowNewPageTests
{
    private static IReadOnlyList<MfdLine> Lines(string fixture, int side = 0) => A350MfdFixtures.Lines(fixture, side);

    [Theory]
    [InlineData("v2_mfd_active_init", "FLT NBR: DLH350, cyan")]                             // under FMS 1, the flight number and four menus
    [InlineData("v2_mfd_active_fpln", "FROM          TRK  NM  SPD  ALT    TIME, white")]    // the F-PLN's column headings
    [InlineData("v2_mfd_atc_connect", "NOTIFY TO ATC: none, cyan")]                        // ATC COM: under its six page keys
    [InlineData("v2_mfd_surv_controls", "WXR ELEVN/TILT, white")]
    [InlineData("v2_mfd_cl_menu", "COCKPIT PREPARATION button, cyan")]                     // the checklists: the menu and the flight number alone
    public void The_first_line_below_the_title_is_the_page_s_own_first(string fixture, string first)
    {
        var lines = Lines(fixture);
        Assert.Equal(first, lines[A350MfdPage.FirstBelowTitle(lines)!.Value].Spoken);
    }

    [Fact]
    public void With_no_title_or_nothing_below_it_there_is_no_such_line()
    {
        var menu = new MfdLine("menu", "FMS 1 menu, cyan", 116, 26);
        Assert.Null(A350MfdPage.FirstBelowTitle(Array.Empty<MfdLine>()));
        Assert.Null(A350MfdPage.FirstBelowTitle(new[] { menu }));
        Assert.Null(A350MfdPage.FirstBelowTitle(new[] { menu, new MfdLine("title", "ACTIVE/INIT", 34, 130) }));
        Assert.Null(A350MfdPage.FirstBelowTitle(Lines("v2_mfd_menu_active_open")));   // ACTIVE's open menu hides the title bar
    }

    // What "the line after the title" rests on: on every saved 2.0.0 page the lines read before the title are the frame's (and an
    // open frame menu's items, which read under their menu), and no line read after it is.
    [Fact]
    public void On_every_saved_page_the_frame_reads_before_the_title_and_the_page_after_it()
    {
        int pages = 0;
        foreach (var file in A350MfdFixtures.All())
            for (int side = 0; side < 2; side++)
            {
                if (A350MfdFixtures.Reading(file, side).Shown is null) continue;   // v2_mfd_dark: no MFD drawn
                var lines = Lines(file, side);
                int title = lines.ToList().FindIndex(l => l.Kind == "title");
                if (title < 0) continue;
                pages++;
                float bar = lines[title].ClickY;
                Assert.All(lines.Take(title), l => Assert.True(l.ClickY < bar || l.Kind == "menuitem", $"{file} side {side}: {l.Spoken} reads before the title"));
                Assert.All(lines.Skip(title + 1), l => Assert.True(l.ClickY > bar || !A350MfdPage.HasClickPoint(l), $"{file} side {side}: {l.Spoken} reads after the title"));
            }
        Assert.True(pages >= 70, $"{pages} pages with a title");
    }

    /// <summary>The MFD window on fixtures: every draw gives the page last shown.</summary>
    private sealed class Rig : IDisposable
    {
        public readonly SpeechCapture Speech = new();
        public readonly A350MfdWindow Window;
        private string _page;

        public Rig(string fixture)
        {
            _page = fixture;
            var input = new A350MfdInput(_ => { }, (_, _) => Task.CompletedTask, (_, _, _, _) =>
            {
                _page = AfterPress ?? _page;
                return Task.FromResult(true);
            });
            Window = new A350MfdWindow(side => A350MfdFixtures.Own(_page, side),
                side => Task.FromResult<A350DrawCapture?>(A350MfdFixtures.Own(_page, side)), _ => false, input, Speech)
            { Wait = _ => Task.CompletedTask };
        }

        public ListBox List => Window.DisplayList;

        /// <summary>The page a click brings up; null: it stays.</summary>
        public string? AfterPress;

        public Task EnterAsync() =>
            (Task)typeof(A350MfdWindow).GetMethod("ActivateAsync", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(Window, null)!;

        public Task DeleteAsync() =>
            (Task)typeof(A350MfdWindow).GetMethod("ClearKeyAsync", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(Window, new object[] { true })!;

        public List<string> Rows => List.Items.Cast<object>().Select(o => o.ToString()!).ToList();

        public string? Selected => List.SelectedIndex < 0 ? null : Rows[List.SelectedIndex];

        /// <summary>The MFD goes to another page, and the window reads it.</summary>
        public Task ShowAsync(string fixture)
        {
            _page = fixture;
            return ReadAsync();
        }

        public Task ReadAsync() =>
            (Task)typeof(A350MfdWindow).GetMethod("RefreshAsync", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(Window, new object[] { true })!;

        public void Dispose() => Window.Dispose();
    }

    [Fact]
    public async Task A_new_page_puts_the_pilot_on_its_first_line_below_the_frame()
    {
        using var rig = new Rig("v2_mfd_active_init");
        await rig.ReadAsync();
        await rig.ShowAsync("v2_mfd_active_fpln");
        Assert.StartsWith("FROM", rig.Selected);
        Assert.Equal(6, rig.List.SelectedIndex);
        // The frame is still listed, above it.
        Assert.StartsWith("FMS 1, combo box", rig.Rows[0]);
        Assert.StartsWith("Flight number: DLH350", rig.Rows[1]);
        Assert.Equal(new[] { "ACTIVE", "POSITION", "SEC INDEX", "DATA" }, rig.Rows.Skip(2).Take(4).Select(r => r[..r.IndexOf(',')]));
        Assert.Contains(rig.Speech.All, s => s.Contains("F-PLN", StringComparison.Ordinal));   // the title is still said
    }

    [Theory]
    [InlineData("v2_mfd_atc_connect", "NOTIFY")]                 // under ATC COM's page keys, CONNECT to EMER
    [InlineData("v2_mfd_cl_menu", "COCKPIT PREPARATION")]
    [InlineData("v2_mfd_surv_controls", "WXR ELEVN/TILT")]
    public async Task So_does_a_page_of_another_system(string fixture, string first)
    {
        using var rig = new Rig("v2_mfd_active_init");
        await rig.ReadAsync();
        await rig.ShowAsync(fixture);
        Assert.StartsWith(first, rig.Selected);
    }

    // The window's first read is a new page to the pilot too: its title is the window's own, so nothing is said.
    [Fact]
    public async Task The_window_opens_on_the_page_s_first_line_below_the_frame()
    {
        using var rig = new Rig("v2_mfd_active_init");
        await rig.ReadAsync();
        Assert.StartsWith("FLT NBR", rig.Selected);
        Assert.Empty(rig.Speech.All);
    }

    // The same page read again keeps the pilot's own place, the frame's rows too.
    [Fact]
    public async Task The_same_page_read_again_keeps_the_pilot_s_place()
    {
        using var rig = new Rig("v2_mfd_active_init");
        await rig.ReadAsync();
        rig.List.SelectedIndex = 2;                          // Up to ACTIVE, in the frame
        await rig.ReadAsync();
        Assert.StartsWith("ACTIVE, combo box", rig.Selected);
    }

    // A page whose title an open frame menu hides: the menu's first item, as before, where a sighted pilot looks.
    [Fact]
    public async Task A_menu_that_opens_still_takes_the_pilot_to_its_first_item()
    {
        using var rig = new Rig("v2_mfd_active_init");
        await rig.ReadAsync();
        await rig.ShowAsync("v2_mfd_menu_active_open");
        Assert.StartsWith("F-PLN", rig.Selected);
    }

    // The aircraft's own question (SURV's STBY, its DEFAULT SETTINGS): the window takes the pilot to it, and shows it as every
    // other MFD line, with no color word [A350-16] (the owner, 2026-12-21: "The 'white' callout should go"). Its two keys are the
    // next two rows, whatever lies beside the question on the page.
    [Theory]
    [InlineData("v2_mfd_surv_stby_confirm", "SELECT TCAS IN STBY?")]
    [InlineData("v2_mfd_surv_default_confirm", "SELECT SURV DEFAULT SETTINGS?")]
    public async Task A_question_that_opens_takes_the_pilot_to_it_and_has_no_color_word(string asked, string question)
    {
        using var rig = new Rig("v2_mfd_surv_controls");
        await rig.ReadAsync();
        Assert.Contains("SURV DEFAULT SETTINGS, button", rig.Rows);   // the key that asks the second question
        await rig.ShowAsync(asked);
        Assert.Equal(question, rig.Selected);
        Assert.Equal(new[] { "CANCEL, button", "CONFIRM *, button" }, rig.Rows.Skip(rig.List.SelectedIndex + 1).Take(2));
        Assert.DoesNotContain(rig.Rows, r => System.Text.RegularExpressions.Regex.IsMatch(r, @"\b(white|green|cyan|amber|magenta|yellow|grey)\b"));
    }

    [Fact]
    public async Task An_answered_question_puts_the_pilot_back_on_the_row_it_was_asked_from()
    {
        using var rig = new Rig("v2_mfd_surv_controls");
        await rig.ReadAsync();
        rig.List.SelectedIndex = rig.Rows.FindIndex(r => r.StartsWith("MODE: STBY", StringComparison.Ordinal));
        await rig.ShowAsync("v2_mfd_surv_stby_question");
        Assert.Equal("SELECT XPDR IN STBY?", rig.Selected);
        rig.List.SelectedIndex += 2;
        Assert.Equal("CONFIRM *, button", rig.Selected);
        await rig.ReadAsync();
        Assert.Equal("CONFIRM *, button", rig.Selected);
        await rig.ShowAsync("v2_mfd_surv_xpdr_stby");
        Assert.Equal("MODE: STBY, radio button, selected", rig.Selected);
    }

    // Live at Dubai, 2026-12-25: OTHH's SEND REQUEST pressed; its ATIS came with other keys, and the list, following the words,
    // stood on OEDF's SEND REQUEST: a second Enter would have asked for another airport's.
    [Fact]
    public async Task An_atis_that_came_never_puts_the_pilot_on_another_airports_key()
    {
        using var rig = new Rig("v2_mfd_atc_datis");
        await rig.ReadAsync();
        var asked = rig.Rows.Select((r, i) => (r, i)).Where(x => x.r.StartsWith("SEND REQUEST", StringComparison.Ordinal)).Select(x => x.i).ToList();
        rig.List.SelectedIndex = asked[1];
        await rig.ShowAsync("v2_mfd_datis_two_airports");
        Assert.True(rig.List.SelectedIndex < rig.Rows.FindIndex(r => r.StartsWith("Airport: OEDF", StringComparison.Ordinal)), rig.Selected);
        Assert.True(rig.List.SelectedIndex > rig.Rows.FindIndex(r => r.StartsWith("Airport: OTHH", StringComparison.Ordinal)), rig.Selected);
        Assert.StartsWith("UPDATE OR PRINT", rig.Selected);
    }

    // Live the same day: the menu was gone one reading before the form was drawn, so the window went back to CLEARANCE and stayed there.
    [Fact]
    public async Task A_form_drawn_a_reading_after_its_menu_closed_still_takes_the_pilot_to_its_first_line()
    {
        using var rig = await PickedFromClearance();
        await rig.ShowAsync("v2_mfd_atc_departure_request");
        Assert.StartsWith("DEPARTURE REQUEST", rig.Selected);
    }

    [Fact]
    public async Task But_not_once_the_pilot_has_moved_on()
    {
        using var rig = await PickedFromClearance();
        rig.List.SelectedIndex--;
        string? moved = rig.Selected;
        await rig.ReadAsync();
        await rig.ShowAsync("v2_mfd_atc_departure_request");
        Assert.Equal(moved, rig.Selected);
    }

    // XFR TO MAILBOX, live the same day: the form went, the pilot stood on the page's last row, the FMS message, and heard nothing.
    [Theory]
    [InlineData("XFR TO MAILBOX", true)]
    [InlineData("CANCEL", false)]
    public async Task A_request_that_goes_puts_the_pilot_on_the_menu_of_requests(string key, bool passed)
    {
        using var rig = new Rig("v2_mfd_atc_departure_request_filled");
        await rig.ReadAsync();
        rig.List.SelectedIndex = rig.Rows.FindIndex(r => r.StartsWith(key, StringComparison.Ordinal));
        await rig.ShowAsync("v2_mfd_atc_request");
        Assert.StartsWith("VERTICAL", rig.Selected);
        Assert.Equal(passed, rig.Speech.All.Contains("Passed to the mailbox"));
    }

    private static async Task<Rig> PickedFromClearance()
    {
        var rig = new Rig("v2_mfd_atc_request");
        await rig.ReadAsync();
        await rig.ShowAsync("v2_mfd_atc_request_list_open");
        await rig.ShowAsync("v2_mfd_atc_request");
        Assert.StartsWith("CLEARANCE", rig.Selected);
        return rig;
    }

    // A step key's row stays where it is: what it brought up is said, and the pilot stays on the key to press on.
    [Fact]
    public async Task A_step_key_says_what_it_brought_up_and_keeps_the_pilot_on_it()
    {
        using var rig = new Rig("v2_mfd_data_stored_wpt_2of2");
        await rig.ReadAsync();
        rig.List.SelectedIndex = rig.Rows.IndexOf("Next, button");
        rig.AfterPress = "v2_mfd_data_stored_wpt_next";
        rig.Speech.All.Clear();
        await rig.EnterAsync();
        Assert.Equal(new[] { "WPT IDENT: TST02, WPT IDENT: 2/2" }, rig.Speech.All);
        Assert.Equal("Next, button", rig.Selected);

        rig.Speech.All.Clear();
        await rig.EnterAsync();   // nothing further
        Assert.Equal(new[] { A350MfdWindow.NoStepSaid }, rig.Speech.All);
    }

    // Delete says what the page then shows, not what it was meant to do: a box the aircraft keeps filled (V1) was "Cleared" until 2026-12-25.
    [Fact]
    public async Task Delete_says_cleared_only_once_the_page_shows_it()
    {
        using var rig = new Rig("v2_mfd_fix_info_filled");
        await rig.ReadAsync();
        rig.List.SelectedIndex = rig.Rows.FindIndex(r => r.StartsWith("REF IDENT: NABIX", StringComparison.Ordinal));
        rig.Speech.All.Clear();
        await rig.DeleteAsync();   // the page keeps the name
        Assert.Equal(new[] { "Not cleared, REF IDENT: NABIX" }, rig.Speech.All);

        rig.AfterPress = "v2_mfd_fix_info_empty";
        rig.Speech.All.Clear();
        await rig.DeleteAsync();
        Assert.Equal(new[] { "A/C POSITION INVALID", "Cleared" }, rig.Speech.All);   // the FMS message that came with it first
        Assert.StartsWith("REF IDENT: none", rig.Selected);
    }
}
