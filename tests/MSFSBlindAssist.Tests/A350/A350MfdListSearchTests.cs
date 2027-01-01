using System.Windows.Forms;
using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.Forms.A350;
using Rig = MSFSBlindAssist.Tests.A350.A350MfdWindowRunTests.Rig;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>
/// Letters typed while a list is open on the MFD (live 2026-12-24, OTHH 34L's 22 arrivals under nine rows: TOSN typed on the first
/// screen left the list for "TRANS", then "TO: OTHH"). They search the list's entries alone, and past the rows on screen by paging it
/// with the KCCU's own keys, as Page Down does.
/// </summary>
public class A350MfdListSearchTests
{
    private static readonly string[] Stars =
    {
        "NONE", "ALKA2L", "ALKA2R", "ALKA2V", "HAYA1J", "HAYA2L", "HAYA2R", "HAYA2V", "LAEB1J", "LAEB1L", "LAEB1R", "ORLE1L", "ORLE1R",
        "TOSN2J", "TOSN2L", "TOSN2R", "TOSN2V", "TOVO2L", "TOVO2R", "TOVO2V", "VEDE1J", "VEDE1L",
    };

    /// <summary>The page with its list open, as the aircraft works it: DOWN and UP move the box, then the list under it.</summary>
    private sealed class Fms
    {
        public readonly Rig Rig = new();
        public string[] Entries = Stars;
        public int First, Box;
        public bool Open = true;

        /// <summary>The entry ENTER picked: the boxed one.</summary>
        public string? Picked;

        /// <summary>No row is boxed until a key moves the box: the mouse was on the list.</summary>
        public bool Unboxed;

        /// <summary>The presses the aircraft takes between two draws (a slow one lags behind the keys).</summary>
        public int TakenADraw = int.MaxValue;

        /// <summary>The waits for the end of a typed word, one a letter, not yet over.</summary>
        public readonly List<TaskCompletionSource> Pauses = new();
        private int _taken;

        public Fms()
        {
            Rig.Draw = _ => Draw();
            var wait = Rig.Window.Wait;
            Rig.Window.Wait = ms =>
            {
                if (ms != 1000) return wait(ms);
                Pauses.Add(new TaskCompletionSource());
                return Pauses[^1].Task;
            };
            SynchronizationContext.SetSynchronizationContext(null);   // a pause over goes on at once, in this thread
            _ = Rig.Run("RefreshAsync", true);
        }

        private int Rows => Math.Min(9, Entries.Length);

        private A350DrawCapture Draw()
        {
            for (int n = 0; _taken < Rig.Sent.Count && n < TakenADraw; _taken++)
            {
                if (Rig.Sent[_taken].EndsWith("_DOWN)", StringComparison.Ordinal))
                {
                    if (Box < Rows - 1) Box++;
                    else if (First < Entries.Length - Rows) First++;
                    n++;
                }
                else if (Rig.Sent[_taken].EndsWith("_UP)", StringComparison.Ordinal))
                {
                    if (Box > 0) Box--;
                    else if (First > 0) First--;
                    n++;
                }
                else if (Rig.Sent[_taken].EndsWith("_ENTER)", StringComparison.Ordinal) && Open)
                    (Picked, Open) = (Entries[First + Box], false);
            }
            var white = A350Rgba.Of("white");
            var texts = new List<DrawnText>();
            var elements = new List<DrawnElement>();
            var shapes = new List<DrawnShape>();
            void Key(string cls, string text, float x, float y, float w)
            {
                elements.Add(new DrawnElement(elements.Count + 1, cls, x, y, w, 32, x, y, texts.Count));
                texts.Add(new DrawnText(text, x + 8, y + 22, 0, 0, 0, white));
            }
            Key("BaseUIButton", "TRANS", 620, 350, 120);
            Key("BaseUIButton", "TOWER", 620, 720, 120);
            if (Open)
            {
                for (int i = 0; i < Rows; i++) Key("DropdownButtonUI", Entries[First + i], 420, 399 + 32 * i, 189);
                float high = 32f * Rows, top = 399 + high * First / Entries.Length;
                if (Entries.Length > Rows)
                    shapes.Add(new DrawnShape("fill", 611, top, 631, top + high * Rows / Entries.Length, 0, new A350Rgba(0.4f, 0.4f, 0.44f, 1)));
                if (!Unboxed || _taken > 0) shapes.Add(new DrawnShape("stroke", 420, 399 + 32 * Box, 609, 431 + 32 * Box, 0, A350Rgba.Of("cyan")));
            }
            return new A350DrawCapture("DU_A350 0", texts, Array.Empty<DrawnFrame>(), elements, null, 0) { Shapes = shapes };
        }

