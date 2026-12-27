using System.Globalization;
using System.Windows.Forms;
using MSFSBlindAssist.Controls;
using MSFSBlindAssist.Forms;
using MSFSBlindAssist.Forms.BBS757;

namespace MSFSBlindAssist.Tests;

/// <summary>Letters typed in a drop-down box or a list choose the item that starts with all of them (OEJN, 24 December 2026:
/// "34L" typed in the Landing Exit Planner's runway box chose 34C).</summary>
public class ListTypeAheadTests
{
    private static readonly string[] Runways = { "16C", "16L", "16R", "34C", "34L", "34R" };

    private sealed class SilentBridge : MSFSBlindAssist.SimConnect.IMcduBridge
    {
        public event EventHandler<MSFSBlindAssist.SimConnect.EFBStateUpdateEventArgs>? StateUpdated { add { } remove { } }
        public bool IsBridgeConnected => false;
        public void EnqueueCommand(string command, Dictionary<string, string>? payload = null) { }
    }

    /// <summary>One filter with its own clock, typing into controls of a form that is never shown.</summary>
    private sealed class Typist
    {
        private readonly ListTypeAhead _filter;
        private long _now = 1000;

        public Typist() => _filter = new ListTypeAhead(() => _now);

        public void Wait(long ms) => _now += ms;

        /// <summary>Whether each letter was taken by the filter; one that was not goes on to Windows in the app.</summary>
        public bool[] Type(Control control, string letters) => letters.Select(c =>
        {
            _now += 200;
            var m = Message.Create(control.Handle, 0x0102, c, 0);
            return _filter.PreFilterMessage(ref m);
        }).ToArray();

        /// <summary>A message that is no letter (a key going down, a click): Tab, Enter and Escape reach a form as these alone.</summary>
        public bool Send(Control control, int message, Keys key = Keys.None)
        {
            var m = Message.Create(control.Handle, message, (nint)(int)key, 0);
            return _filter.PreFilterMessage(ref m);
        }
    }

