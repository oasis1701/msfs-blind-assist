using System.Reflection;
using System.Windows.Forms;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.Forms.A350;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>
/// The RMP window's STBY RAD NAV key: the only way to the RMP's LS and VOR pages. The cockpit's key has no input
/// event, so the button writes the variable its RMP reads, shows that variable's state, and says the state only once it reads back.
/// </summary>
public class A350RmpWindowStbyRadNavTests
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

    private static readonly MethodInfo ProcessKey = typeof(A350RmpWindow).GetMethod("ProcessCmdKey", Hidden)!;

    private sealed class Rig : IDisposable
    {
        private readonly List<string> _sent = new();
        private long _now;
        public readonly SpeechCapture Speech = new();
        public A350DrawCapture? Screen = A350Fixtures.Capture("v2_rmp1_nav.json");
        public readonly double?[] Mode = { 0, 0, 0 };
        public bool CanWrite = true, Obeys = true, Dark;
        public readonly A350RmpWindow Window;

        public Rig()
        {
            Window = new A350RmpWindow(_ => Screen, _ => Task.FromResult(Screen), _ => Dark, Take, Speech,
                canWrite: () => CanWrite, radioMode: rmp => Mode[rmp - 1])
            {
                Clock = () => Interlocked.Read(ref _now),
                Delay = async ms => { await Task.Delay(1); Interlocked.Add(ref _now, ms); },
            };
            Press(Keys.F5);
        }

        private void Take(string rpn)
        {
            if (Obeys)
                for (int rmp = 1; rmp <= 3; rmp++)
                    foreach (bool on in new[] { false, true })
                        if (rpn == A350Rmp.StbyRadNav(rmp, on)) Mode[rmp - 1] = on ? 1 : 0;
            lock (_sent) _sent.Add(rpn);
        }

        public Button Key => Window.KeyButtons[^1];
        public bool Press(Keys keys) => (bool)ProcessKey.Invoke(Window, new object[] { new Message(), keys })!;
        public void Click() => typeof(Control).GetMethod("OnClick", Hidden)!.Invoke(Key, new object[] { EventArgs.Empty });
        public string[] Sent { get { lock (_sent) return _sent.ToArray(); } }
        public string[] Said { get { lock (Speech.Interrupts) return Speech.Interrupts.ToArray(); } }
        public string[] SaidOfTheKey { get { lock (Speech.All) return Speech.All.Where(s => s.StartsWith("STBY", StringComparison.Ordinal)).ToArray(); } }

        /// <summary>The window closed as Escape closes it, with none put on the screen.</summary>
        public void Close()
        {
            typeof(A350RmpWindow).GetMethod("OnFormClosed", Hidden)!.Invoke(Window, new object[] { new FormClosedEventArgs(CloseReason.UserClosing) });
            Window.Dispose();
        }

        public void Dispose() => Window.Dispose();
    }

    private static async Task Until(Func<bool> met)
    {
        var limit = DateTime.UtcNow.AddSeconds(20);
        while (!met())
        {
            Assert.True(DateTime.UtcNow < limit, "the window never got that far");
            await Task.Delay(10);
        }
    }

    [Fact]
    public void The_button_shows_the_state_of_the_rmp_picked()
    {
        using var rig = new Rig();
        Assert.Equal("STBY &RAD NAV: Off", rig.Key.Text);
        rig.Mode[1] = 1;
        rig.Window.SideBox.SelectedIndex = 1;
        Assert.Equal("STBY &RAD NAV: On", rig.Key.Text);
        rig.Mode[2] = null;   // not read yet: never a guessed state
        rig.Window.SideBox.SelectedIndex = 2;
        Assert.Equal("STBY &RAD NAV", rig.Key.Text);
    }

    [Theory]
    [InlineData(1, "INI_CPT_RADIO_MODE")]
    [InlineData(2, "INI_FO_RADIO_MODE")]
    [InlineData(3, "INI_OVHD_RADIO_MODE")]
    public async Task The_key_turns_its_own_rmps_variable_over_and_says_the_state_read_back(int rmp, string variable)
    {
        using var rig = new Rig();
        rig.Window.SideBox.SelectedIndex = rmp - 1;
        Assert.True(rig.Press(Keys.Alt | Keys.R));
        await Until(() => rig.Said.Length == 1);
        Assert.Equal("STBY RAD NAV: On", rig.Said[0]);
        Assert.Equal("STBY &RAD NAV: On", rig.Key.Text);
        rig.Press(Keys.Alt | Keys.R);
        await Until(() => rig.Said.Length == 2);
        Assert.Equal("STBY RAD NAV: Off", rig.Said[1]);
        Assert.Equal(new[] { $"1 (>L:{variable})", $"0 (>L:{variable})" }, rig.Sent);
    }

    // The screen reader says the focused button's new text: said by the window too, it would be heard twice ([CORE-7]).
    [Fact]
    public async Task Pressed_on_the_button_itself_only_its_text_changes()
    {
        using var rig = new Rig();
        rig.Window.ActiveControl = rig.Key;
        rig.Click();
        await Until(() => rig.Key.Text == "STBY &RAD NAV: On");
        await Task.Delay(100);
        Assert.Empty(rig.Said);
        Assert.Equal(new[] { "1 (>L:INI_CPT_RADIO_MODE)" }, rig.Sent);
    }

    [Fact]
    public async Task Two_quick_presses_turn_it_over_twice()
    {
        using var rig = new Rig { Obeys = false };   // the stream has not come back between the two
        rig.Press(Keys.Alt | Keys.R);
        rig.Press(Keys.Alt | Keys.R);
        await Until(() => rig.Sent.Length == 2);
        Assert.Equal(new[] { "1 (>L:INI_CPT_RADIO_MODE)", "0 (>L:INI_CPT_RADIO_MODE)" }, rig.Sent);
    }

    [Fact]
    public async Task A_press_the_aircraft_does_not_take_is_said()
    {
        using var rig = new Rig { Obeys = false };
        rig.Press(Keys.Alt | Keys.R);
        await Until(() => rig.Said.Length == 1);
        Assert.Equal("STBY RAD NAV not changed: Off", rig.Said[0]);
        rig.Obeys = true;   // the next press starts from the state shown, not from the one asked for in vain
        rig.Press(Keys.Alt | Keys.R);
        await Until(() => rig.Said.Length == 2);
        Assert.Equal("STBY RAD NAV: On", rig.Said[1]);
    }

    [Theory]
    [InlineData(true)]    // its state not read yet
    [InlineData(false)]   // no way to write
    public async Task With_no_state_or_no_way_to_write_it_is_unavailable(bool unread)
    {
        using var rig = new Rig { CanWrite = unread };
        if (unread) rig.Mode[0] = null;
        rig.Press(Keys.Alt | Keys.R);
        Assert.Equal("STBY RAD NAV unavailable", rig.Said[^1]);
        await Task.Delay(300);
        Assert.Empty(rig.Sent);
    }

    // The variable can be written while the RMP has no power: it read back "On" beside a dark screen.
    [Fact]
    public async Task On_a_dark_rmp_it_says_so_and_sends_nothing()
    {
        using var rig = new Rig { Dark = true };
        rig.Press(Keys.Alt | Keys.R);
        Assert.Equal("STBY RAD NAV unavailable: the RMP is dark", rig.Said[^1]);
        await Task.Delay(300);
        Assert.Empty(rig.Sent);
    }

    // While it is on the FMS tunes no navaid, and with the window closed nothing else shows it.
    [Fact]
    public void Closing_the_window_says_where_it_is_still_on()
    {
        var rig = new Rig();
        rig.Mode[0] = rig.Mode[2] = 1;
        rig.Close();
        Assert.Equal(new[] { "STBY RAD NAV still on: Captain, RMP 3" }, rig.SaidOfTheKey);
    }

    [Theory]
    [InlineData(0.0, true)]    // off
    [InlineData(null, true)]   // not read
    [InlineData(1.0, false)]   // the aircraft is gone: an old reading
    public void Closing_the_window_says_nothing_otherwise(double? mode, bool canWrite)
    {
        var rig = new Rig { CanWrite = canWrite };
        rig.Mode[0] = mode;
        rig.Close();
        Assert.Empty(rig.SaidOfTheKey);
    }

    // Pressed and closed at once: the state read back decides, not the one shown as it closed.
    [Theory]
    [InlineData(0.0, 1.0, true)]
    [InlineData(1.0, 0.0, false)]
    [InlineData(1.0, 1.0, true)]    // switched off in vain
    public async Task Closed_right_after_the_key_it_goes_by_the_state_read_back(double before, double after, bool said)
    {
        var rig = new Rig { Obeys = false };   // the stream has not come back as the window closes
        rig.Mode[0] = before;
        rig.Press(Keys.Alt | Keys.R);
        rig.Close();
        Assert.Empty(rig.SaidOfTheKey);
        rig.Mode[0] = after;
        if (said) await Until(() => rig.SaidOfTheKey.Length > 0);
        await Task.Delay(300);
        Assert.Equal(said ? new[] { "STBY RAD NAV still on: Captain" } : Array.Empty<string>(), rig.SaidOfTheKey);
    }

    // As every other key of the window, it deletes a frequency typed and not loaded first, and ends a squawk begun with Alt+T.
    [Fact]
    public async Task What_was_typed_and_not_loaded_is_deleted_first()
    {
        using var rig = new Rig();
        rig.Screen = A350Fixtures.Capture("v2_rmp1_vhf.json");
        rig.Press(Keys.F5);
        rig.Window.TypeCharacter('2');
        rig.Press(Keys.Alt | Keys.R);
        await Until(() => rig.Said.Contains("STBY RAD NAV: On"));
        Assert.Contains("2 cleared", rig.Said);
        Assert.Equal(new[] { A350Rmp.Press(1, "CLR"), "1 (>L:INI_CPT_RADIO_MODE)" }, rig.Sent[^2..]);
    }

    // ---- The pages it opens, as recorded ----

    // A frequency: its left-hand key empties it, then the digits; a course: its right-hand key, then three digits.
    [Theory]
    [InlineData("v2_rmp1_nav_lsk1.json", 0, "110.9", new[] { "ADK1", "1", "1", "0", "9", "0" })]
    [InlineData("v2_rmp1_nav_ls_adk1.json", 0, "11090", new[] { "ADK1", "1", "1", "0", "9", "0" })]
    [InlineData("v2_rmp1_nav_lsk1.json", 1, "298", new[] { "LSK1", "2", "9", "8" })]
    [InlineData("v2_rmp1_nav_lsk2.json", 2, "115.20", new[] { "ADK2", "1", "1", "5", "2", "0" })]
    [InlineData("v2_rmp1_nav_lsk2.json", 3, "70", new[] { "LSK2", "0", "7", "0" })]
    public async Task A_value_typed_on_a_field_goes_to_that_fields_key(string page, int line, string typed, string[] keys)
    {
        using var rig = new Rig();
        rig.Screen = A350Fixtures.Capture(page);
        rig.Press(Keys.F5);
        rig.Window.DisplayList.SelectedIndex = line;
        foreach (char c in typed) rig.Window.TypeCharacter(c);
        rig.Press(Keys.Enter);
        await Until(() => rig.Sent.Length >= keys.Length);
        Assert.Equal(keys.Select(k => A350Rmp.Press(1, k)), rig.Sent);
    }

    // Alt+2 presses the second left-hand key, on the VOR page VOR 2's frequency: the list's second line is VOR 1's course.
    [Fact]
    public async Task An_activation_key_reads_back_the_line_it_presses()
    {
        using var rig = new Rig();
        rig.Screen = A350Fixtures.Capture("v2_rmp1_nav_lsk2.json");
        rig.Press(Keys.F5);
        rig.Press(Keys.Alt | Keys.D2);
        await Until(() => { lock (rig.Speech.All) return rig.Speech.All.Count > 0; });
        lock (rig.Speech.All) Assert.Equal("VOR2 frequency: 115.20, white", rig.Speech.All[^1]);
    }
}
