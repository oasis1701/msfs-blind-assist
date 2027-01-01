using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// The autopilot's flight mode annunciator (FMA): its Ctrl+M row "FMA Changes" and the readable
/// "Flight Mode Annunciator" row on the Autopilot panel. The speech is <see cref="C680FmaMonitor"/>'s,
/// which <see cref="Start"/> hangs on the one MFD client.
/// </summary>
public partial class SkywardC680Definition
{
    private const string FmaMuteKey = "C680_FMA", FmaStateKey = "C680_FMA_STATE";

    private static Dictionary<string, SimVarDefinition> BuildFmaVariables()
    {
        var v = new Dictionary<string, SimVarDefinition>
        {
            // Never fed by the sim (its Name is its own key): it exists to carry the mute, like the CAS rows.
            [FmaMuteKey] = new SimVarDefinition
            {
                Name = FmaMuteKey, DisplayName = "FMA Changes", Type = SimVarType.LVar, Units = "number",
                UpdateFrequency = UpdateFrequency.Continuous, IsAnnounced = true, ExcludeFromBatch = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Quiet", [1] = "Changed" }
            }
        };
        AddDerived(v, FmaStateKey, "Flight Mode Annunciator");
        return v;
    }

    private static bool IsFmaPseudoVariable(string key) => key == FmaMuteKey;

    /// <summary>The Ctrl+M row "FMA Changes" is unticked.</summary>
    public bool IsFmaMuted => Settings.SettingsManager.Current.C680DisabledMonitorVariablesSet.Contains(FmaMuteKey);

    /// <summary>The whole FMA as the PFD shows it now, for the readable row and the Ctrl+P window.</summary>
    public string FmaStateLine => _fmaMonitor?.StateLine ?? "FMA not available";

    /// <summary>The FMA one row per slot, for the Ctrl+P window's box.</summary>
    public IReadOnlyList<string> FmaStateRows => _fmaMonitor?.StateRows ?? new[] { "FMA not available" };

    /// <summary>A mode set by the pilot on the panel or in the Ctrl+P window, by the PFD's name for its mode.</summary>
    public void NoteFmaPress(string label, bool turnedOn = false)
    {
        FmaPressNoted?.Invoke(label);
        _fmaMonitor?.NotePress(label, turnedOn);
    }

    /// <summary>For the tests: raised with each mode press the FMA is told of.</summary>
    internal event Action<string>? FmaPressNoted;

    /// <summary>The mode a row's button sets, as the PFD names it: the row's own name, its first word ("HDG").</summary>
    internal static string FmaEchoLabel(SimVarDefinition row) => row.DisplayName.Split(' ')[0];

    /// <summary>
    /// The mode rows the FMA speaks for (CORE-7: a mode change is said once). While the FMA is read and
    /// "FMA Changes" is on, these rows stay readable (panel, Ctrl+P) but do not announce. A press or pick is
    /// confirmed by the screen reader's read-back of the button or combo, and <see cref="NoteFmaPress"/> makes
    /// the FMA line leave out the part that repeats that mode, saying only the rest ("ROL" when HDG goes off);
    /// a mode that changes by itself is the FMA's to say. With
    /// the FMA muted or unreadable they announce as before, so modes are never silent. AP, YD, FD and the
    /// autothrottle's status are not here: the FMA line never carries them. Each row is marked where it is
    /// defined (<see cref="FmaModeRow"/>), the way <see cref="Cache"/> marks the silent readouts, and the set
    /// is taken from this definition's own variables.
    /// </summary>
    internal IReadOnlySet<string> FmaModeRows
        => _fmaModeRows ??= GetVariables().Keys.Where(FmaModeRowMarks.ContainsKey).ToHashSet(StringComparer.Ordinal);

    private IReadOnlySet<string>? _fmaModeRows;

    // Filled as each definition builds its variables (definitions can be built on several threads at once).
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte> FmaModeRowMarks = new(StringComparer.Ordinal);

