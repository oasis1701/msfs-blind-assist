using System.Windows.Forms;
using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Forms.A350;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>Plan v2-02 task 5: 2.0.0's baro unit is a two-position selector on each side (0 inches of mercury, 1 hectopascals,
/// measured), so the altimeter window's Unit box sets it and never presses a key.</summary>
public class A350BaroWindowTests
{
    private static readonly System.Reflection.MethodInfo Commit =
        typeof(ComboBox).GetMethod("OnSelectionChangeCommitted", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;

    /// <summary>The window over a cockpit whose two sides read <paramref name="unit"/> (1 hectopascals, 0 inches) fresh, the sent strings recorded.</summary>
    private static (A350BaroWindow Window, ComboBox Unit, List<string> Sent) Open(double unit)
    {
        var sent = new List<string>();
        long now = 0;
        var def = new IniBuildsA350Definition
        {
            Send = (_, rpn) => sent.Add(rpn),
            CanLand = _ => true,
            ReRead = (_, _) => { },
            Delay = _ => Task.CompletedTask,
            Clock = () => now += 300,   // a set the cockpit never shows gives up within its bound
        };
        string unit1 = def.KeyForInput("XMLVAR_Baro_Selector_HPA_1"), unit2 = def.KeyForInput("XMLVAR_Baro_Selector_HPA_2");
        def.Cached = (_, key) => key == unit1 || key == unit2 ? unit : null;
        def.ReadFresh = (_, key, _) => Task.FromResult<double?>(key == unit1 || key == unit2 ? unit : null);
        var sim = new SimConnectManager(IntPtr.Zero);
        def.Attach(sim);
        var window = new A350BaroWindow(def, sim, new SpeechCapture());
        return (window, window.Controls.OfType<ComboBox>().Single(c => c.AccessibleName == "Unit"), sent);
    }

    [Fact]
    public void The_baro_window_picks_the_unit_through_the_selector()
    {
        // Both sides on hectopascals: a pick of inches sets the captain's selector to 0 (in Hg), the unit selector's own set event.
        var (window, unit, sent) = Open(unit: 1);
        using (window)
        {
            unit.SelectedIndex = 1;   // inches
            Commit.Invoke(unit, new object[] { EventArgs.Empty });
            Assert.Equal("0 (>B:AIRLINER_EFIS_QNH_UNIT_SELECTOR_LEFT_Set)", sent.First());
            Assert.All(sent, rpn => Assert.EndsWith("_Set)", rpn));
        }

        // Both sides on inches: a pick of hectopascals sets 1.
        var (backWindow, backUnit, backSent) = Open(unit: 0);
        using (backWindow)
        {
            backUnit.SelectedIndex = 0;   // hectopascals
            Commit.Invoke(backUnit, new object[] { EventArgs.Empty });
            Assert.Equal("1 (>B:AIRLINER_EFIS_QNH_UNIT_SELECTOR_LEFT_Set)", backSent.First());
        }
    }

    // The Unit box reads both sides: the definition streams both unit selectors itself, whatever the First Officer reads (it no
    // longer reads the unit to set it, [FOA-15]).
    [Fact]
    public void Both_sides_unit_is_streamed()
    {
        var def = new IniBuildsA350Definition();
        var variables = def.GetVariables();
        Assert.Contains(def.KeyForInput("XMLVAR_Baro_Selector_HPA_1"), variables.Keys);
        Assert.Contains(def.KeyForInput("XMLVAR_Baro_Selector_HPA_2"), variables.Keys);
    }

    [Fact]
    public void A_side_already_on_the_unit_is_not_set_again()
    {
        var (window, unit, sent) = Open(unit: 0);   // inches on both sides
        using (window)
        {
            unit.SelectedIndex = 1;   // inches
            Commit.Invoke(unit, new object[] { EventArgs.Empty });
            Assert.Empty(sent);
        }
    }
}
