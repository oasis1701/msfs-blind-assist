using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Forms.A350;

/// <summary>
/// The A380's Autopilot panel on the A350 (input Ctrl+P): AP 1 and AP 2, A/THR, LOC, APPR, the FD pushbutton and the
/// FCU's ALT (level off) pushbutton, each labelled with its light as the FCU panel shows it ("AP 1: On"); the A/THR
/// instinctive disconnects on the thrust levers, and AP disconnect (the captain's sidestick takeover). Every button is the panel's own row.
/// </summary>
public sealed class A350AutopilotWindow : A350FcuWindowBase
{
    public A350AutopilotWindow(IniBuildsA350Definition aircraft, SimConnectManager simConnect, ScreenReaderAnnouncer announcer)
        : base(aircraft, simConnect, announcer)
    {
        Text = "A350 Autopilot";
        Size = new Size(420, 375);
        var controls = new List<Control>();
        for (int i = 0; i < Buttons.Count; i++)
        {
            var (name, row) = Buttons[i];
            int x = i % 2 == 0 ? 20 : 205;
            int y = 20 + i / 2 * 45;
            controls.Add(name == "FD" ? ToggleRowButton(name, row, x, y, 175, i) : RowButton(name, row, x, y, 175, i));
        }
        var close = new Button
        {
            Text = "Close", Location = new Point(140, 20 + (Buttons.Count + 1) / 2 * 45 + 20), Size = new Size(140, 35),
            TabIndex = Buttons.Count, AccessibleName = "Close",
        };
        close.Click += (s, e) => Close();
        controls.Add(close);
        Controls.AddRange(controls.ToArray());
        CancelButton = close;
    }

    /// <summary>The buttons' names and the aircraft rows they press, in tab order; the Close button follows.</summary>
    internal static readonly IReadOnlyList<(string Name, string Row)> Buttons = new (string, string)[]
    {
        ("AP 1", "A350_FCU_AP_1"), ("AP 2", "A350_FCU_AP_2"), ("LOC", "A350_FCU_LOC"), ("APPR", "A350_FCU_APPR"),
        ("FD", "A350_FCU_FD"), ("A/THR", "A350_FCU_ATHR"), ("ALT (level off)", "A350_FCU_ALT"),
        ("A/THR disconnect", "A350_ENG_THROTTLE_ATHR_DISC_LEFT"),
        // The sidestick takeover button: the Airbus autopilot is disconnected with it.
        ("AP disconnect", "A350_SIDE_STICK_DISCO_CPT"),
    };

    protected override void OnShownForm() => Controls[0].Focus();
}