    private static void OnForm(Control control, Action<Typist> test)
    {
        Exception? failed = null;
        var thread = new Thread(() =>
        {
            try
            {
                using var form = new Form();
                form.Controls.Add(control);
                _ = form.Handle;
                _ = control.Handle;
                test(new Typist());
            }
            catch (Exception ex) { failed = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(20000));
        if (failed != null) throw new Xunit.Sdk.XunitException(failed.ToString());
    }

    /// <summary>A control in the app's own message loop: keys go down as Windows posts them, through the filter and on to the control.
    /// Gives the test a way to type, and what the app's handler for uncaught exceptions got.</summary>
    private static void InTheApp(Func<ListControl> make, Action<ListControl, Action<string>, List<string>> test)
    {
        Exception? failed = null;
        var thread = new Thread(() =>
        {
            var filter = new ListTypeAhead();
            var caught = new List<string>();
            try
            {
                Application.EnableVisualStyles();
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException, threadScope: true);
                Application.ThreadException += (_, e) => caught.Add(e.Exception.Message);
                Application.AddMessageFilter(filter);
                using var form = new Form();
                var control = make();
                form.Controls.Add(control);
                _ = form.Handle;
                _ = control.Handle;
                test(control, text =>
                {
                    foreach (char c in text)
                    {
                        PostMessage(control.Handle, 0x0100, char.ToUpperInvariant(c), 0);
                        Application.DoEvents();
                    }
                }, caught);
            }
            catch (Exception ex) { failed = ex; }
            finally { Application.RemoveMessageFilter(filter); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(20000));
        if (failed != null) throw new Xunit.Sdk.XunitException(failed.ToString());
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern bool PostMessage(IntPtr hWnd, int msg, nint wParam, nint lParam);

    // Every choice in a closed box is the pilot's: on an aircraft's panel each one moves the switch.
    [Theory]
    [InlineData(false, "34C,34L")]          // "3" is Windows' own pick, "34" stands on it, "34L" moves on
    [InlineData(true, "34C")]               // a panel's box: "3", then nothing begins with 4 or L
    public void Real_keys_choose_what_they_say(bool panel, string chosen) => InTheApp(
        () => With(panel ? new PanelComboBox() : new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList }, Runways),
        (control, type, _) =>
        {
            var box = (ComboBox)control;
            var picks = new List<string>();
            box.SelectionChangeCommitted += (_, _) => picks.Add((string)box.SelectedItem!);
            type("34l");
            Assert.Equal(chosen, string.Join(",", picks));
        });

    /// <summary>The aircraft's panels build no plain drop-down box: a typed word would move the switch at every letter.</summary>
    [Fact]
    public void Every_box_of_a_panel_is_a_PanelComboBox()
    {
        string code = File.ReadAllText(Path.Combine(ClaudeContextBudgetTests.RepoRoot(), "MSFSBlindAssist", "MainForm.PanelBuilder.cs"));
        Assert.DoesNotContain("new ComboBox", code);
        Assert.Equal(4, System.Text.RegularExpressions.Regex.Count(code, @"new PanelComboBox\b"));
    }

    // Windows Forms catches what a control's own handler throws; the filter runs outside of that, and the app closed.
    [Fact]
    public void A_handler_that_fails_does_not_close_the_app() => InTheApp(() => With(new ListBox(), Runways), (control, type, caught) =>
    {
        var list = (ListBox)control;
        list.SelectedIndexChanged += (_, _) => { if (list.SelectedIndex == 4) throw new InvalidOperationException("no aircraft"); };
        type("34l");
        Assert.Equal(new[] { "no aircraft" }, caught);
        type("6");
        Assert.Single(caught);
    });

    private static T With<T>(T control, params string[] items) where T : ListControl
    {
        if (control is ComboBox box) box.Items.AddRange(items);
        else ((ListBox)(object)control).Items.AddRange(items);
        return control;
    }

    [Theory]
    [InlineData(3, "34", 3)]    // the chosen one still fits
    [InlineData(3, "34L", 4)]
    [InlineData(4, "34C", 3)]   // round the end
    [InlineData(-1, "34r", 5)]  // nothing chosen yet, a small letter
    [InlineData(0, "35", -1)]
    public void The_item_that_starts_with_all_the_letters_is_chosen(int current, string typed, int expected) =>
        Assert.Equal(expected, ListTypeAhead.Find(Runways, current, typed));

    // A stand reads "A 5 - Gate": its spaces are not typed. A row that starts with the letters as typed comes before one that does so
    // only without its spaces, and the whole name before a longer one, also when the longer one is chosen (after "A").
    [Theory]
    [InlineData(-1, "A5", 1)]
    [InlineData(2, "A5", 1)]
    [InlineData(2, "A50", 2)]
    [InlineData(0, "a 5", 1)]
    [InlineData(0, "A1", 0)]
    [InlineData(0, "A6", 4)]
    [InlineData(4, "B5", 3)]
    [InlineData(0, "A9", -1)]
    public void A_stand_is_found_without_its_spaces(int current, string typed, int expected) =>
        Assert.Equal(expected, ListTypeAhead.Find(
            new[] { "A 1 - Gate Heavy", "A 5 - Gate Heavy (Jetway)", "A 50 - Ramp GA", "B 5A - Gate Medium", "A6 (A 60 - Gate Heavy)", "A 6 - Gate Heavy" },
            current, typed));

    [Fact]
    public void Typing_a_stand_in_the_open_box_lands_on_it()
    {
        var box = With(new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList }, "A 1 - Gate Heavy", "A 5 - Gate Heavy", "A 50 - Ramp GA");
        OnForm(box, typist =>
        {
            box.SelectedIndex = 2;   // as Windows leaves it after "A", pressed on A 5
            Assert.Equal(new[] { false, true }, typist.Type(box, "A5"));
            Assert.Equal(1, box.SelectedIndex);
            Assert.Equal(new[] { true }, typist.Type(box, "0"));
            Assert.Equal(2, box.SelectedIndex);
        });
    }

    // The Taxi Guidance window lists the taxiways a taxiway meets by distance, S1 before S: one letter chose S1 (OTHH, 2026-12-26).
    private static readonly string[] Taxiways = { "L5", "S1", "M", "S", "S4", "s 5" };

    [Theory]
    [InlineData('s', 3)]
    [InlineData('S', 3)]
    [InlineData('L', -1)]  // no taxiway L: Windows' own way
    public void One_letter_that_is_a_whole_name_chooses_it(char typed, int expected) =>
        Assert.Equal(expected, ListTypeAhead.WholeName(Taxiways, typed));

    // The window keeps the last taxiway: with S chosen a new S went on to S1, and with S1 chosen to S4 (OTHH, 2026-12-26).
    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(4)]
    public void A_new_entry_lands_on_the_name_whichever_was_chosen_and_the_same_letter_goes_on(int chosen)
    {
        var box = With(new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList }, Taxiways);
        OnForm(box, typist =>
        {
            box.SelectedIndex = chosen;
            Assert.Equal(new[] { true }, typist.Type(box, "S"));
            Assert.Equal(3, box.SelectedIndex);
            typist.Wait(ListTypeAhead.PauseMs * 5);                 // however long the pilot listened
            Assert.Equal(new[] { false }, typist.Type(box, "S"));   // Windows goes on to the next
            Assert.Equal(new[] { false }, typist.Type(box, "s"));
        });
    }

