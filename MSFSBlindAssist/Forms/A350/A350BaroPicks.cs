namespace MSFSBlindAssist.Forms.A350;

/// <summary>What the A350 altimeter window's two boxes do, apart from the form (pure): the words the panel's rows read, and
/// the presses and sets a pick plans. Every one is the panel's own row, driven by the caller.</summary>
internal static class A350BaroPicks
{
    internal const string UnitNotAvailable = "Baro unit not available";
    private const string LeftPush = "A350_EFIS_QNH_PRESSURE_SELECTOR_LEFT_PUSH", RightPush = "A350_EFIS_QNH_PRESSURE_SELECTOR_RIGHT_PUSH";
    private const string LeftPull = "A350_EFIS_QNH_PRESSURE_SELECTOR_LEFT_PULL", RightPull = "A350_EFIS_QNH_PRESSURE_SELECTOR_RIGHT_PULL";

    /// <summary>True for "STD", false for "QNH", null while unread or any other word.</summary>
    internal static bool? IsStd(string? state) => state switch { "STD" => true, "QNH" => false, _ => null };

    /// <summary>True for "Inches", false for "Hectopascals", null while unread or any other word.</summary>
    internal static bool? IsInches(string? state) => state switch { "Inches" => true, "Hectopascals" => false, _ => null };

    /// <summary>STD pushes both sides' baro knobs, QNH pulls both, the captain's side first.</summary>
    internal static void SetMode(bool std, Action<string> pressRow)
    {
        pressRow(std ? LeftPush : LeftPull);
        pressRow(std ? RightPush : RightPull);
    }

    internal const string UnitNotChanged = "Baro unit not changed";

    /// <summary>How long a side is read again after its press for the unit asked, by the clock, and how long between reads (final
    /// review I2): the cache follows a press at 1 Hz, so a read 600 ms on often still showed the old unit. A read that begins
    /// before <see cref="UnitWaitMs"/> is over may itself take up to the definition's read-out timeout (2.5 s), so a side that
    /// never changes is given up after at most about 5 s.</summary>
    internal const int UnitWaitMs = 2500, UnitPollMs = 250;

    /// <summary>Brings both sides to a unit through each side's unit selector (2.0.0: a two-position selector, 0 inches, 1
    /// hectopascals), every set decided from a fresh read (follow-up R17.3: never the 1 Hz cache). Side 1
    /// is set if it reads the other unit, then read again until it shows the unit asked (for <see cref="UnitWaitMs"/> by
    /// <paramref name="clockMs"/>); only then is side 2 read and set if it still reads the other unit: with LINKED INSTR on
    /// "CPT &amp; FO" one side's selector moves both, so a second set planned from a stale read would be needless. A set side
    /// 2 is read again the same way to confirm. <paramref name="stopped"/> is asked before each set and before side 2's read (never
    /// during a wait, so a set is always followed to its end): stopped, nothing more is set and null comes back. Returns null, or the words when
    /// a side it needed is unread (<see cref="UnitNotAvailable"/>) or did not move (<see cref="UnitNotChanged"/>).</summary>
    internal static async Task<string?> SetUnitAsync(bool inches, Func<int, Task<bool?>> freshInches,
        Action<int, bool> setUnit, Func<int, Task> delay, Func<long> clockMs, Func<bool> stopped)
    {
        if (stopped()) return null;
        bool? first = await freshInches(1);
        if (first is null) return UnitNotAvailable;
        if (first != inches)
        {
            if (stopped()) return null;
            setUnit(1, inches);
            if (await ShowsAsync(1) is { } refusal) return refusal;
        }
        if (stopped()) return null;   // before side 2's read too: a superseded run keeps the next one waiting no longer (R18.2)
        bool? second = await freshInches(2);
        if (second is null) return UnitNotAvailable;
        if (second == inches) return null;
        if (stopped()) return null;
        setUnit(2, inches);
        return await ShowsAsync(2);

        // Null once the side shows the unit asked; else the words: unread at every look, or read on the other unit.
        async Task<string?> ShowsAsync(int side)
        {
            bool read = false;
            long start = clockMs();
            while (true)
            {
                bool? now = await freshInches(side);
                if (now == inches) return null;
                read |= now is not null;
                if (clockMs() - start >= UnitWaitMs) return read ? UnitNotChanged : UnitNotAvailable;
                await delay(UnitPollMs);
            }
        }
    }

    /// <summary>Whether the 500 ms follow may set the boxes: never while a list is dropped down (a screen reader user arrowing
    /// through it would be snapped back), nor within 1.5 s of the pilot's own pick (the cockpit lags a press).</summary>
    internal static bool MaySeed(bool listOpen, TimeSpan sincePick) => !listOpen && sincePick.TotalSeconds >= 1.5;
}

/// <summary>
/// The altimeter window's Unit picks, never two at once and the last one winning (follow-up R17.2): a screen reader user arrowing
/// the closed box commits a pick on every arrow. A pick made while a run is in flight starts none; it is remembered, the running
/// one stops before its next press (a press already made is followed to its end, so the next run never decides from a state that
/// press has not reached), and one more run follows for the unit picked last, which presses nothing if the cockpit already shows
/// it. Only the run for the last pick says its outcome. Nothing runs once the window is closed. A run that throws takes the waiting
/// pick with it (R18.3). <see cref="Busy"/> tells the window to leave the box alone (R18.1). Runs on the UI thread.
/// </summary>
internal sealed class A350UnitPicker
{
    private readonly Func<int, Task<bool?>> _fresh;
    private readonly Action<int, bool> _setUnit;
    private readonly Func<int, Task> _delay;
    private readonly Func<long> _clock;
    private readonly Func<bool> _closed;
    private readonly Action<string> _say;

    public A350UnitPicker(Func<int, Task<bool?>> fresh, Action<int, bool> setUnit, Func<int, Task> delay, Func<long> clockMs,
        Func<bool> closed, Action<string> say)
    {
        _fresh = fresh; _setUnit = setUnit; _delay = delay; _clock = clockMs; _closed = closed; _say = say;
    }

    private bool? _wanted;   // the last pick not yet run
    private bool _running;

    /// <summary>A run in flight or a pick waiting for one.</summary>
    public bool Busy => _running || _wanted != null;

    /// <summary>How many runs have started (for the tests).</summary>
    public int Runs { get; private set; }

    /// <summary>A pick: runs it, then any pick made meanwhile; returns at once while another pick's run is in flight.</summary>
    public async Task PickAsync(bool inches)
    {
        _wanted = inches;
        if (_running) return;
        _running = true;
        try
        {
            while (_wanted is bool want && !_closed())
            {
                _wanted = null;
                Runs++;
                string? said = await A350BaroPicks.SetUnitAsync(want, _fresh, _setUnit, _delay, _clock, () => _closed() || _wanted != null);
                if (said != null && _wanted == null && !_closed()) _say(said);
            }
        }
        finally
        {
            // A run that threw takes the waiting pick with it (R18.3): no pick may sit here with nothing running. On a normal
            // end nothing waits anyway.
            _wanted = null;
            _running = false;
        }
    }
}