        public void Type(string word)
        {
            foreach (char c in word) Rig.Press((Keys)c);
        }

        /// <summary>The pilot stops typing: every letter's pause ends, the last one's as the word's.</summary>
        public void Pause()
        {
            foreach (var pause in Pauses.ToList()) pause.TrySetResult();
            Pauses.Clear();
        }

        public string On => Rig.Window.DisplayList.SelectedItem?.ToString() ?? "";
        public void Stand(string row) => Rig.Window.DisplayList.SelectedIndex =
            Rig.Window.DisplayList.Items.Cast<object>().ToList().FindIndex(i => i.ToString()!.StartsWith(row, StringComparison.Ordinal));
        public int Downs => Rig.Pressed("DOWN");
        public int Ups => Rig.Pressed("UP");
        public IReadOnlyList<string> Said => Rig.Speech.All;
    }

    // A waypoint flown twice in one list: the one stood on is picked, not the first of the name.
    [Fact]
    public async Task Of_two_entries_with_one_name_the_chosen_one_is_picked()
    {
        var fms = new Fms { Entries = Enumerable.Range(0, 12).Select(i => i is 1 or 5 ? "MUXED" : "WPT" + i).ToArray() };
        await fms.Rig.Run("RefreshAsync", true);
        var rows = fms.Rig.Window.DisplayList.Items.Cast<object>().Select(i => i.ToString()!).ToList();
        fms.Rig.Window.DisplayList.SelectedIndex = rows.FindLastIndex(r => r.StartsWith("MUXED", StringComparison.Ordinal));
        await fms.Rig.Run("ActivateAsync");
        Assert.Equal("MUXED", fms.Picked);
        Assert.Equal(5, fms.First + fms.Box);
    }

    [Fact]
    public void Letters_find_the_lists_entry_on_the_screen_without_a_press()
    {
        var fms = new Fms();
        fms.Type("HAYA2R");
        Assert.StartsWith("HAYA2R, button", fms.On);
        fms.Pause();
        Assert.StartsWith("HAYA2R, button", fms.On);
        Assert.Empty(fms.Rig.Sent);
    }

    // TOSN went to "TRANS" and "TO: OTHH", rows of the page outside its open list.
    [Fact]
    public void Letters_never_leave_the_open_list_and_page_it_to_the_entry()
    {
        var fms = new Fms();
        fms.Type("TOSN");
        Assert.StartsWith("NONE, button", fms.On);
        Assert.Equal(0, fms.Downs);          // not before the word is typed: T alone would have paged already
        fms.Pause();
        Assert.StartsWith("TOSN2J, button", fms.On);
        Assert.Equal(8 + 9, fms.Downs);      // one Page Down's presses
        Assert.Contains("Searching for TOSN", fms.Said);
        Assert.Empty(fms.Rig.Clicks);
    }

    [Fact]
    public void An_entry_above_the_rows_shown_is_found_after_the_end()
    {
        var fms = new Fms { First = 9, Box = 8 };
        _ = fms.Rig.Run("RefreshAsync", true);
        fms.Stand("LAEB1L");
        fms.Type("ALKA");
        fms.Pause();
        Assert.StartsWith("ALKA2L, button", fms.On);
        Assert.Equal(0, fms.First);
    }

    [Fact]
    public void With_no_such_entry_the_list_is_left_where_it_was_and_the_pilot_told()
    {
        var fms = new Fms { First = 5 };
        _ = fms.Rig.Run("RefreshAsync", true);
        fms.Stand("HAYA2R");
        fms.Type("XYZ");
        fms.Pause();
        Assert.StartsWith("HAYA2R, button", fms.On);
        Assert.Equal(5, fms.First);
        Assert.Equal("XYZ is not in the list", fms.Said[^1]);
        Assert.InRange(fms.Downs + fms.Ups, 1, 3 * Stars.Length + 6 * 9);
    }