    [Theory]
    [InlineData(0x0100, Keys.Tab, false)]
    [InlineData(0x0100, Keys.Enter, false)]
    [InlineData(0x0100, Keys.Escape, false)]
    [InlineData(0x0100, Keys.Space, true)]    // a key in another control: the Add Step button gives the box the focus again
    [InlineData(0x0104, Keys.D, false)]       // Alt+letter
    [InlineData(0x0201, Keys.None, false)]    // a click
    public void Leaving_the_box_starts_a_new_entry(int message, Keys key, bool elsewhere)
    {
        var box = With(new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList }, Taxiways);
        OnForm(box, typist =>
        {
            typist.Type(box, "S");
            box.SelectedIndex = 1;
            using var button = new Button();
            Assert.False(typist.Send(elsewhere ? button : box, message, key));
            Assert.Equal(new[] { true }, typist.Type(box, "S"));
            Assert.Equal(3, box.SelectedIndex);
        });
    }

    [Fact]
    public void The_letter_itself_going_down_does_not()
    {
        var box = With(new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList }, Taxiways);
        OnForm(box, typist =>
        {
            typist.Type(box, "S");
            Assert.False(typist.Send(box, 0x0100, Keys.S));
            Assert.Equal(new[] { false }, typist.Type(box, "S"));
        });
    }

    // S chosen, then arrowed away from: S is the way back to it.
    [Theory]
    [InlineData(Keys.Down)]
    [InlineData(Keys.Up)]
    [InlineData(Keys.Home)]
    [InlineData(Keys.PageDown)]
    public void Arrowing_away_starts_a_new_entry(Keys key)
    {
        var box = With(new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList }, Taxiways);
        OnForm(box, typist =>
        {
            typist.Type(box, "S");
            Assert.False(typist.Send(box, 0x0100, key));
            box.SelectedIndex = 4;
            Assert.Equal(new[] { true }, typist.Type(box, "S"));
            Assert.Equal(3, box.SelectedIndex);
        });
    }

    // The app is busy for a moment after "3" (a runway list that is read anew): 4 was pressed at once all the same.
    [Fact]
    public void The_pause_is_the_pilots_not_the_apps()
    {
        var box = With(new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList }, Runways);
        OnForm(box, typist =>
        {
            box.SelectedIndex = 0;
            typist.Type(box, "1");
            typist.Wait(300);
            typist.Send(box, 0x0100, Keys.D6);      // pressed
            typist.Wait(ListTypeAhead.PauseMs * 2); // and only now read
            Assert.Equal(new[] { true }, typist.Type(box, "6"));
        });
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    public void Typing_a_one_letter_taxiway_lands_on_it(bool open, int commits)
    {
        var box = With(new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList }, Taxiways);
        OnForm(box, typist =>
        {
            box.DroppedDown = open;
            int changed = 0, committed = 0;
            box.SelectedIndexChanged += (_, _) => changed++;
            box.SelectionChangeCommitted += (_, _) => committed++;
            Assert.Equal(new[] { true }, typist.Type(box, "S"));
            Assert.Equal((3, 1, commits), (box.SelectedIndex, changed, committed));
            Assert.Equal(new[] { true }, typist.Type(box, "4"));   // the word goes on
            Assert.Equal(4, box.SelectedIndex);
            typist.Wait(ListTypeAhead.PauseMs);
            Assert.Equal(new[] { true }, typist.Type(box, "S"));   // a new word: S again, not the one after S4
            Assert.Equal(3, box.SelectedIndex);
        });
    }

    [Fact]
    public void An_empty_list_has_none() => Assert.Equal(-1, ListTypeAhead.Find(Array.Empty<string>(), -1, "3"));

    // By the PC's own rules a small i is no capital I under a Turkish Windows, and "ils" found no "ILS".
    [Fact]
    public void Letters_match_the_same_under_every_Windows_language()
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("tr-TR");
            Assert.Equal(1, ListTypeAhead.Find(new[] { "RNAV 34L", "ILS 34L" }, 0, "il"));
        }
        finally { CultureInfo.CurrentCulture = before; }
    }

    // Windows says that the pilot chose it (SelectionChangeCommitted) at each letter in a closed box, and in an open one only
    // when Enter closes it (measured 2026-12-24).
    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    public void Typing_a_runway_in_a_box_raises_the_events_Windows_raises(bool open, int commits)
    {
        var box = With(new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList }, Runways);
        OnForm(box, typist =>
        {
            box.SelectedIndex = 3;   // as Windows leaves it after "3"
            box.DroppedDown = open;
            Assert.Equal(open, box.DroppedDown);
            int changed = 0, committed = 0;
            box.SelectedIndexChanged += (_, _) => changed++;
            box.SelectionChangeCommitted += (_, _) => committed++;
            Assert.Equal(new[] { false, true, true }, typist.Type(box, "34L"));
            Assert.Equal((4, 1, commits), (box.SelectedIndex, changed, committed));
        });
    }

    // The teleport and destination runway lists begin every row with "Runway": the space is part of the word.
    [Theory]
    [InlineData("", "34L")]
    [InlineData("Runway ", "runway 34l")]
    public void Typing_a_runway_in_a_list_chooses_it_and_says_so_once(string start, string typed)
    {
        var list = With(new ListBox(), Runways.Select(r => start + r).ToArray());
        OnForm(list, typist =>
        {
            list.SelectedIndex = 3;
            int changed = 0;
            list.SelectedIndexChanged += (_, _) => changed++;
            Assert.Equal(typed.Select((_, i) => i > 0), typist.Type(list, typed));
            Assert.Equal((4, 1), (list.SelectedIndex, changed));
        });
    }

    // Live 2026-12-24: "34R" typed in the A350 MFD's open runway list ended on RETURN, and Enter left the page.
    [Fact]
    public void A_display_list_takes_a_typed_word_until_a_pause()
    {
        var list = new DisplayListBox();
        list.SetLines(new[] { "RWY, combo box, expanded", "16L 4850M, button", "34L 4250M, button", "34R 4850M, button", "RETURN, button" });
        OnForm(list, typist =>
        {
            list.SelectedIndex = 2;
            Assert.Equal(new[] { false, true, true }, typist.Type(list, "34r"));
            Assert.Equal(3, list.SelectedIndex);
            typist.Wait(ListTypeAhead.PauseMs);
            Assert.Equal(new[] { false, false }, typist.Type(list, "rx"));   // a new word, then a letter no row goes on with
            Assert.Equal(3, list.SelectedIndex);
        });
    }

    [Fact]
    public void A_word_begun_in_one_list_does_not_go_on_in_another()
    {
        var first = With(new ListBox(), Runways);
        var second = With(new ListBox(), Runways);
        first.Controls.Add(second);
        OnForm(first, typist =>
        {
            typist.Type(first, "3");
            Assert.Equal(new[] { false }, typist.Type(second, "4"));
        });
    }

    // The radio panels, the GSX menu, the MCDU and CDU lists; and a letter in a checked list changes the row's check mark.
    public static TheoryData<string> LeftAlone => new() { "suppressed", "one letter", "first letter", "checked", "edit box", "panel" };

    [Theory]
    [MemberData(nameof(LeftAlone))]
    public void A_control_whose_letters_mean_something_else_keeps_every_one(string which)
    {
        ListControl control = which switch
        {
            "suppressed" => new DisplayListBox { SuppressTypeAhead = true },
            "one letter" => new DisplayListBox { TakesTypedWords = false },
            "first letter" => new FirstLetterListBox(),
            "checked" => new CheckedListBox { CheckOnClick = true },
            "panel" => new PanelComboBox(),
            _ => new ComboBox { DropDownStyle = ComboBoxStyle.DropDown },
        };
        With(control, Runways);
        OnForm(control, typist => Assert.Equal(new[] { false, false, false }, typist.Type(control, "34L")));
    }

    // A letter taken by the filter never reaches the box's OnKeyPress, which is what refuses it while it is locked.
    [Fact]
    public void A_locked_757_settings_box_refuses_every_letter_itself()
    {
        var box = With(new Bbs757LockableComboBox(), Runways);
        OnForm(box, typist =>
        {
            box.SelectedIndex = 3;
            box.Locked = true;
            Assert.Equal(new[] { false, false, false }, typist.Type(box, "34L"));
            Assert.Equal(3, box.SelectedIndex);
            box.Locked = false;
            typist.Wait(ListTypeAhead.PauseMs);
            Assert.Equal(new[] { false, true, true }, typist.Type(box, "34L"));
            Assert.Equal(4, box.SelectedIndex);
        });
    }

    // The A380 has no MCDU: its window shows the MFD's page, whose open lists (runways, arrivals) read as the A350's do.
    [Fact]
    public void The_a380s_mfd_list_takes_a_typed_word()
    {
        Exception? failed = null;
        var thread = new Thread(() =>
        {
            try
            {
                using var form = new MSFSBlindAssist.Forms.FBWA380.FBWA380MCDUForm(new SilentBridge(), new SpeechCapture());
                var list = form.Controls.OfType<ListBox>().Single();
                Assert.False(list is ITypedWordTarget { TakesTypedWords: false });
                _ = form.Handle;
                _ = list.Handle;
                list.Items.AddRange(new object[] { "RWY: 34L, combo box, expanded", "34L 4250M, option", "34R 4850M, option", "RETURN, button" });
                list.SelectedIndex = 1;
                Assert.Equal(new[] { false, true, true }, new Typist().Type(list, "34R"));
                Assert.Equal(2, list.SelectedIndex);
            }
            catch (Exception ex) { failed = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(20000));
        if (failed != null) throw new Xunit.Sdk.XunitException(failed.ToString());
    }

    /// <summary>An MCDU or CDU screen built as a plain ListBox, or as a DisplayListBox that does not opt out, would take typed words
    /// (the A380's MFD window should).</summary>
    [Fact]
    public void No_flight_computer_window_builds_a_plain_list()
    {
        var plain = Directory.GetFiles(Path.Combine(ClaudeContextBudgetTests.RepoRoot(), "MSFSBlindAssist", "Forms"), "*.cs", SearchOption.AllDirectories)
            .Where(f => System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(f), "(?i)(?<!d)cdu|fmcform"))
            .Where(f => Path.GetFileName(f) != "FBWA380MCDUForm.cs")   // the A380's MFD: a page as lines, no letter is a key
            .ToList();
        Assert.True(plain.Count >= 10, "the windows moved: " + plain.Count);
        Assert.Empty(plain.Where(f => System.Text.RegularExpressions.Regex.IsMatch(File.ReadAllText(f),
            @"new (System\.Windows\.Forms\.)?ListBox\b|new ([\w.]+\.)?DisplayListBox\b(?!\s*(\(\)\s*)?\{[^}]*\b(TakesTypedWords = false|SuppressTypeAhead = true))"))
            .Select(Path.GetFileName));
    }
}