    /// <summary>Marks a row as one whose mode the FMA line speaks.</summary>
    private static void FmaModeRow(Dictionary<string, SimVarDefinition> v, string key)
    {
        if (!v.ContainsKey(key)) throw new ArgumentException($"no variable {key} to mark", nameof(key));
        FmaModeRowMarks.TryAdd(key, 0);
    }

    /// <summary>Whether a row's change is announced by the generic path. Pure, for the tests.</summary>
    internal static bool RowAnnounces(IReadOnlySet<string> fmaModeRows, string key, bool fmaReading, bool fmaMuted)
        => !fmaModeRows.Contains(key) || !fmaReading || fmaMuted;

    private bool FmaSpeaksFor(string key) => !RowAnnounces(FmaModeRows, key, _fmaMonitor?.IsReading == true, IsFmaMuted);

    // ==================================================================================
    // The mode rows' own lines, with the FMA muted or unread
    // ==================================================================================

    // Each mode row's last value, kept while the FMA speaks too. MainForm's monitor never sees a mode row while the
    // FMA speaks for it (ProcessSimVarUpdate returns true), so after "FMA Changes" was muted every row's first change
    // was its "initial value" there and silent: the glideslope capture at EDDF 25L (2026-12-11), and the APR's
    // "Glideslope or Glidepath: Armed" before it. The definition speaks the rows itself from this baseline.
    private readonly Dictionary<string, double> _modeRowBaseline = new(StringComparer.Ordinal);

    /// <summary>A mode row's value before this update (null for another row or its first), the baseline moved on.</summary>
    private double? TakeModeRowBaseline(string key, double value)
    {
        if (!FmaModeRows.Contains(key)) return null;
        double? before = _modeRowBaseline.TryGetValue(key, out var b) ? b : null;
        _modeRowBaseline[key] = value;
        return before;
    }

    // A reconnect or a new flight re-baselines this silently, with the other announcers (OnSimContextReset, the Announce partial).

    internal const string GsArmedKey = "C680_AP_GS_ARMED", GsActiveKey = "C680_AP_GS";

    /// <summary>How long "Glideslope or Glidepath: Not armed" waits for a capture, which says it instead.</summary>
    internal const int ArmedOffWaitMs = 600;

    /// <summary>
    /// A mode row's change said by the row, when the FMA does not say it (muted or unread): its own line ("Glideslope or
    /// Glidepath Capture: Captured"). The armed row going off is held <see cref="ArmedOffWaitMs"/>: on a capture the
    /// capture line says it, never "Not armed". Inside MainForm's mute and echo wrap, as the generic line was. Returns
    /// true for every mode row.
    /// </summary>
    private bool AnnounceModeRow(string key, double? before, double value, ScreenReaderAnnouncer announcer)
    {
        if (!FmaModeRows.Contains(key) || !GetVariables().TryGetValue(key, out var row)) return false;
        if (ModeRowLine(row, before, value) is not { } line) return true;
        if (key == GsArmedKey && value < 0.5)
        {
            After(ArmedOffWaitMs, () =>
            {
                if (!ArmedOffIsCapture(Live(GsActiveKey)) && !IsRowMuted(GsArmedKey)) announcer.Announce(line);
            });
            return true;
        }
        announcer.Announce(line);
        return true;
    }

    private static bool IsRowMuted(string key) => Settings.SettingsManager.Current.C680DisabledMonitorVariablesSet.Contains(key);

    /// <summary>The row's line for a change ("HDG Button: On"), null with no baseline or no change. Pure.</summary>
    internal static string? ModeRowLine(SimVarDefinition row, double? before, double value)
        => before is { } b && Math.Abs(b - value) > 0.001 ? C680FocusedPress.Line(row, value) : null;

    /// <summary>The armed row went off because the glideslope or glidepath was captured. Pure.</summary>
    internal static bool ArmedOffIsCapture(double? gsActive) => gsActive is >= 0.5;

    private bool TryFmaDisplay(string varKey, out string displayText)
    {
        displayText = varKey == FmaStateKey ? FmaStateLine : string.Empty;
        return varKey == FmaStateKey;
    }
}