    [Fact]
    public void A_short_list_is_only_read()
    {
        var fms = new Fms { Entries = new[] { "NONE", "34L", "34R" } };
        _ = fms.Rig.Run("RefreshAsync", true);
        fms.Type("16");
        fms.Pause();
        Assert.Empty(fms.Rig.Sent);
        Assert.Equal(new[] { "16 is not in the list" }, fms.Said);
        fms.Rig.Press(Keys.NumPad3);
        fms.Rig.Press(Keys.D4 | Keys.Shift);   // a digit, on every keyboard
        fms.Rig.Press(Keys.R);
        Assert.StartsWith("34R, button", fms.On);
    }

    // The aircraft takes the keys a few at a time: the list is read once it has stopped, not in the middle of its way.
    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void A_slow_fms_is_waited_for(int takenADraw)
    {
        var fms = new Fms { TakenADraw = takenADraw };
        fms.Type("VEDE1L");
        fms.Pause();
        Assert.StartsWith("VEDE1L, button", fms.On);
        Assert.Equal(13, fms.First);
        Assert.Equal(8 + 9 + 4, fms.Downs);
    }

    [Fact]
    public void An_fms_that_does_not_answer_is_said_and_no_more_is_pressed()
    {
        var fms = new Fms { TakenADraw = 0 };
        fms.Type("TOSN");
        fms.Pause();
        Assert.Equal(8 + 9, fms.Downs);
        Assert.Equal("The MFD's list did not move", fms.Said[^1]);
        Assert.StartsWith("NONE, button", fms.On);
    }

    [Theory]
    [InlineData(Keys.Escape)]
    [InlineData(Keys.Enter)]
    [InlineData(Keys.Down)]
    [InlineData(Keys.A)]
    [InlineData(Keys.Alt | Keys.F)]
    public void Any_key_stops_the_search_and_does_nothing_else(Keys key)
    {
        var fms = new Fms();
        fms.Rig.AtWait = _ => { if (fms.Downs == 3) fms.Rig.Press(key); };
        fms.Type("TOSN");
        fms.Pause();
        Assert.Equal(3, fms.Downs);
        Assert.Equal("Search stopped", fms.Said[^1]);
        Assert.Equal(0, fms.Rig.Pressed("FPLAN"));
        Assert.Empty(fms.Rig.Clicks);
        Assert.False(fms.Rig.Window.IsDisposed);
        fms.Rig.AtWait = null;
        fms.Type("LAEB");                    // and the next word is a word of its own
        Assert.StartsWith("LAEB1J, button", fms.On);
    }

    // A pilot hushing the screen reader with Control does not stop it.
    [Fact]
    public void A_modifier_alone_stops_nothing()
    {
        var fms = new Fms();
        fms.Rig.AtWait = _ => { if (fms.Downs == 3) fms.Rig.Press(Keys.ControlKey | Keys.Control); };
        fms.Type("TOSN");
        fms.Pause();
        Assert.StartsWith("TOSN2J, button", fms.On);
    }

    // HAYA2R clicked with the list back at its top picked TOSN2R, which had stood there a screen further down (OTHH, 2026-12-25).
    [Theory]
    [InlineData("HAYA2R", 0, 0, false)]
    [InlineData("ALKA2L", 0, 8, false)]
    [InlineData("TOVO2L", 9, 8, false)]
    [InlineData("TOSN2J", 9, 8, false)]
    [InlineData("HAYA2L", 0, 0, true)]
    [InlineData("NONE", 0, 3, true)]
    public void An_entry_of_a_long_list_is_picked_by_the_keys_never_by_a_click(string entry, int first, int box, bool unboxed)
    {
        var fms = new Fms { First = first, Box = box, Unboxed = unboxed };
        _ = fms.Rig.Run("RefreshAsync", true);
        fms.Stand(entry + ", button");
        fms.Rig.Press(Keys.Enter);
        _ = fms.Rig.Run("RefreshAsync", true);
        Assert.Equal(entry, fms.Picked);
        Assert.Empty(fms.Rig.Clicks);
        Assert.Equal(1, fms.Rig.Pressed("ENTER"));
    }

    // Keys the aircraft takes late: ENTER waits until the box stands on the entry.
    [Fact]
    public void A_slow_aircrafts_box_is_waited_for()
    {
        var fms = new Fms { TakenADraw = 1 };
        fms.Stand("HAYA2V, button");
        fms.Rig.Press(Keys.Enter);
        _ = fms.Rig.Run("RefreshAsync", true);
        Assert.Equal("HAYA2V", fms.Picked);
    }

