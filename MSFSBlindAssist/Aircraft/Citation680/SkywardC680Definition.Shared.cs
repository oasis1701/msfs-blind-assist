using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// The constructors every C680 panel is built from, plus the cache plumbing. A readout hotkey
/// can only read what is in the batch cache, keyed by MSFSBA variable KEY; batch membership is
/// Continuous AND IsAnnounced, so a cached readout is announced-then-silenced through
/// SilentCachedReadouts, never IsAnnounced = false (which would drop it out of the batch).
/// </summary>
public partial class SkywardC680Definition
{
    // A combo, switch, slider or status row takes no help text: MainForm reads HelpText on buttons only ([DA40S-6]).
    // What such a row needs said is in its name, or in the hotkey guide's PANEL NOTES (Skyward_C680_Hotkeys.txt).

    /// <summary>Vendor push button / switch: L:&lt;lvar&gt; 0/1, written directly. Continuous + announced.</summary>
    private static void AddSwitch(Dictionary<string, SimVarDefinition> v, string key, string lvar,
        string display, string off = "Off", string on = "On")
        => v[key] = new SimVarDefinition
        {
            Name = lvar, DisplayName = display, Type = SimVarType.LVar, Units = "number",
            UpdateFrequency = UpdateFrequency.Continuous, IsAnnounced = true,
            ValueDescriptions = new Dictionary<double, string> { [0] = off, [1] = on }
        };

    /// <summary>Multi-position selector over an L:var 0..N-1, in the vendor's position words.</summary>
    private static void AddSelector(Dictionary<string, SimVarDefinition> v, string key, string lvar,
        string display, string[] positions)
    {
        var desc = new Dictionary<double, string>();
        for (int i = 0; i < positions.Length; i++) desc[i] = positions[i];
        v[key] = new SimVarDefinition
        {
            Name = lvar, DisplayName = display, Type = SimVarType.LVar, Units = "number",
            UpdateFrequency = UpdateFrequency.Continuous, IsAnnounced = true, ValueDescriptions = desc
        };
    }

    /// <summary>0-100 knob over an L:var. Silent — a knob moves continuously.</summary>
    private static void AddKnob(Dictionary<string, SimVarDefinition> v, string key, string lvar, string display, double max = 100)
        => v[key] = new SimVarDefinition
        {
            Name = lvar, DisplayName = display, Type = SimVarType.LVar, Units = "number",
            UpdateFrequency = UpdateFrequency.OnRequest, IsAnnounced = false,
            RenderAsSlider = true, SliderMin = 0, SliderMax = max
        };

    /// <summary>Stock SimVar-backed switch, written by the router with a conditional toggle.</summary>
    private static void AddSimSwitch(Dictionary<string, SimVarDefinition> v, string key, string simvar,
        string display, string off = "Off", string on = "On", string units = "bool")
        => v[key] = new SimVarDefinition
        {
            Name = simvar, DisplayName = display, Type = SimVarType.SimVar, Units = units,
            UpdateFrequency = UpdateFrequency.Continuous, IsAnnounced = true,
            ValueDescriptions = new Dictionary<double, string> { [0] = off, [1] = on }
        };

    /// <summary>Stock SimVar-backed selector with described positions, written by the router.</summary>
    private static void AddSimState(Dictionary<string, SimVarDefinition> v, string key, string simvar,
        string display, Dictionary<double, string> descriptions, string units = "number")
        => v[key] = new SimVarDefinition
        {
            Name = simvar, DisplayName = display, Type = SimVarType.SimVar, Units = units,
            UpdateFrequency = UpdateFrequency.Continuous, IsAnnounced = true, ValueDescriptions = descriptions
        };

    /// <summary>Momentary push button; MainForm routes the press to HandleUIVariableSet(key, 1).</summary>
    private static void AddButton(Dictionary<string, SimVarDefinition> v, string key, string display, string? help = null)
        => v[key] = new SimVarDefinition
        {
            Name = key, DisplayName = display, Type = SimVarType.LVar, Units = "number",
            UpdateFrequency = UpdateFrequency.Never, IsAnnounced = false,
            ValueDescriptions = new Dictionary<double, string> { [0] = "Released", [1] = "Pressed" },
            RenderAsButton = true, IsMomentary = true, SuppressRestingButtonState = true, HelpText = help
        };

