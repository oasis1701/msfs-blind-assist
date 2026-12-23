using System.Windows.Forms;
using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Forms.A350;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>Plan 28 task 3: the altimeter dialog is a mode, a unit and a value, as the A380's.</summary>
public class A350BaroWindowLayoutTests
{
    private static A350BaroWindow Build(List<string> sent)
    {
        var def = new IniBuildsA350Definition { Send = (_, rpn) => sent.Add(rpn) };
        return new A350BaroWindow(def, new SimConnectManager(IntPtr.Zero), new SpeechCapture());
    }

    [Fact]
    public void It_holds_mode_unit_value_and_close_in_that_order()
    {
        using var window = Build(new List<string>());
        var ordered = window.Controls.OfType<Control>().Where(c => c is ComboBox or TextBox or Button).OrderBy(c => c.TabIndex).ToList();
        Assert.Equal(new[] { "Baro Mode", "Unit", "Altimeter value", "Close" }, ordered.Select(c => c.AccessibleName));
        Assert.Equal(new[] { 0, 1, 2, 3 }, ordered.Select(c => c.TabIndex));
        Assert.IsType<ComboBox>(ordered[0]);
        Assert.IsType<ComboBox>(ordered[1]);
        Assert.Equal("A350 Altimeter", window.Text);
        Assert.Equal(new object[] { "QNH", "STD" }, ((ComboBox)ordered[0]).Items.Cast<object>().ToArray());
        Assert.Equal(new object[] { "QNH (hPa)", "Inches (inHg)" }, ((ComboBox)ordered[1]).Items.Cast<object>().ToArray());
    }

    [Fact]
    public void An_unread_mode_shows_no_pick()
    {
        using var window = Build(new List<string>());
        foreach (var combo in window.Controls.OfType<ComboBox>()) Assert.Equal(-1, combo.SelectedIndex);
    }

    // ---- On STD the Unit box and the value field stay (the owner, 2026-12-21: "Keep them on STD"). On this aircraft both do
    //      something there: the knob sets a preset QNH, which the window's value field types, and the unit selector is its own
    //      switch. The Fenix's, the A32NX's and the A380's windows disable both on STD; the owner first asked for that here,
    //      then reversed it on learning of the preset. Never harmonize (docs/invariants/inibuilds-a350.md, under A350-13). ----

    private static readonly System.Reflection.MethodInfo Commit =
        typeof(ComboBox).GetMethod("OnSelectionChangeCommitted", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;

    /// <summary>The window over a cockpit whose captain's side reads <paramref name="mode"/> (3 STD, 0 QNH, null unread), on hectopascals.
    /// The setter changes what the cockpit reads from then on.</summary>
    private static (A350BaroWindow Window, Action<double?> Cockpit) Over(double? mode)
    {
        long now = 0;
        var def = new IniBuildsA350Definition
        {
            Send = (_, _) => { },
            CanLand = _ => true,
            ReRead = (_, _) => { },
            Delay = _ => Task.CompletedTask,
            Clock = () => now += 300,
        };
        string modeKey = def.KeyForInput("XMLVAR_Baro1_Mode"), unitKey = def.KeyForInput("XMLVAR_Baro_Selector_HPA_1");
        def.Cached = (_, key) => key == modeKey ? mode : key == unitKey ? 1 : null;
        var sim = new SimConnectManager(IntPtr.Zero);
        def.Attach(sim);
        return (new A350BaroWindow(def, sim, new SpeechCapture()), read => mode = read);
    }

    /// <summary>The window's 500 ms follow of the cockpit, run once.</summary>
    private static void Follow(A350BaroWindow window) =>
        window.GetType().GetMethod("RefreshStates", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(window, null);

    private static Control Named(A350BaroWindow window, string name) => window.Controls.OfType<Control>().Single(c => c.AccessibleName == name);

    private static void AssertAllThere(A350BaroWindow window)
    {
        foreach (string name in new[] { "Baro Mode", "Unit", "Altimeter value", "Close" })
            Assert.True(Named(window, name).Enabled, name);
    }

    [Theory]
    [InlineData(3.0)]    // STD: the value typed is the preset, the unit the selector's
    [InlineData(0.0)]    // QNH
    [InlineData(null)]   // unread
    public void The_unit_box_and_the_value_field_are_there_whatever_the_mode_reads(double? mode)
    {
        var (window, _) = Over(mode);
        using (window) AssertAllThere(window);
    }

    [Fact]
    public void They_stay_as_the_cockpit_goes_to_STD_while_the_window_is_open()
    {
        var (window, cockpit) = Over(mode: 0);
        using (window)
        {
            cockpit(3);
            Follow(window);
            Assert.Equal(1, ((ComboBox)Named(window, "Baro Mode")).SelectedIndex);   // the follow did reach the box
            AssertAllThere(window);
        }
    }

    [Fact]
    public void They_stay_as_the_pilot_picks_STD()
    {
        var (window, _) = Over(mode: 0);   // the cockpit keeps reading QNH: it lags a press by several frames
        using (window)
        {
            var mode = (ComboBox)Named(window, "Baro Mode");
            mode.SelectedIndex = 1;
            Commit.Invoke(mode, new object[] { EventArgs.Empty });
            AssertAllThere(window);
        }
    }

    [Fact]
    public void A_field_holding_the_focus_keeps_it_as_the_cockpit_goes_to_STD()
    {
        var (window, cockpit) = Over(mode: 0);
        using (window)
        {
            window.ActiveControl = Named(window, "Altimeter value");
            cockpit(3);
            Follow(window);
            Assert.Equal("Altimeter value", window.ActiveControl?.AccessibleName);
        }
    }

    [Fact]
    public void Opening_presses_nothing()
    {
        var sent = new List<string>();
        using var window = Build(sent);
        window.GetType().GetMethod("RefreshStates", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(window, null);
        Assert.Empty(sent);

        // Final review M10: and over a cockpit that reads, with both boxes seeded to a pick (STD, inches), still nothing.
        var readSent = new List<string>();
        var def = new IniBuildsA350Definition { Send = (_, rpn) => readSent.Add(rpn) };
        def.Cached = (_, key) => key == def.KeyForInput("XMLVAR_Baro1_Mode") ? 3
            : key == def.KeyForInput("XMLVAR_Baro_Selector_HPA_1") ? 0 : null;
        var sim = new SimConnectManager(IntPtr.Zero);
        def.Attach(sim);
        using var read = new A350BaroWindow(def, sim, new SpeechCapture());
        var boxes = read.Controls.OfType<ComboBox>().OrderBy(c => c.TabIndex).ToList();
        Assert.Equal(new[] { 1, 1 }, boxes.Select(b => b.SelectedIndex));
        read.GetType().GetMethod("RefreshStates", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(read, null);
        Assert.Empty(readSent);
    }
}
