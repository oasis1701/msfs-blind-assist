using System;
using System.Collections.Generic;
using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Aircraft.DA40;

/// <summary>
/// A light selected ON that is not lit.
///
/// ⚠️ Never compare against the `L:STATE_LIGHT_*` variables (DA40F-2). They are COWS's SAVE-STATE
/// mirrors, not the lamps, as the model's own logic says in two lines —
/// <c>(A:LIGHT LANDING, Bool) (&gt;L:STATE_LIGHT_LGN)</c> on save and
/// <c>(L:STATE_LIGHT_LGN) (&gt;K:LANDING_LIGHTS_SET, Bool)</c> on restore. A mirror disagrees with
/// what it mirrors only for the frame it takes to catch up.
///
/// What gates a light is the sim's own circuit:
///
///   (L:CB_LDL) 0 ==                                   breaker in
///   (L:FAILURES_LIGHT_LDG) 1 == ! and                 and not failed
///   (L:ELEC_BUS_ESS_VOLT) ... 19 &gt; and                and the bus above 19 volts
///   if{ ... connect circuit 14 ... }
///
/// So <c>CIRCUIT ON:n</c> is true only when the light is switched on AND its breaker is in
/// AND its bulb has not failed AND the bus can power it. Measured live, both ways: with
/// CB_LDL in, LIGHT LANDING 1 and CIRCUIT ON:14 1; with it pulled, LIGHT LANDING stayed 1
/// and CIRCUIT ON:14 went to 0. `L:CB_LDL` is only the handle; the sim's circuit carries the
/// current (and in the other direction, a SIM-level pulled breaker kills its circuit while
/// `L:CB_*` still reads IN, DA40F-1).
///
/// It says one short sentence, and nothing when the fault clears: the pilot either turned the
/// light off, in which case the switch already spoke, or reset the breaker and knows.
/// </summary>
public partial class CowsDA40Definition
{
    /// <summary>
    /// How long a light must be dark before it is called a fault.
    ///
    /// The circuit follows the switch quickly but not on the same frame, and this also
    /// swallows the moment during a start when the bus dips below the 19 volts the model
    /// requires. A real failed bulb stays failed.
    /// </summary>
    private const int LampSettleMs = 1200;

    /// <summary>
    /// The switch, the circuit that proves it is lit, and what to call it.
    ///
    /// Circuit numbers are the model's own, from its breaker logic: 14 landing, 27 position,
    /// 28 taxi.
    ///
    /// ⚠️ The strobe is not its circuit. The model FLASHES it by connecting circuit 26 for a
    /// quarter of a second in every 1.25 (`L:STROBE_TIMMER` past 1 sets `L:STROBE_ON`, which
    /// connects the circuit), so a one-second sample of `CIRCUIT ON:26` reads "not powered"
    /// four times in five. The flash timer is the lamp: the model advances it only while the switch is
    /// on, `CB_STB` is in and the main bus is above 20.5 volts, and holds it at exactly 0
    /// otherwise. The ACL failure does not stop it - the gate reads `L:FAILURES_ACL_LIGHT`,
    /// which nothing writes, while the failure itself is `L:FAILURES_LIGHT_ACL` and only adds
    /// its 200 watt short to the bus - so the strobe keeps flashing through it, as modelled.
    ///
    /// The CABIN lights are deliberately absent even though they have circuits (29 and 30):
    /// their switch is a three-position selector rather than an on/off, and the aeroplane
    /// also toggles them from a clickspot on the airspeed indicator, so "selected on" is not
    /// a single clean state to compare against.
    /// </summary>
    private static readonly (string Switch, string Circuit, string What)[] LampPairs =
    {
        ("DA40_LIGHT_LANDING",  "DA40_CIRCUIT_LANDING",  "Landing light"),
        ("DA40_LIGHT_TAXI",     "DA40_CIRCUIT_TAXI",     "Taxi light"),
        ("DA40_LIGHT_POSITION", "DA40_CIRCUIT_POSITION", "Position lights"),
        ("DA40_LIGHT_STROBE",   "DA40_STROBE_FLASH",     "Strobe lights")
    };

    /// <summary>Exposed for the tests, which check both halves of every pair are cached.</summary>
    public static IReadOnlyList<(string Switch, string Circuit, string What)> LampPairKeys => LampPairs;

