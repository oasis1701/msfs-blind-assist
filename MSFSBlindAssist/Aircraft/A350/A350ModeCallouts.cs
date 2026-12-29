namespace MSFSBlindAssist.Aircraft.A350;

/// <summary>
/// Says the FCU's speed, heading and altitude modes as the A380 does ("Speed Mode: Managed", "Speed Mode: Selected"): the A350's FCU
/// goes to dashes for a managed value, which is deliberately not read, and the FMA does not change. A mode's state is the one its
/// knob changes (<see cref="A350ButtonStates"/>); it is taken once two reads in a row agree, the first taken is the baseline (silent),
/// and a change is said. The knob buttons show no mode on their labels (the owner, 2026-11-25), so a change is said whoever pressed
/// the knob: a dialog, the panel, a hotkey or the cockpit. The First Officer's own press is said by its step line ("FCU speed:
/// managed"), so its change within <see cref="FirstOfficerPressQuietMs"/> is taken silently (R24). V/S has no call-out. Pure.
/// </summary>
public sealed class A350ModeCallouts
{
    /// <summary>Each mode: its Ctrl+M key and label, and its knob's push row, whose state is the mode's.</summary>
    public static readonly IReadOnlyList<(string Key, string Label, string Row)> Modes = new[]
    {
        ("A350_FCU_SPEED_MODE", "Speed Mode", "A350_FCU_SPD_KNOB_PUSH"),
        ("A350_FCU_HEADING_MODE", "Heading Mode", "A350_FCU_HDG_KNOB_PUSH"),
        ("A350_FCU_ALTITUDE_MODE", "Altitude Mode", "A350_FCU_ALT_KNOB_PUSH"),
    };

    private sealed class ModeState
    {
        public string? Last;     // the latest read
        public string? Taken;    // the state two reads agreed on
        public long HeldUntil = long.MinValue;   // the First Officer's own press: its line says it
    }

    private readonly Dictionary<string, ModeState> _states = Modes.ToDictionary(m => m.Key, _ => new ModeState(), StringComparer.Ordinal);

    /// <summary>One batch end's reads: <paramref name="stateOfRow"/> gives a knob row's state, or null while an input is unread.
    /// Returns what to say, with each line's key.</summary>
    public IReadOnlyList<(string Key, string Said)> Observe(Func<string, string?> stateOfRow, long nowMs)
    {
        var said = new List<(string, string)>();
        foreach (var (key, label, row) in Modes)
        {
            if (stateOfRow(row) is not { } state)
                continue;   // an unread state decides nothing
            var mode = _states[key];
            bool agreed = state == mode.Last;
            mode.Last = state;
            if (!agreed || state == mode.Taken)
                continue;
            bool first = mode.Taken == null;
            mode.Taken = state;
            if (!first && nowMs >= mode.HeldUntil)
                said.Add((key, $"{label}: {state}"));
        }
        return said;
    }

    /// <summary>How long after the First Officer's own push or pull of a knob its mode's change is the First Officer's step line to say
    /// ("FCU speed: managed"; R24).</summary>
    public const int FirstOfficerPressQuietMs = 3000;

    /// <summary>The First Officer pressed a knob's push or pull row: its step line says the change, so a change of that mode agreed within
    /// <see cref="FirstOfficerPressQuietMs"/> is taken silently. Any other row holds nothing; any other origin never calls this.</summary>
    public void HoldFirstOfficerPress(string knobRow, long nowMs)
    {
        string push = knobRow.EndsWith("_PULL", StringComparison.Ordinal) ? knobRow[..^"_PULL".Length] + "_PUSH" : knobRow;
        foreach (var (key, _, row) in Modes)
            if (row == push)
                _states[key].HeldUntil = nowMs + FirstOfficerPressQuietMs;
    }

    /// <summary>Forgets every state: a new flight's first taken state is its baseline.</summary>
    public void Reset()
    {
        foreach (var mode in _states.Values)
        {
            mode.Last = null;
            mode.Taken = null;
            mode.HeldUntil = long.MinValue;
        }
    }
}
