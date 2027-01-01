using System;
using System.Collections.Generic;
using MSFSBlindAssist.Accessibility;

namespace MSFSBlindAssist.Aircraft.DA40;

/// <summary>
/// What the buses did when the master moved.
///
/// The switch position says nothing about whether power reached anything: the master can be on
/// over a dead bus (a pulled breaker, a flat battery, the essential-bus switch isolating the
/// main bus). A sighted pilot watches the panel come alive; every bus voltage is a number, and
/// numbers are silent (DA40-9), so this is what speaks them.
///
/// ⚠️ It reports and never coaches (DA40-8): one line naming what the buses came up at, never
/// what a low bus means or what to do about it.
///
/// One utterance, not a flood: every consequence of the master is a separate variable, so the
/// buses are read together, after a settle, and spoken as one sentence.
/// </summary>
public partial class CowsDA40Definition
{
    /// <summary>
    /// How long to let the buses settle before reading them.
    ///
    /// The master is a switch and the buses are a consequence, so reading them in the same
    /// breath reads the state BEFORE the switch took effect - the announcement would report
    /// the buses the pilot just left rather than the ones they just made.
    ///
    /// ⚠️ It must also exceed one batch period (1 Hz), or a bus still rising when the timer
    /// expires is read mid-climb and the settled voltage is never spoken (DA40S-2).
    /// </summary>
    private const int PowerSettleMs = 1200;

    private System.Windows.Forms.Timer? _powerSettleTimer;
    private ScreenReaderAnnouncer? _powerAnnouncer;
    private string _powerPendingLabel = "";
    private bool _powerPendingOn;

    /// <summary>The last position each master was seen in; absent until its first reading.</summary>
    private readonly Dictionary<string, bool> _powerSwitchSeen = new(StringComparer.Ordinal);

    /// <summary>
    /// True when <paramref name="value"/> MOVES a switch already seen; records it either way.
    /// The first reading only records — it is how the switch stood, not something it did.
    /// </summary>
    internal static bool PowerSwitchMoved(Dictionary<string, bool> seen, string varKey, double value)
    {
        bool on = value > 0.5;
        bool known = seen.TryGetValue(varKey, out bool was);
        seen[varKey] = on;
        return known && was != on;
    }

    /// <summary>The battery and alternator masters, whose consequence is worth reading back.</summary>
    private bool NotePowerSwitchChange(string varKey, double value, ScreenReaderAnnouncer announcer)
    {
        // ⚠️ Never the avionics master: main, essential and battery are on the battery side and
        // do not move when the avionics bus comes up (systems.cfg: bus.1 = BUS_BAT carries the
        // displays and the first radios, bus.2 = BUS_AVN only the second set). There is no
        // avionics-bus voltage to report, so it would interrupt to repeat the same sentence.
        string label;
        switch (varKey)
        {
            case "DA40_ELEC_MASTER_BATTERY": label = IsNG ? "Electric master" : "Battery master"; break;
            case "DA40_ELEC_ALT_MASTER": label = "Alternator master"; break;
            default: return false;
        }

        // ⚠️ A first reading is not a flick of the switch. The first batch after a connect
        // delivers the master as it stands, and arming on it would read the bus voltages out
        // over the connect announcements, for a switch nobody touched.
        if (!PowerSwitchMoved(_powerSwitchSeen, varKey, value)) return false;

        // ⚠️ Returns FALSE, never true. This is an ADDITION to the switch's own announcement,
        // not a replacement for it - the generic monitor still says "Electric Master: On" the
        // moment the switch moves, and this follows a second later with what happened. A pilot
        // who flicks a switch should hear the switch immediately, not after a settle.
        _powerAnnouncer = announcer;
        _powerPendingLabel = label;
        _powerPendingOn = value > 0.5;

        if (_powerSettleTimer == null)
        {
            _powerSettleTimer = new System.Windows.Forms.Timer { Interval = PowerSettleMs };
            _powerSettleTimer.Tick += (_, _) => UnderLoadSettle(_powerAnnouncer, FlushPowerSettle);
        }

        _powerSettleTimer.Stop();
        _powerSettleTimer.Start();
        return false;
    }

