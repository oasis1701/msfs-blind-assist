using System.Windows.Forms;
using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Forms.A350;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>Plan 28 fix wave follow-up (R17.1, R17.3): the altimeter window's Unit pick decides every press from a fresh read,
/// never the 1 Hz cache, and reads with the definition's own read-out timeout.</summary>
public class A350BaroUnitPickTests
{
    [Theory]
    [InlineData(1.0, 0.0, false)]   // the cache says hectopascals, a fresh read inches: already there, nothing pressed
    [InlineData(0.0, 1.0, true)]    // the cache says inches, a fresh read hectopascals: pressed
    public void A_unit_pick_decides_from_a_fresh_read(double cached, double fresh, bool pressed)
    {
        var sent = new List<string>();
        var timeouts = new List<int>();
        long now = 0;
        var def = new IniBuildsA350Definition
        {
            Send = (_, rpn) => sent.Add(rpn),
            CanLand = _ => true,
            ReRead = (_, _) => { },
            // The pick runs in the window's async void handler, which xUnit waits for: its waits end at once and the clock moves,
            // so a run that pressed gives up within its bound.
            Delay = _ => Task.CompletedTask,
            Clock = () => now += 300,
        };
        string unit1 = def.KeyForInput("XMLVAR_Baro_Selector_HPA_1"), unit2 = def.KeyForInput("XMLVAR_Baro_Selector_HPA_2");
        def.Cached = (_, key) => key == unit1 || key == unit2 ? cached : null;
        def.ReadFresh = (_, key, timeoutMs) =>
        {
            timeouts.Add(timeoutMs);
            return Task.FromResult<double?>(key == unit1 || key == unit2 ? fresh : null);
        };
        var sim = new SimConnectManager(IntPtr.Zero);
        def.Attach(sim);
        using var window = new A350BaroWindow(def, sim, new SpeechCapture());
        var unit = window.Controls.OfType<ComboBox>().Single(c => c.AccessibleName == "Unit");
        unit.SelectedIndex = 1;   // inches
        typeof(ComboBox).GetMethod("OnSelectionChangeCommitted", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(unit, new object[] { EventArgs.Empty });
        // R18.4: the captain's (LEFT) row itself, which only a decision from the fresh read presses here.
        Assert.Equal(pressed, sent.Any(rpn => rpn.Contains("UNIT_SELECTOR_LEFT", StringComparison.Ordinal)));
        Assert.NotEmpty(timeouts);
        Assert.All(timeouts, t => Assert.Equal(IniBuildsA350Definition.ReadoutTimeoutMs, t));
    }

    // Re-review I-D1 (fix wave of the final review): a unit pick the aircraft refuses is said once, by the window ("Baro unit not
    // changed"), never also by the row's own read-back ("Captain baro unit did not move"), whose 1.5 s wait is not held here.
    [Fact]
    public void A_unit_pick_the_aircraft_refuses_is_said_once()
    {
        var sent = new List<string>();
        long now = 0;
        var def = new IniBuildsA350Definition
        {
            Send = (_, rpn) => sent.Add(rpn),
            CanLand = _ => true,
            ReRead = (_, _) => { },
            Delay = _ => Task.CompletedTask,
            Clock = () => now += 300,
        };
        string unit1 = def.KeyForInput("XMLVAR_Baro_Selector_HPA_1"), unit2 = def.KeyForInput("XMLVAR_Baro_Selector_HPA_2");
        def.Cached = (_, key) => key == unit1 || key == unit2 ? 1.0 : null;
        def.ReadFresh = (_, key, _) => Task.FromResult<double?>(key == unit1 || key == unit2 ? 1.0 : null);   // hectopascals, always
        var sim = new SimConnectManager(IntPtr.Zero);
        def.Attach(sim);
        var speech = new SpeechCapture();
        using var window = new A350BaroWindow(def, sim, speech);
        var unit = window.Controls.OfType<ComboBox>().Single(c => c.AccessibleName == "Unit");
        unit.SelectedIndex = 1;   // inches
        typeof(ComboBox).GetMethod("OnSelectionChangeCommitted", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(unit, new object[] { EventArgs.Empty });
        Assert.Contains(sent, rpn => rpn.Contains("UNIT_SELECTOR_LEFT", StringComparison.Ordinal));
        Assert.Equal(new[] { "Baro unit not changed" }, speech.All);
    }

    // Every other caller of the unit row keeps the row's own read-back: the panel's combo, the PFD window's toggle, the First Officer's
    // step, a window's plain press. The aircraft refuses each pick here, so each says "<name> did not move" once.
    [Theory]
    [InlineData("panel")]
    [InlineData("pfd toggle")]
    [InlineData("first officer")]
    [InlineData("press row")]
    public void Every_other_unit_pick_keeps_its_did_not_move_read_back(string path)
    {
        var sent = new List<string>();
        long now = 0;
        var def = new IniBuildsA350Definition
        {
            Send = (_, rpn) => sent.Add(rpn),
            CanLand = _ => true,
            ReRead = (_, _) => { },
            Delay = _ => Task.CompletedTask,
            Clock = () => now += 300,
        };
        string unit1 = def.KeyForInput("XMLVAR_Baro_Selector_HPA_1"), unit2 = def.KeyForInput("XMLVAR_Baro_Selector_HPA_2");
        def.Cached = (_, key) => key == unit1 || key == unit2 ? 1.0 : null;
        def.ReadFresh = (_, key, _) => Task.FromResult<double?>(key == unit1 || key == unit2 ? 1.0 : null);   // hectopascals, always
        var sim = new SimConnectManager(IntPtr.Zero);
        def.Attach(sim);
        var speech = new SpeechCapture();
        switch (path)
        {
            case "panel": def.HandleUIVariableSet(unit1, 0, def.GetVariables()[unit1], sim, speech); break;
            case "pfd toggle": def.PressToggleFromWindow(unit1, sim, speech); break;
            case "first officer": def.ApplyForFirstOfficer(unit1, 0, sim, speech); break;
            default: def.PressRow(unit1, sim, speech, 0); break;
        }
        Assert.Contains(sent, rpn => rpn.Contains("UNIT_SELECTOR_LEFT", StringComparison.Ordinal));
        Assert.Single(speech.All, s => s.EndsWith("did not move", StringComparison.Ordinal));
    }

    // R18.1: while a pick runs or waits the Unit box is not reseeded from the cockpit, even once the settle time has passed and
    // the cache shows the superseded run's press; the settle time counts from the end of the last run, after which the box
    // follows the cockpit again (here after a run that failed).
    [Fact]
    public void The_unit_box_holds_still_while_a_pick_runs()
    {
        var sent = new List<string>();
        double cached = 1, fresh = 1;   // both sides on hectopascals
        TaskCompletionSource<double?>? held = null;
        long clock = 0;
        var def = new IniBuildsA350Definition
        {
            Send = (_, rpn) => sent.Add(rpn),
            CanLand = _ => true,
            ReRead = (_, _) => { },
            // The row's own read-back of a pick waits its 1.5 s and reads the same unit variable the window reads (one source since
            // the fix wave of the final review): held here, so the reads below are the window's run alone.
            Delay = ms => ms == IniBuildsA350Definition.ToggleReadBackMs ? new TaskCompletionSource().Task : Task.CompletedTask,
            Clock = () => clock += 300,
        };
        string unit1 = def.KeyForInput("XMLVAR_Baro_Selector_HPA_1"), unit2 = def.KeyForInput("XMLVAR_Baro_Selector_HPA_2");
        def.Cached = (_, key) => key == unit1 || key == unit2 ? cached : null;
        def.ReadFresh = (_, key, _) =>
        {
            if (key != unit1 && key != unit2) return Task.FromResult<double?>(null);
            if (sent.Count > 0 && held == null)
            {
                held = new TaskCompletionSource<double?>();   // the read after the first press: the run is in flight
                return held.Task;
            }
            return Task.FromResult<double?>(fresh);
        };
        var sim = new SimConnectManager(IntPtr.Zero);
        def.Attach(sim);
        using var window = new A350BaroWindow(def, sim, new SpeechCapture());
        var now = new DateTime(2026, 11, 25, 12, 0, 0, DateTimeKind.Utc);
        window.Now = () => now;
        var unit = window.Controls.OfType<ComboBox>().Single(c => c.AccessibleName == "Unit");
        var commit = typeof(ComboBox).GetMethod("OnSelectionChangeCommitted", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        var refresh = typeof(A350BaroWindow).GetMethod("RefreshStates", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        Assert.Equal(0, unit.SelectedIndex);

        unit.SelectedIndex = 1;   // inches: the captain's key is pressed, its read waits
        commit.Invoke(unit, new object[] { EventArgs.Empty });
        Assert.NotNull(held);
        cached = 0;   // the cache now shows the superseded run's press
        unit.SelectedIndex = 0;   // back to hectopascals: waits for the run
        commit.Invoke(unit, new object[] { EventArgs.Empty });
        now = now.AddSeconds(2);
        refresh.Invoke(window, null);
        Assert.Equal(0, unit.SelectedIndex);   // never the value the pilot left

        held!.SetException(new InvalidOperationException("read failed"));   // the run fails: logged, nothing said
        refresh.Invoke(window, null);
        Assert.Equal(0, unit.SelectedIndex);   // the settle time counts from the run's end
        now = now.AddSeconds(2);
        refresh.Invoke(window, null);
        Assert.Equal(1, unit.SelectedIndex);   // then the box follows the cockpit: the captain's side is on inches
    }
}
