using System.Windows.Forms;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.Forms.A350;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>
/// What a digit typed in the RMP window belongs to (PR 392's review, 2026-12-22): the LS or VOR field it was typed on, a radio the page
/// shows, or the squawk begun with Alt+T, each ended by what leaves it; and a squawk said as set only once the transponder has it.
/// </summary>
public class A350RmpWindowEntryScopeTests
{
    private static readonly System.Reflection.MethodInfo ProcessKey =
        typeof(A350RmpWindow).GetMethod("ProcessCmdKey", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;

    private static readonly A350DrawCapture Vhf = A350Fixtures.Capture("v2_rmp1_vhf.json");

    /// <summary>The LS page as RMP 1 drew it with its STBY RAD NAV on (2.0.0, 2026-12-24): its frequency, then its course.</summary>
    private static A350DrawCapture LsPage() => A350Fixtures.Capture("v2_rmp1_nav_lsk1.json");

    private sealed class Rig : IDisposable
    {
        private readonly List<string> _sent = new();
        private long _now;
        public readonly SpeechCapture Speech = new();
        public A350DrawCapture? Screen;
        public bool Dark, CanWrite = true;
        public int? Transponder = 0x2000;
        public readonly A350RmpWindow Window;

        public Rig(A350DrawCapture? screen)
        {
            Screen = screen;
            Window = new A350RmpWindow(_ => Screen, _ => Task.FromResult(Screen), _ => Dark, rpn => { lock (_sent) _sent.Add(rpn); }, Speech,
                canWrite: () => CanWrite, squawkNow: () => Transponder)
            {
                Clock = () => Interlocked.Read(ref _now),
                Delay = async ms => { await Task.Delay(1); Interlocked.Add(ref _now, ms); },
            };
            Press(Keys.F5);
        }

        public bool Press(Keys keys) => (bool)ProcessKey.Invoke(Window, new object[] { new Message(), keys })!;

        public void Type(string text) { foreach (char c in text) Window.TypeCharacter(c); }

        public string Last => Speech.Interrupts[^1];

        public string[] Sent { get { lock (_sent) return _sent.ToArray(); } }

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

    // ---- The LS and VOR fields ----

    [Fact]
    public async Task Digits_typed_for_a_frequency_do_not_go_into_the_course()
    {
        using var rig = new Rig(LsPage());
        rig.Window.DisplayList.SelectedIndex = 0;   // the frequency
        rig.Type("11");
        rig.Window.DisplayList.SelectedIndex = 1;   // the course
        rig.Type("0");
        Assert.Equal("11 cleared. 0", rig.Last);
        rig.Press(Keys.Enter);
        var expected = new[] { "LSK1" }.Concat(A350Rmp.TuningKeys("0", frequency: false)!).Select(k => A350Rmp.Press(1, k)).ToArray();
        await Until(() => rig.Sent.Length >= expected.Length);
        Assert.Equal(expected, rig.Sent);   // 000, never 110
    }

    [Fact]
    public void Enter_on_another_field_takes_none_of_the_first_fields_digits()
    {
        using var rig = new Rig(LsPage());
        rig.Window.DisplayList.SelectedIndex = 0;
        rig.Type("11");
        rig.Window.DisplayList.SelectedIndex = 1;
        rig.Press(Keys.Enter);
        Assert.Equal("11 cleared. A course is 0 to 360", rig.Last);
        Assert.Empty(rig.Sent);
    }

    [Fact]
    public void Another_rmp_or_a_page_key_drops_a_fields_digits_and_says_so()
    {
        using var rig = new Rig(LsPage());
        rig.Window.DisplayList.SelectedIndex = 0;
        rig.Type("11");
        rig.Window.SideBox.SelectedIndex = 1;
        Assert.Equal("11 cleared", rig.Last);

        rig.Type("109");
        rig.Press(Keys.Alt | Keys.V);
        Assert.Equal("109 cleared", rig.Last);
    }

    [Fact]
    public void Backspace_on_a_radio_deletes_the_radios_digit_not_a_fields()
    {
        using var rig = new Rig(LsPage());
        rig.Window.DisplayList.SelectedIndex = 0;
        rig.Type("11");
        rig.Screen = Vhf;   // the VHF page, changed to in the cockpit
        rig.Press(Keys.F5);
        rig.Press(Keys.Back);
        Assert.Equal("11 cleared. Entry empty", rig.Last);
        rig.Type("27");
        rig.Press(Keys.Back);
        Assert.Equal("Entry 2", rig.Last);
    }

    // ---- What takes a number ----

    [Theory]
    [InlineData("v2_rmp1_menu.json")]
    [InlineData("v2_rmp1_nav.json")]
    [InlineData("v2_rmp1_sqwk.json")]
    public async Task A_digit_on_a_page_with_no_radio_presses_nothing_and_says_so(string page)
    {
        using var rig = new Rig(A350Fixtures.Capture(page));
        rig.Window.DisplayList.SelectedIndex = 0;
        rig.Type("1");
        Assert.Equal(A350RmpWindow.NoNumberHere, rig.Last);
        await Task.Delay(300);   // longer than a key and its gap
        Assert.Empty(rig.Sent);
    }

    [Fact]
    public async Task A_digit_on_a_dark_rmp_presses_nothing()
    {
        using var rig = new Rig(Vhf) { Dark = true };
        rig.Press(Keys.F5);
        rig.Type("1");
        Assert.Equal(A350RmpWindow.NoNumberHere, rig.Last);
        await Task.Delay(300);
        Assert.Empty(rig.Sent);
    }

    // The HF page's first two lines are radios; its third key switches HF 1's AM.
    [Fact]
    public async Task On_the_hf_page_only_a_radios_line_takes_a_number()
    {
        using var rig = new Rig(A350Fixtures.Capture("v2_rmp1_hf.json"));
        rig.Press(Keys.Control | Keys.D3);
        rig.Type("8");
        Assert.Equal(A350RmpWindow.NoNumberHere, rig.Last);
        Assert.Empty(rig.Sent);
        rig.Press(Keys.Control | Keys.D2);
        rig.Type("8");
        Assert.Equal("8", rig.Last);
        await Until(() => rig.Sent.Length > 0);
    }

    // Typed right after the VHF key, the digits follow it to the RMP, whatever page the list still shows; after another page's key none do.
    [Fact]
    public void The_page_just_asked_for_decides_until_it_shows()
    {
        using var rig = new Rig(A350Fixtures.Capture("v2_rmp1_menu.json"));
        rig.Press(Keys.Alt | Keys.V);
        rig.Type("2");
        Assert.Equal("2", rig.Last);

        using var other = new Rig(Vhf);
        other.Press(Keys.Alt | Keys.U);
        other.Type("2");
        Assert.Equal(A350RmpWindow.NoNumberHere, other.Last);
    }

    // Enter on a page's title pressed the picked radio's line key too, which is that page's own key.
    [Fact]
    public async Task Enter_on_a_line_with_no_key_presses_nothing_on_a_page_with_no_radio()
    {
        using var rig = new Rig(A350Fixtures.Capture("v2_rmp1_menu.json"));
        rig.Window.DisplayList.SelectedIndex = 0;   // the title
        rig.Press(Keys.Enter);
        Assert.Equal("Nothing to press on this line", rig.Last);
        await Task.Delay(300);
        Assert.Empty(rig.Sent);
    }

    // ---- A squawk begun with Alt+T ----

    public static TheoryData<Keys> LeavingKeys => new()
    {
        Keys.Control | Keys.D1, Keys.Alt | Keys.D1, Keys.Down, Keys.Up, Keys.Home, Keys.End, Keys.Alt | Keys.V, Keys.PageDown,
    };

    [Theory]
    [MemberData(nameof(LeavingKeys))]
    public void What_leaves_a_begun_squawk_ends_it_and_says_so(Keys key)
    {
        using var rig = new Rig(Vhf);
        rig.Press(Keys.Alt | Keys.T);
        rig.Type("4");
        rig.Press(key);
        Assert.StartsWith("Squawk cancelled", rig.Last);
        rig.Type("321");
        Assert.DoesNotContain(rig.Sent, k => k.Contains("XPNDR_SET", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_frequency_typed_after_a_forgotten_squawk_goes_to_the_radio()
    {
        using var rig = new Rig(Vhf);
        rig.Press(Keys.Alt | Keys.T);
        rig.Press(Keys.Control | Keys.D1);
        Assert.Equal("Squawk cancelled. Line 1: VHF1: active 122.800, white; standby 123.450, cyan; selected to transmit, green", rig.Last);
        rig.Type("121.5");
        var expected = A350RmpEntry.FreshKeys(1).Concat(A350Rmp.KeysFor("121.5")).Select(k => A350Rmp.Press(1, k)).ToArray();
        await Until(() => rig.Sent.Length >= expected.Length);
        Assert.Equal(expected, rig.Sent);
    }

    [Fact]
    public void Another_rmp_ends_a_begun_squawk()
    {
        using var rig = new Rig(Vhf);
        rig.Press(Keys.Alt | Keys.T);
        rig.Window.SideBox.SelectedIndex = 2;
        Assert.Equal("Squawk cancelled", rig.Last);
    }

    // ---- A squawk set ----

    [Fact]
    public async Task A_squawk_is_said_once_the_transponder_has_it()
    {
        using var rig = new Rig(Vhf);
        rig.Press(Keys.Alt | Keys.T);
        rig.Type("4321");
        Assert.Equal("1", rig.Last);   // the digit, not the code: nothing has read it yet
        Assert.Equal(new[] { "17185 (>K:XPNDR_SET)" }, rig.Sent);
        rig.Transponder = 0x4321;
        await Until(() => rig.Last == "Squawk 4321");
    }

    [Fact]
    public async Task A_squawk_the_transponder_never_takes_is_said_not_set()
    {
        using var rig = new Rig(Vhf);
        rig.Press(Keys.Alt | Keys.T);
        rig.Type("4321");
        await Until(() => rig.Last != "1");
        Assert.Equal("Squawk 4321 not set: the transponder shows 2000", rig.Last);
    }

    [Fact]
    public async Task A_squawk_nothing_reads_back_is_not_said_as_set()
    {
        using var rig = new Rig(Vhf) { Transponder = null };
        rig.Press(Keys.Alt | Keys.T);
        rig.Type("4321");
        await Until(() => rig.Last != "1");
        Assert.Equal("Squawk 4321 sent, not read back", rig.Last);
    }

    [Fact]
    public void With_no_way_to_write_the_squawk_is_unavailable()
    {
        using var rig = new Rig(Vhf) { CanWrite = false };
        int told = 0;
        rig.Window.SquawkSet += _ => told++;
        rig.Press(Keys.Alt | Keys.T);
        rig.Type("4321");
        Assert.Equal("Squawk unavailable", rig.Last);
        Assert.Empty(rig.Sent);
        Assert.Equal(0, told);   // the call-out is not told to leave a code nobody set
    }

    // ---- The line it tunes ----

    // OTHH-OMDB, 2026-12-26: the window reads the line back, and the frequency call-outs said it again.
    [Fact]
    public async Task A_vhf_line_loaded_or_swapped_is_told_of_as_its_keys_start_and_end()
    {
        using var rig = new Rig(Vhf);
        var told = new List<int>();
        rig.Window.VhfTuned += line => { lock (told) told.Add(line); };
        int Count() { lock (told) return told.Count; }
        rig.Press(Keys.Alt | Keys.D2);
        Assert.Equal(1, Count());
        await Until(() => Count() == 2);
        rig.Type("122500");
        Assert.Equal(2, Count());   // digits change no frequency yet
        rig.Press(Keys.Enter);
        await Until(() => Count() == 4);
        Assert.Equal(new[] { 2, 2, 1, 1 }, told);
    }

    [Fact]
    public void Another_pages_line_is_no_vhf_tuned()
    {
        using var rig = new Rig(LsPage());
        int told = 0;
        rig.Window.VhfTuned += _ => told++;
        rig.Press(Keys.Alt | Keys.D1);
        Assert.Equal(0, told);
    }

    // Alt+1 and Escape, or the Side box moved at once: the window reads nothing back, and tells so.
    [Theory]
    [InlineData("read", true)]
    [InlineData("closed", false)]
    [InlineData("side", false)]
    [InlineData("undrawn", false)]
    public async Task A_swap_tells_whether_its_line_was_read_back(string then, bool said)
    {
        using var rig = new Rig(Vhf);
        var ended = new List<(int, bool)>();
        rig.Window.VhfReadBack += (line, read) => { lock (ended) ended.Add((line, read)); };
        rig.Press(Keys.Alt | Keys.D1);
        if (then == "closed") rig.Window.Dispose();
        else if (then == "side") rig.Window.SideBox.SelectedIndex = 1;
        else if (then == "undrawn") rig.Screen = null;
        await Until(() => { lock (ended) return ended.Count > 0; });
        Assert.Equal(new[] { (1, said) }, ended);
    }

    // The definition hears both: what its call-outs leave to the window, and what the window then did not say.
    [Fact]
    public void The_definition_listens_to_the_windows_tunes_and_their_read_backs()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "MSFSBlindAssist.sln"))) dir = dir.Parent;
        string text = File.ReadAllText(Path.Combine(dir!.FullName, "MSFSBlindAssist", "Aircraft", "IniBuildsA350Definition.Hotkeys.cs"));
        Assert.Contains("window.VhfTuned += NoteOwnTune;", text);
        Assert.Contains("window.VhfReadBack += (line, said) => NoteTuneReadBack(line, said, announcer);", text);
    }
}