    private void FlushPowerSettle()
    {
        _powerSettleTimer?.Stop();
        if (_powerAnnouncer == null || _powerPendingLabel.Length == 0) return;

        // The Ctrl+M mute is checked HERE, not left to the caller - this speaks from a TIMER,
        // and the generic monitor gate only wraps ProcessSimVarUpdate. Same rule the altimeter
        // settle, the radio settle and the A32NX armed-altitude flush all follow. Muting the
        // master's own row mutes its consequence too, which is what a pilot un-ticking that row
        // is asking for.
        var muted = Settings.SettingsManager.Current.DA40DisabledMonitorVariablesSet;
        if (muted.Contains("DA40_ELEC_MASTER_BATTERY")) { _powerPendingLabel = ""; return; }

        string text = ComposeBusState(_powerPendingOn, _lastMainBusVolts, _lastEssBusVolts,
                                      _lastBattBusVolts);
        _powerPendingLabel = "";
        if (text.Length > 0) _powerAnnouncer.AnnounceImmediate(text);
    }

    // The three buses are cached as they arrive on the batch - see the note on their
    // definitions. They are silent readouts; this is the one thing that speaks them.
    private double? _lastMainBusVolts;
    private double? _lastEssBusVolts;
    private double? _lastBattBusVolts;

    private void NoteBusVoltage(string varKey, double value, ScreenReaderAnnouncer announcer)
    {
        double? was;
        switch (varKey)
        {
            case "DA40_ELEC_BUS_MAIN_VOLT": was = _lastMainBusVolts; _lastMainBusVolts = value; break;
            case "DA40_ELEC_BUS_ESS_VOLT": was = _lastEssBusVolts; _lastEssBusVolts = value; break;
            case "DA40_ELEC_BUS_BATT_VOLT": _lastBattBusVolts = value; return;
            default: return;
        }

        // A bus that dies with the master on is news (DA40F-16): a flat battery under the NG's
        // starter takes the buses from 23 V to 0 and both screens dark. With the master on (a
        // switch move reports itself above), the main or essential bus dying or coming back
        // speaks the same one-line bus state after the same settle; a crank's dip to about 20 V
        // is no collapse. The settle restarts on every change, so a bus flickering on a dying
        // battery is said once, where it came to rest.
        if (!BusCollapsedOrRestored(was, value)) return;
        if (!(_powerSwitchSeen.TryGetValue("DA40_ELEC_MASTER_BATTERY", out bool masterOn) && masterOn)) return;

        _powerAnnouncer = announcer;
        _powerPendingLabel = "bus";
        _powerPendingOn = true;
        if (_powerSettleTimer == null)
        {
            _powerSettleTimer = new System.Windows.Forms.Timer { Interval = PowerSettleMs };
            _powerSettleTimer.Tick += (_, _) => UnderLoadSettle(_powerAnnouncer, FlushPowerSettle);
        }
        _powerSettleTimer.Stop();
        _powerSettleTimer.Start();
    }

    /// <summary>Volts a bus must fall below to be dead, and rise past to be back.</summary>
    internal const double BusDeadVolts = 5, BusLiveVolts = 10;

    /// <summary>A bus dying (from live to dead) or coming back; never a first reading. Pure for the suite.</summary>
    internal static bool BusCollapsedOrRestored(double? was, double now)
        => was is double w && ((w >= BusLiveVolts && now < BusDeadVolts) || (w < BusDeadVolts && now >= BusLiveVolts));

    /// <summary>
    /// The sentence. Pure so the suite can pin it.
    ///
    /// ⚠️ A bus reading ZERO is named as zero, never softened and never explained. That is the
    /// state a pilot most needs to hear and the one an "everything normal" summary would hide.
    /// </summary>
    internal static string ComposeBusState(bool on, double? main, double? ess, double? batt)
    {
        // Switched OFF, the buses going dead is the expected consequence and saying so adds
        // nothing - the switch already said it. Only the powered case carries news.
        if (!on) return "";

        var parts = new System.Collections.Generic.List<string>();
        if (main is not null) parts.Add(FormattableString.Invariant($"main bus {main.Value:0.0} volts"));
        if (ess is not null) parts.Add(FormattableString.Invariant($"essential {ess.Value:0.0}"));
        if (batt is not null) parts.Add(FormattableString.Invariant($"battery {batt.Value:0.0}"));

        // Nothing cached yet - the first master-on of a session can land before the batch has
        // delivered a single voltage. Silence beats inventing a reading.
        if (parts.Count == 0) return "";

        return string.Join(", ", parts) + ".";
    }

    /// <summary>Stops the settle timer. Called when the aircraft is switched away.</summary>
    private void StopPowerAnnounce()
    {
        try { _powerSettleTimer?.Stop(); _powerSettleTimer?.Dispose(); } catch { }
        _powerSettleTimer = null;
        _powerPendingLabel = "";
    }
}