    /// <summary>
    /// Marks a momentary button whose press another row's spoken change already confirms (the autothrottle state
    /// after AT, the starter light after STARTER): the press then says nothing of its own while that row speaks
    /// ([C680-25], CORE-7). The row may be in another panel's dictionary; the tests check it exists and speaks.
    /// </summary>
    private static void ConfirmedBy(Dictionary<string, SimVarDefinition> v, string buttonKey, string readBackKey)
    {
        if (!v.TryGetValue(buttonKey, out var def) || !def.IsMomentary)
            throw new ArgumentException($"no momentary button {buttonKey} to mark", nameof(buttonKey));
        PressReadBackMarks[buttonKey] = readBackKey;
    }

    /// <summary>
    /// As <see cref="ConfirmedBy"/>, for a button whose press does something else while <paramref name="modeKey"/>'s
    /// state is on: then <paramref name="readBackWhenOn"/> confirms it, or nothing does and it says "pressed" (null).
    /// The standby knob moves the baro with its menu closed and the menu item with it open.
    /// </summary>
    private static void ConfirmedBy(Dictionary<string, SimVarDefinition> v, string buttonKey, string readBackKey, string modeKey, string? readBackWhenOn)
    {
        ConfirmedBy(v, buttonKey, readBackKey);
        PressReadBackModes[buttonKey] = (modeKey, readBackWhenOn);
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (string modeKey, string? row)> PressReadBackModes = new(StringComparer.Ordinal);

    /// <summary>The row that confirms a press now: the mode's row while the mode is on, else the mark; null when nothing does.</summary>
    private string? PressReadBackNow(string buttonKey)
    {
        if (C680Pushes.ByKey(buttonKey) is { } push) return C680Pushes.StateRowIn(push, Sim);   // the running simulator's row
        if (!PressReadBackMarks.TryGetValue(buttonKey, out var row)) return null;
        return PressReadBackModes.TryGetValue(buttonKey, out var mode) && Live(mode.modeKey) >= 0.5 ? mode.row : row;
    }

    /// <summary>For the tests: the mode a press depends on and the row that confirms it then, or null.</summary>
    internal static (string modeKey, string? row)? PressReadBackModeOf(string buttonKey)
        => PressReadBackModes.TryGetValue(buttonKey, out var m) ? m : null;

    /// <summary>For the tests: sets a delivered value, as ProcessSimVarUpdate would.</summary>
    internal void SetLiveForTest(string key, double value) => _live[key] = value;

    /// <summary>
    /// A momentary button whose cockpit logic gives it a readable state (its light, or a latched state its template
    /// reads) shows it in its label, "&lt;name&gt;: &lt;state&gt;", as BUS TIE shows its light and the MD-11's buttons theirs:
    /// MainForm relabels it whenever one of <paramref name="rows"/> is delivered (<see cref="SimVarDefinition.StateVariables"/>,
    /// <see cref="TryDescribeControlState"/>). <paramref name="describe"/> turns the rows' values into the words, null for
    /// the one row's own words. The press confirmation is unchanged ([C680-25]): the label is read when the button is
    /// focused, never spoken for the press.
    /// </summary>
    private static void ShowsState(Dictionary<string, SimVarDefinition> v, string buttonKey, string[] rows, Func<double[], string?>? describe = null)
    {
        if (!v.TryGetValue(buttonKey, out var def) || !def.IsMomentary)
            throw new ArgumentException($"no momentary button {buttonKey} to show a state on", nameof(buttonKey));
        if (rows.Length == 0 || (describe == null && rows.Length != 1))
            throw new ArgumentException("a state from several rows needs its words", nameof(describe));
        def.StateVariables = rows;
        ButtonStates[buttonKey] = (rows, describe);
    }

    /// <summary>As <see cref="ShowsState(Dictionary{string, SimVarDefinition}, string, string[], Func{double[], string?}?)"/>, from one row.</summary>
    private static void ShowsState(Dictionary<string, SimVarDefinition> v, string buttonKey, string row, Func<double, string?>? describe = null)
        => ShowsState(v, buttonKey, new[] { row }, describe == null ? null : x => describe(x[0]));

    /// <summary>
    /// A stateful button whose press moves the very row its label reads, so the screen reader reads the new label
    /// ("Speed Units (knots or Mach): Mach") and the row's own announcement ("Speed Units: Mach") would say it again
    /// (CORE-7). <paramref name="after"/> gives the value the press leaves the row at from the value it has now, null
    /// when the press's result is not known (nothing is marked). A panel press marks the row in MainForm's echo
    /// window (<see cref="PanelPressEcho"/>), and a focused Ctrl+P press does the same (<c>PressAutopilotButton</c>);
    /// the echo gate is value-matched, so a press that does not take, or a change from elsewhere, still speaks.
    /// </summary>
    private static void ReaderReadsPress(Dictionary<string, SimVarDefinition> v, string buttonKey, Func<double, double?> after)
    {
        if (!v.ContainsKey(buttonKey) || !ButtonStates.TryGetValue(buttonKey, out var s) || s.rows.Length != 1)
            throw new ArgumentException($"{buttonKey} shows no one-row state to read back", nameof(buttonKey));
        PressLabelEchoes[buttonKey] = (s.rows[0], after);
    }

    // Filled as each definition builds its variables (definitions can be built on several threads at once).
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (string row, Func<double, double?> after)> PressLabelEchoes = new(StringComparer.Ordinal);

    /// <summary>For the tests: the row a press of the button is marked on, or null for a button with none.</summary>
    internal static string? PressLabelEchoRowOf(string buttonKey) => PressLabelEchoes.TryGetValue(buttonKey, out var e) ? e.row : null;

    /// <summary>
    /// The row and the value a press of <paramref name="buttonKey"/> should leave it at, from the row's value now
    /// (<paramref name="now"/>); null for a button with none, an unread row, or a press whose result is not known. Pure.
    /// </summary>
    internal static (string row, double expected)? PressLabelEcho(string buttonKey, double? now)
        => PressLabelEchoes.TryGetValue(buttonKey, out var e) && now is { } x && e.after(x) is { } expected
            ? (e.row, expected) : null;

    /// <summary>
    /// A panel press of a button its label reads back: MainForm marks the row (<see cref="ReaderReadsPress"/>). A latching
    /// push (<see cref="C680Pushes"/>) marks its state row at the other state, as one push leaves it.
    /// </summary>
    public override (string row, double expected)? PanelPressEcho(string buttonKey)
    {
        if (C680Pushes.ByKey(buttonKey) is { } push)
        {
            string row = C680Pushes.StateRowIn(push, Sim);
            return RowNow(row) is { } now && GetVariables().TryGetValue(row, out var def) && PushLeaves(def, now) is { } after
                ? (row, after) : null;
        }
        return PressLabelEchoes.TryGetValue(buttonKey, out var e) ? PressLabelEcho(buttonKey, RowNow(e.row)) : null;
    }

    /// <summary>
    /// The value one push leaves a latching push's two-state row at, from its value now: the other state. A row read
    /// through a classifier (a lever in percent, <see cref="SimVarDefinition.ValueToDescriptionKey"/>)
    /// lands at the other end of the lever. Null for a row of more than two states. Pure.
    /// </summary>
    internal static double? PushLeaves(SimVarDefinition row, double now)
    {
        if (row.ValueDescriptions.Count != 2) return null;
        bool on = row.DescriptionKeyFor(now) >= 0.5;
        return row.ValueToDescriptionKey != null ? (on ? 0 : 100) : (on ? 0 : 1);
    }

    /// <summary>
    /// Every latching push's panel button (<see cref="C680Pushes"/>): named as its state row, its label that row's state
    /// ("Left BATT: On", the autopilot's in the FMA's words, <see cref="ButtonStateText"/>), its press confirmed by that
    /// row (the reader reads the new label, the row is marked for the press: <see cref="PanelPressEcho"/>; a press that
    /// moves nothing says "&lt;name&gt; pressed", <see cref="AwaitStateRowConfirmation"/>). Built after every panel's rows.
    /// </summary>
    private static void AddPushButtons(Dictionary<string, SimVarDefinition> v)
    {
        foreach (var push in C680Pushes.All)
        {
            AddButton(v, push.Key, v[push.StateKey].DisplayName);
            v[push.Key].StateVariables = C680Pushes.StateRows(push);
            ConfirmedBy(v, push.Key, push.StateKey);
        }
    }

    /// <summary>A row's value now: the cache first (MainForm's copy leads the definition's), else the definition's own; null unread.</summary>
    private double? RowNow(string row) => _mirrorTarget?.GetCachedVariableValue(row) ?? (Has(row) ? Live(row) : null);

    /// <summary>A cockpit light in the fire panel's lamp words, for a button whose state row speaks a phrase.</summary>
    private static string LightWords(bool lit) => lit ? "Lit" : "Out";

    // Filled as each definition builds its variables (definitions can be built on several threads at once).
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (string[] rows, Func<double[], string?>? describe)> ButtonStates = new(StringComparer.Ordinal);

    /// <summary>For the tests: the rows a button's label state is read from, or null for a plain button.</summary>
    internal static IReadOnlyList<string>? ButtonStateRowsOf(string buttonKey)
        => C680Pushes.ByKey(buttonKey) is { } push ? C680Pushes.StateRows(push)
            : ButtonStates.TryGetValue(buttonKey, out var s) ? s.rows : null;

    /// <summary>A stateful button's label state now, or null while a row it reads is undelivered (the label stays the plain name).</summary>
    internal string? ButtonStateText(string buttonKey)
    {
        if (C680Pushes.ByKey(buttonKey) is { } push)
        {
            string row = C680Pushes.StateRowIn(push, Sim);
            return RowNow(row) is { } now ? RowStateWords(row, now) : null;
        }
        if (!ButtonStates.TryGetValue(buttonKey, out var s)) return null;
        var values = new double[s.rows.Length];
        for (int i = 0; i < s.rows.Length; i++)
        {
            // MainForm relabels before the definition's own copy is updated, so the cache is read first.
            double? x = _mirrorTarget?.GetCachedVariableValue(s.rows[i]) ?? (Has(s.rows[i]) ? Live(s.rows[i]) : null);
            if (x is not { } value) return null;
            values[i] = value;
        }
        if (s.describe != null) return s.describe(values);
        return RowStateWords(s.rows[0], values[0]);
    }

    /// <summary>
    /// A state row's words for a button's label: an autopilot mode's in the FMA's words, armed, on or off
    /// (<see cref="C680ModeButtons.Words"/>), as the Ctrl+P window says them; any other row's own words. Null when the
    /// row has no word for the value.
    /// </summary>
    private string? RowStateWords(string row, double value)
    {
        if (C680ModeButtons.UsesModeWords(row)) return ModeButtonWords(row, value);
        return GetVariables().TryGetValue(row, out var def)
               && def.ValueDescriptions.TryGetValue(Math.Round(def.DescriptionKeyFor(value)), out var words) ? words : null;
    }

    public override bool TryDescribeControlState(string varKey, out string stateText)
    {
        stateText = ButtonStateText(varKey) ?? "";
        return stateText.Length > 0;
    }

    /// <summary>Marks a momentary button whose handler speaks its own result (the CVR's "… done").</summary>
    private static void SpeaksOwnResult(Dictionary<string, SimVarDefinition> v, string buttonKey) => ConfirmedBy(v, buttonKey, buttonKey);

    // Filled as each definition builds its variables (definitions can be built on several threads at once).
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> PressReadBackMarks = new(StringComparer.Ordinal);

    /// <summary>The row whose change confirms a button's press (the button itself: its handler speaks), or null. For the tests.</summary>
    internal static string? PressReadBackOf(string buttonKey) => PressReadBackMarks.TryGetValue(buttonKey, out var row) ? row : null;

    /// <summary>
    /// "&lt;name&gt; pressed" for a press of a momentary button with no readable state ([C680-25], CORE-7), as
    /// MainForm's fallback and the 757 say it; null when the press is confirmed otherwise: the button reads its own
    /// state (<see cref="SimVarDefinition.StateVariable"/>), its handler speaks, or the row marked by
    /// <see cref="ConfirmedBy"/> will speak the change (<paramref name="readBackSpeaks"/>: not muted, the FMA read).
    /// The set is the definition's own momentary rows, never a list of names.
    /// </summary>
    internal string? PressConfirmation(string varKey, double value, Func<string, bool> readBackSpeaks)
    {
        if (value < 0.5 || !GetVariables().TryGetValue(varKey, out var def) || !def.IsMomentary || !def.RenderAsButton) return null;
        if (!string.IsNullOrEmpty(def.StateVariable)) return null;
        if (PressReadBackNow(varKey) is { } row && (row == varKey || readBackSpeaks(row))) return null;
        return $"{def.DisplayName} pressed";
    }

    /// <summary>Whether a read-back row speaks now: the FMA while it reads and is on, any other row while not muted in Ctrl+M.</summary>
    private bool ReadBackSpeaks(string row)
        => row == FmaMuteKey ? _fmaMonitor?.IsReading == true && !IsFmaMuted
                             : !Settings.SettingsManager.Current.C680DisabledMonitorVariablesSet.Contains(row);

    /// <summary>
    /// Typed value entry. The key MUST contain "_SET" (that renders the text box, applied by Enter). The field says
    /// the default "Type a value and press Enter to set", as on every aircraft; its units and accepted range are in
    /// the hotkey guide's PANEL NOTES (HelpText never reaches a typed field, [DA40S-6]).
    /// <paramref name="currentFormat"/>: the pre-filled value's format where <paramref name="currentKey"/>'s row shows
    /// less than the field takes (Enter sets the box as it stands).
    /// </summary>
    private static void AddTyped(Dictionary<string, SimVarDefinition> v, string key, string display, string units,
        string? currentKey = null, string? currentFormat = null)
    {
        if (!key.Contains("_SET")) throw new ArgumentException("typed entry keys must contain _SET", nameof(key));
        v[key] = new SimVarDefinition
        {
            Name = key, DisplayName = "Set " + display, Type = SimVarType.LVar, Units = units,
            UpdateFrequency = UpdateFrequency.Never, IsAnnounced = false,
            CurrentValueSourceKey = currentKey ?? string.Empty, CurrentValueFormat = currentFormat
        };
    }

    /// <summary>Read-only numeric row from an L:var.</summary>
    private static void AddReadout(Dictionary<string, SimVarDefinition> v, string key, string lvar, string display,
        string units, string format)
        => v[key] = new SimVarDefinition
        {
            Name = lvar, DisplayName = display, Type = SimVarType.LVar, Units = units,
            UpdateFrequency = UpdateFrequency.OnRequest, IsAnnounced = false, RenderAsReadOnlyStatus = true, Format = format
        };

    /// <summary>Read-only numeric row from a stock SimVar.</summary>
    private static void AddSimReadout(Dictionary<string, SimVarDefinition> v, string key, string simvar, string display,
        string units, string format)
        => v[key] = new SimVarDefinition
        {
            Name = simvar, DisplayName = display, Type = SimVarType.SimVar, Units = units,
            UpdateFrequency = UpdateFrequency.OnRequest, IsAnnounced = false, RenderAsReadOnlyStatus = true, Format = format
        };

    /// <summary>Read-only two-state row (a lamp, a valve) from an L:var or a SimVar.</summary>
    private static void AddFlag(Dictionary<string, SimVarDefinition> v, string key, string name, string display,
        string off, string on, bool simvar = false)
        => v[key] = new SimVarDefinition
        {
            Name = name, DisplayName = display, Type = simvar ? SimVarType.SimVar : SimVarType.LVar,
            Units = simvar ? "bool" : "number", UpdateFrequency = UpdateFrequency.OnRequest, IsAnnounced = false,
            RenderAsReadOnlyStatus = true, ValueDescriptions = new Dictionary<double, string> { [0] = off, [1] = on }
        };

    /// <summary>
    /// A cockpit light that SPEAKS when it changes ("Left ELEC Light: EMER bus connected"): an
    /// <see cref="AddFlag"/> made Continuous and announced, so it also earns its own Ctrl+M row that
    /// mutes it. The words say what the vendor's own code sets the light from, never a guessed legend.
    /// </summary>
    private static void AddLamp(Dictionary<string, SimVarDefinition> v, string key, string name, string display,
        string off, string on, bool simvar = false)
    {
        AddFlag(v, key, name, display, off, on, simvar);
        v[key].UpdateFrequency = UpdateFrequency.Continuous;
        v[key].IsAnnounced = true;
    }

    /// <summary>
    /// Pairs a switch the pilot sets with the light that shows what the system did: a pick on the
    /// panel silences the light's change for the echo window (the screen reader already said the pick,
    /// CORE-7), whatever value it lands on, since the light's encoding is not the switch's.
    /// </summary>
    private static void PairLamp(Dictionary<string, SimVarDefinition> v, string switchKey, string lampKey)
    {
        v[switchKey].UiEchoVariable = lampKey;
        v[lampKey].UiEchoMatchesAnyValue = true;
    }

    /// <summary>Read-only described state with more than two positions.</summary>
    private static void AddStateReadout(Dictionary<string, SimVarDefinition> v, string key, string name, string display,
        Dictionary<double, string> descriptions, bool simvar = false, string units = "number")
        => v[key] = new SimVarDefinition
        {
            Name = name, DisplayName = display, Type = simvar ? SimVarType.SimVar : SimVarType.LVar, Units = units,
            UpdateFrequency = UpdateFrequency.OnRequest, IsAnnounced = false, RenderAsReadOnlyStatus = true,
            ValueDescriptions = descriptions
        };

    /// <summary>A row MSFSBA computes: the name is the key (no such L:var, the sim answers 0) and TryGetDisplayOverride renders it.</summary>
    private static void AddDerived(Dictionary<string, SimVarDefinition> v, string key, string display)
        => v[key] = new SimVarDefinition
        {
            Name = key, DisplayName = display, Type = SimVarType.LVar, Units = "number",
            UpdateFrequency = UpdateFrequency.OnRequest, IsAnnounced = false, RenderAsReadOnlyStatus = true
        };

    /// <summary>
    /// A background state that SPEAKS on change (the master lamps): Continuous + announced with
    /// value-only phrases, so the pilot hears "Master caution" and knows to press Alt+E.
    /// </summary>
    private static void AddAnnounced(Dictionary<string, SimVarDefinition> v, string key, string name, string display,
        string offPhrase, string onPhrase)
        => v[key] = new SimVarDefinition
        {
            Name = name, DisplayName = display, Type = SimVarType.LVar, Units = "number",
            UpdateFrequency = UpdateFrequency.Continuous, IsAnnounced = true, AnnounceValueOnly = true,
            RenderAsReadOnlyStatus = true, ValueDescriptions = new Dictionary<double, string> { [0] = offPhrase, [1] = onPhrase }
        };

    /// <summary>Promote a readout into the batch cache for a hotkey or a derived row; announced to earn the slot, silenced by name.</summary>
    private static void Cache(Dictionary<string, SimVarDefinition> v, string key)
    {
        v[key].UpdateFrequency = UpdateFrequency.Continuous;
        v[key].IsAnnounced = true;
        v[key].ExcludeFromMonitorManager = true;
        SilentCachedReadouts.TryAdd(key, 0);
    }

    // Filled as each definition builds its variables; definitions can be built on several threads at once.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte> SilentCachedReadouts = new(StringComparer.Ordinal);

    /// <summary>The truthful answer to "will this speak" for the tests.</summary>
    public static IReadOnlyCollection<string> SilentCachedReadoutKeys => SilentCachedReadouts.Keys.ToArray();

    private static bool IsSilentCachedReadout(string key) => SilentCachedReadouts.ContainsKey(key);

    /// <summary>Cache read for the hotkeys and derived rows. Null until the variable has been delivered.</summary>
    private static double? ReadNow(SimConnectManager simConnect, string key) => simConnect.GetCachedVariableValue(key);

    private static string N(double? v, string format = "0")
        => v == null ? "not read" : v.Value.ToString(format, System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The definition's own copy of every delivered value, for derived rows and hotkeys without a SimConnectManager.</summary>
    private readonly Dictionary<string, double> _live = new(StringComparer.Ordinal);
    private double Live(string key) => _live.TryGetValue(key, out var x) ? x : 0;
    private bool Has(string key) => _live.ContainsKey(key);
}