    /// <summary>The circuit readouts, which exist only so this comparison can be made.</summary>
    internal static void AddLampCircuits(Dictionary<string, SimVarDefinition> v)
    {
        Add("DA40_CIRCUIT_LANDING", 14, "Landing Light Circuit");
        Add("DA40_CIRCUIT_POSITION", 27, "Position Light Circuit");
        Add("DA40_CIRCUIT_TAXI", 28, "Taxi Light Circuit");

        Watch("DA40_STROBE_FLASH", "STROBE_TIMMER", "Strobe Flash Timer", SimVarType.LVar, "number");

        void Add(string key, int index, string label) =>
            Watch(key, "CIRCUIT ON:" + index, label, SimVarType.SimVar, "bool");

        void Watch(string key, string name, string label, SimVarType type, string units)
        {
            v[key] = new SimVarDefinition
            {
                Name = name,
                DisplayName = label,
                Type = type,
                Units = units,
                // Continuous and announced to reach the batch cache; silenced and kept out
                // of the Monitor Manager below, because on its own a circuit switching is
                // just the light switch's echo.
                UpdateFrequency = UpdateFrequency.Continuous,
                IsAnnounced = true,
                ExcludeFromMonitorManager = true,
                ValueDescriptions = units == "bool"
                    ? new Dictionary<double, string> { [0] = "Not powered", [1] = "Powered" }
                    : new Dictionary<double, string>()
            };
        }
    }

    private System.Windows.Forms.Timer? _lampTimer;
    private ScreenReaderAnnouncer? _lampAnnouncer;
    private SimConnectManager? _lampSimConnect;
    private readonly Dictionary<string, bool> _lampFaulted = new(StringComparer.Ordinal);
    private readonly Dictionary<string, bool> _lampLit = new(StringComparer.Ordinal);

    /// <summary>
    /// Whether a lamp readout says lit: a circuit reads 1, the strobe's flash timer anything
    /// but its resting 0.
    /// </summary>
    internal static bool LampReadsLit(double value) => value > 1e-6;

    /// <summary>
    /// A light switched on and dark, with the battery master on. ⚠️ THE MASTER OFF IS NOT A
    /// FAULT: every lamp is dark without power, and switching it off said "Taxi light not lit /
    /// Position lights not lit" over a shutdown at VCRI (2026-10-19). With the master on, a dark
    /// lamp speaks even on a dead bus - that is a real electrical symptom.
    /// </summary>
    internal static bool LampFaulted(double sw, double circuit, bool masterOn)
        => masterOn && sw >= 0.5 && !LampReadsLit(circuit);

    /// <summary>How many settles in a row a dead main bus puts the verdict off: about ten seconds.</summary>
    internal const int LampDeadBusLooks = 8;
    private int _lampDeadBusLooks;

    /// <summary>
    /// Whether the verdict waits because the main bus is dead. ⚠️ A FLIGHT LOAD LOOKS LIKE A DEAD
    /// BUS: the sim publishes the new aircraft with its light switches on and every bus at 0 two to
    /// six seconds BEFORE it says the aircraft is loaded, so the load's quiet period
    /// (<see cref="DA40LoadSettle"/>) had not begun and the watch said "Strobe lights not lit" on
    /// every load (measured 2026-12-31). A bus that is still dead after the wait is a real symptom
    /// and speaks (DA40F-14). Inside the quiet period nothing waits: the verdict is only recorded.
    /// </summary>
    internal static bool LampVerdictWaitsForBus(bool settling, double? mainBusVolts, int looks)
        => !settling && mainBusVolts < BusDeadVolts && looks < LampDeadBusLooks;

