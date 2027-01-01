using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Aircraft;

/// <summary>
/// The Autobrake panel's three runway condition rows ("Runway condition knob pull", "Runway condition", "Runway condition knob
/// push"), worked as the cockpit's own knob ([A350-41], <see cref="A350RunwayConditionKnob"/>): the rows send the knob's pull, its
/// clicks and its push, and what the combo holds and what is said come from the knob's menu as a display tick reads it on the E/WD.
/// No read of its own is made: MainForm calls <see cref="FollowRunwayConditionMenu"/> after each tick of the display monitor
/// (<see cref="A350PfdMonitor.EcamDrawn"/>), which reads the E/WD every tick anyway.
/// </summary>
public partial class IniBuildsA350Definition
{
    private A350RunwayConditionKnob? _runwayKnob;
    private ScreenReaderAnnouncer? _runwayAnnouncer;

    /// <summary>The knob's menu in the E/WD's latest reading made since the knob was last sent anything: null while there is none
    /// yet, <see cref="A350RunwayMenuState.NotRead"/> while nothing reads the E/WD at all. Tests replace it; unset, it is the
    /// display monitor's reading (<see cref="MonitorsRunwayConditionMenu"/>).</summary>
    internal Func<A350RunwayConditionMenu?>? RunwayConditionMenuRead { get; set; }

    /// <summary>MainForm's: the "Runway condition" combo's items or its item changed otherwise than by the pilot's own pick, so the
    /// open panel's combo is filled again (<see cref="SimVarDefinition.RunTimeComboItems"/>). Called on the UI thread.</summary>
    public Action? RunwayConditionComboChanged { get; set; }

    /// <summary>The E/WD reading last parsed for its menu, and the menu it gave: one reading gives one menu instance however often
    /// it is asked for (a tick that could not read the E/WD leaves the monitor with the reading before), which is how the knob
    /// tells a second reading from the first.</summary>
    private (A350ScreenReading Reading, A350RunwayConditionMenu Menu)? _runwayMenuRead;

    /// <summary>From the display monitor: a reading counts only when it was taken
    /// <see cref="A350PfdMonitor.PressSettle"/> after the knob's last send (<see cref="A350PfdMonitor.LatestSincePress(A350Screen)"/>),
    /// so a draw from before a pull, click or push landed is never taken for its result.</summary>
    private A350RunwayConditionMenu? MonitorsRunwayConditionMenu()
    {
        if (Pfd is not { } monitor) return new A350RunwayConditionMenu(A350RunwayMenuState.NotRead);
        if (monitor.LatestSincePress(A350Screen.EngineWarning) is not { } reading) return null;
        if (_runwayMenuRead is not { } kept || !ReferenceEquals(kept.Reading, reading))
            _runwayMenuRead = kept = (reading, A350RunwayConditionMenu.Of(reading));
        return kept.Menu;
    }

    private A350RunwayConditionKnob RunwayKnob => _runwayKnob ??= new A350RunwayConditionKnob(
        send: rpn =>
        {
            if (_sim is not { } sim) return;
            Send(sim, rpn);
            Pfd?.Pressed(A350Screen.EngineWarning);   // the E/WD's reading from before this send says nothing of its menu now
        },
        read: () => RunwayConditionMenuRead is { } read ? read() : MonitorsRunwayConditionMenu(),
        delay: ms => Delay(ms),
        // Queued: a read-back, never an interruption ([A350-27]). The answer to the rows' own pull, step and push is always said;
        // a pull, turn or push made in the cockpit is a call-out behind its own Ctrl+M row, as every other the A350 makes.
        say: (line, own) =>
        {
            if (own || !IsMuted(A350RunwayCondition.MuteKey)) _runwayAnnouncer?.Announce(line);
        },
        comboChanged: () => RunwayConditionComboChanged?.Invoke());

    /// <summary>The "Runway condition" row's combo now (<see cref="SimVarDefinition.RunTimeComboItems"/>): the six codes and the one
    /// the menu shows selected while the menu is read open, else no item.</summary>
    private (IReadOnlyList<KeyValuePair<double, string>> Items, double? Selected) RunwayConditionCombo() =>
        _runwayKnob is { } knob ? (knob.Items, knob.Selected) : (A350RunwayCondition.NoItems, null);

    /// <summary>A display tick has read the E/WD: the knob's menu is followed from that reading (a pull, a turn or a push made in the
    /// cockpit as well as the rows' own). UI thread only: it may send what waited for the reading.</summary>
    public void FollowRunwayConditionMenu(ScreenReaderAnnouncer announcer)
    {
        if (_disposed) return;
        _runwayAnnouncer = announcer;
        RunwayKnob.Follow();
    }

    /// <summary>The display reader stopped: what was read of the menu no longer stands, so the combo empties and nothing waiting is
    /// sent; the next reading, if one comes, is a baseline.</summary>
    public void ForgetRunwayConditionMenu()
    {
        _runwayMenuRead = null;
        _runwayKnob?.Reset();
    }

    private static bool IsRunwayConditionRow(string key) =>
        key is A350RunwayCondition.PullKey or A350RunwayCondition.Key or A350RunwayCondition.PushKey;

    /// <summary>One of the knob's three rows was pressed or picked. A row whose write cannot land is refused aloud and sends
    /// nothing; nothing else is said here: the knob says what the menu then shows.</summary>
    private A350WriteOutcome WorkRunwayConditionKnob(A350PlacedRow row, double value, SimConnectManager sim, ScreenReaderAnnouncer announcer)
    {
        _runwayAnnouncer = announcer;
        bool pick = row.Key == A350RunwayCondition.Key;
        if (!CanLand(sim))
        {
            announcer.Announce($"{SaidName(row.Key, row.Name)} unavailable");
            if (pick) RunwayConditionComboChanged?.Invoke();   // the combo is put back off the pick that was not sent
            return A350WriteOutcome.Unavailable;
        }
        if (pick && !A350RunwayCondition.Codes.ContainsKey(value))
        {
            announcer.Announce(A350WritePlan.SpokenRefusal(row.Name, A350WritePlan.NotAPositionRefusal));
            RunwayConditionComboChanged?.Invoke();
            return A350WriteOutcome.Refused;
        }
        if (pick) RunwayKnob.Pick((int)value);
        else if (row.Key == A350RunwayCondition.PullKey) RunwayKnob.Pull();
        else RunwayKnob.Push($"{SaidName(row.Key, row.Name)} pressed");
        return A350WriteOutcome.Sent;
    }
}