    [Fact]
    public void A_box_that_does_not_move_picks_nothing_and_says_so()
    {
        var fms = new Fms { TakenADraw = 0 };
        fms.Stand("HAYA2R, button");
        fms.Rig.Press(Keys.Enter);
        Assert.Equal(0, fms.Rig.Pressed("ENTER"));
        Assert.Equal("The MFD's list did not move", fms.Said[^1]);
        Assert.StartsWith("HAYA2R, button", fms.On);
    }

    [Fact]
    public void A_list_that_moved_since_it_was_read_picks_nothing()
    {
        var fms = new Fms();
        fms.Stand("HAYA2R, button");
        fms.First = 13;
        fms.Rig.Press(Keys.Enter);
        Assert.Equal("The MFD's list has moved: nothing was chosen. Choose again.", fms.Said[^1]);
        Assert.Empty(fms.Rig.Sent);
        Assert.Empty(fms.Rig.Clicks);
    }

    // With every entry on screen none has another's old place.
    [Fact]
    public void A_short_lists_entry_is_clicked()
    {
        var fms = new Fms { Entries = Stars[..5] };
        _ = fms.Rig.Run("RefreshAsync", true);
        fms.Stand("HAYA1J, button");
        fms.Rig.Press(Keys.Enter);
        Assert.Single(fms.Rig.Clicks);
        Assert.Equal(0, fms.Rig.Pressed("ENTER"));
    }

    // Enter right after the word would have chosen the entry the pilot still stood on.
    [Fact]
    public void Enter_on_a_word_not_yet_found_searches_for_it_and_chooses_nothing()
    {
        var fms = new Fms();
        fms.Type("TOSN2V");
        fms.Rig.Press(Keys.Enter);
        Assert.StartsWith("TOSN2V, button", fms.On);
        Assert.Empty(fms.Rig.Clicks);
        int downs = fms.Downs;
        fms.Pause();                         // the word's own pause, over later, starts no second search
        Assert.Equal(downs, fms.Downs);
    }

    [Fact]
    public void The_same_letter_again_goes_to_the_next_entry()
    {
        var fms = new Fms();
        fms.Type("H");
        Assert.StartsWith("HAYA1J, button", fms.On);
        fms.Type("H");
        Assert.StartsWith("HAYA2L, button", fms.On);
    }

    [Fact]
    public void The_search_stops_with_the_window()
    {
        var fms = new Fms();
        fms.Rig.AtWait = _ => { if (fms.Downs == 3) fms.Rig.Window.Dispose(); };
        fms.Type("TOSN");
        fms.Pause();
        Assert.Equal(3, fms.Downs);
    }

    [Fact]
    public void A_list_that_closes_during_the_search_ends_it()
    {
        var fms = new Fms();
        fms.Rig.AtWait = _ => { if (fms.Downs == 17) fms.Open = false; };
        fms.Type("TOSN");
        fms.Pause();
        Assert.Equal(17, fms.Downs);
        Assert.Equal("The list has closed", fms.Said[^1]);
    }

    // A sighted pilot sees the scroll bar: the row at the list's edge says the list goes on past it.
    [Fact]
    public void The_rows_at_the_edge_say_the_list_goes_on()
    {
        var fms = new Fms { First = 9 };
        _ = fms.Rig.Run("RefreshAsync", true);
        var rows = fms.Rig.Window.DisplayList.Items.Cast<object>().Select(i => i.ToString()!).ToList();
        Assert.Contains("LAEB1L, button, highlighted, more above", rows);
        Assert.Contains("TOVO2L, button, more below", rows);
        Assert.Equal(2, rows.Count(r => r.Contains(", more ", StringComparison.Ordinal)));

        fms.First = 0;
        _ = fms.Rig.Run("RefreshAsync", true);
        rows = fms.Rig.Window.DisplayList.Items.Cast<object>().Select(i => i.ToString()!).ToList();
        Assert.Equal("LAEB1J, button, more below", rows.Single(r => r.Contains(", more ", StringComparison.Ordinal)));
    }

    // With no list open the letters stay the list box's own, over every row.
    [Fact]
    public void With_no_list_open_nothing_changes()
    {
        var fms = new Fms { Open = false };
        _ = fms.Rig.Run("RefreshAsync", true);
        fms.Type("TOSN");
        fms.Pause();
        Assert.Empty(fms.Rig.Sent);
        Assert.Empty(fms.Said);
    }
}