    /// <summary>
    /// Notes that a switch or a circuit moved and arms the settle. Returns true for a
    /// CIRCUIT, which is how the circuit readouts stay out of the generic announcer.
    /// </summary>
    private bool NoteLampChange(string varKey, double value, ScreenReaderAnnouncer announcer)
    {
        bool isCircuit = false, isSwitch = false;
        foreach (var pair in LampPairs)
        {
            if (pair.Circuit == varKey) isCircuit = true;
            if (pair.Switch == varKey) isSwitch = true;
        }

        if (!isCircuit && !isSwitch) return false;

        _lampAnnouncer = announcer;

        // A lamp re-arms the settle only when it goes from lit to dark or back. The strobe's
        // flash timer changes on every sample while it runs, and a stop-then-start on each of
        // those would hold the settle off for as long as the strobe flashes.
        if (isCircuit)
        {
            bool lit = LampReadsLit(value);
            bool known = _lampLit.TryGetValue(varKey, out bool wasLit);
            _lampLit[varKey] = lit;
            if (known && wasLit == lit) return true;
        }

        if (_lampTimer == null)
        {
            _lampTimer = new System.Windows.Forms.Timer { Interval = LampSettleMs };
            _lampTimer.Tick += (_, _) => UnderLoadSettle(_lampAnnouncer, FlushLampWatch);
        }

        // Stop-then-start: only the state the pair comes to REST in is judged.
        _lampTimer.Stop();
        _lampTimer.Start();

        // A circuit never reaches the generic announcer; a switch always does, because a
        // switch moving is news in its own right and always was.
        return isCircuit;
    }

    private void FlushLampWatch()
    {
        _lampTimer?.Stop();
        if (_lampAnnouncer == null || _lampSimConnect == null) return;

        var muted = Settings.SettingsManager.Current.DA40DisabledMonitorVariablesSet;

        // ⚠️ NOT WHILE THE STARTER TURNS. Cranking pulls the bus under the strobe's 20.5 V
        // gate for as long as the key is held - six to twelve seconds, far past the settle -
        // and the watch said "Strobe lights not lit" on an in-flight restart (2026-10-12).
        // That is the start, not a fault; the verdict waits for the key to come back, when the
        // lamp's own change re-arms this settle.
        // The NG reads its key in START; the XLS, which has no key-position row, its starter.
        if ((_lampSimConnect.GetCachedVariableValue("DA40_START_KEY_POSITION") ?? 0) > 1.5 ||
            (_lampSimConnect.GetCachedVariableValue("DA40_MAG_STARTER") ?? 0) > 0.5)
        {
            // Look again after the settle, so a lamp still dark once the key is back is judged.
            _lampTimer?.Start();
            return;
        }

        if (LampVerdictWaitsForBus(_loadSettle.Settling, _lastMainBusVolts, _lampDeadBusLooks))
        {
            _lampDeadBusLooks++;
            _lampTimer?.Start();
            return;
        }
        _lampDeadBusLooks = 0;

        bool masterOn = (_lampSimConnect.GetCachedVariableValue("DA40_ELEC_MASTER_BATTERY") ?? 1) >= 0.5;

        foreach (var pair in LampPairs)
        {
            // Muting the SWITCH mutes this too - they are one thing to a pilot. Checked
            // here because this speaks from a TIMER, outside the wrap that mutes
            // ProcessSimVarUpdate.
            if (muted.Contains(pair.Switch)) continue;

            double? sw = _lampSimConnect.GetCachedVariableValue(pair.Switch);
            double? circuit = _lampSimConnect.GetCachedVariableValue(pair.Circuit);
            if (sw is null || circuit is null) continue;

            bool faulted = LampFaulted(sw.Value, circuit.Value, masterOn);

            // Only the transition INTO a fault is spoken. Coming out of one is silent: the
            // pilot either switched the light off, and the switch already said so, or put
            // the breaker back in, and they know.
            _lampFaulted.TryGetValue(pair.Switch, out bool was);
            if (faulted == was) continue;
            _lampFaulted[pair.Switch] = faulted;

            if (faulted) _lampAnnouncer.AnnounceImmediate(pair.What + " not lit");
        }
    }

    /// <summary>
    /// Handed the connection so the settle can read both halves of a pair. ⚠️ It also starts the
    /// quiet period (DA40-14): MainForm calls this at start-up and on every switch to the DA40, the
    /// two times this definition meets the sim with no flight load or lost connection before it. In
    /// the main menu the sim already holds a DA40 with its switches on and its lamps dark, and the
    /// watch called all four lights "not lit" there (2027-01-01).
    /// </summary>
    public void AttachLampWatch(SimConnectManager simConnect)
    {
        _lampSimConnect = simConnect;
        _loadSettle.Begin();
    }

    private void StopLampWatch()
    {
        try { _lampTimer?.Stop(); _lampTimer?.Dispose(); } catch { }
        _lampTimer = null;
        _lampDeadBusLooks = 0;
        _lampFaulted.Clear();
        _lampLit.Clear();
    }
}
