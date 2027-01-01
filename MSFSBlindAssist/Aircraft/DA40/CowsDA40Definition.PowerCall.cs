using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Aircraft.DA40;

/// <summary>
/// The power call-out (DA40-25), on both variants: the NG's load, the XLS's manifold pressure, spoken
/// where it settles after the lever moved, and when it drifts away with the lever still. In the air the
/// engine note does not tell a pilot either: the FADEC, or the XLS's governor, holds the RPM.
/// <see cref="DA40PowerCall"/> decides what is said.
///
/// ⚠️ The gauge and the lever have keys of their own here, read per frame (<see cref="FastLever"/>), beside
/// the batched ones E, the panels, the performance tables and the red box read. Those stay on the 1 Hz
/// batch, which is too slow for this, and these stay off it (VAR-7).
/// </summary>
public partial class CowsDA40Definition
{
    /// <summary>The gauge, and the call-out's Ctrl+M row.</summary>
    private const string PowerCallKey = "DA40_POWER_CALL";
    private const string PowerCallLeverKey = "DA40_POWER_CALL_LEVER";

    /// <summary>
    /// How long after the engine fires its power is still finding its level. The XLS's manifold pressure
    /// falls from the outside air's 30 inches to about 12 on every start, with the throttle still.
    /// </summary>
    private const int PowerAfterStartMs = 10_000;

    private DA40PowerCall? _powerCallState;
    private DA40PowerCall PowerCall
        => _powerCallState ??= new(IsNG ? DA40PowerGauge.Load : DA40PowerGauge.ManifoldPressure);

    private bool? _powerEngineRunning;
    private DateTime _powerEngineFiredAt;
    private bool _powerEcuTest;

    private System.Windows.Forms.Timer? _powerCallTimer;
    private ScreenReaderAnnouncer? _powerCallAnnouncer;

    private static Dictionary<string, SimVarDefinition> BuildPowerCallVariables(bool isNg)
    {
        // The indication, as E reads it: a failed gauge is heard as the G1000 shows it.
        var gauge = isNg ? Capture("DISP_LD", "Engine Load") : Capture("DISP_MAP", "Manifold Pressure");
        gauge.Units = "number";
        gauge.ExcludeFromMonitorManager = false;

        var lever = Capture("GENERAL ENG THROTTLE LEVER POSITION:1", "Power Lever Movement");
        lever.Type = SimVarType.SimVar;
        lever.Units = "percent";

        return new() { [PowerCallKey] = FastLever(gauge), [PowerCallLeverKey] = FastLever(lever) };
    }

    /// <summary>
    /// The gauge, the lever or what decides whether they may speak was delivered. Recorded and never
    /// spoken after a load (DA40-14), with the engine stopped or only just running, and while the XLS's
    /// auto-start, which narrates its own steps, works the throttle.
    /// </summary>
    internal void NotePowerCallValue(string varKey, double value, DateTime now)
    {
        switch (varKey)
        {
            case PowerCallKey: PowerCall.ObserveGauge(value, now); break;
            case PowerCallLeverKey: PowerCall.ObserveLever(value, now); break;

            // Each variant's own answer to whether the engine runs (DA40E-16).
            case "DA40_POWER_RPM": NotePowerEngine(EngineRunningFrom(_powerEngineRunning, value) == true, now); break;
            case "DA40_XLS_COMBUSTION": NotePowerEngine(value > 0.5, now); break;

            // The ECU test runs the engine up and down by itself.
            case "DA40_ECU_TEST_STEP": _powerEcuTest = value > 0; return;
            default: return;
        }

        bool settlingIn = _powerEngineRunning != true || (now - _powerEngineFiredAt).TotalMilliseconds < PowerAfterStartMs;
        if (settlingIn || _loadSettle.Settling || _autoStartMovesLevers || now < _leverQuietUntil) PowerCall.Adopt();
    }

    private void NotePowerEngine(bool running, DateTime now)
    {
        if (running && _powerEngineRunning != true) _powerEngineFiredAt = now;
        _powerEngineRunning = running;
    }

    /// <summary>What the power call-out has to say now; empty when nothing.</summary>
    internal string DuePowerCall(DateTime now, Func<string, bool> muted)
        => PowerCall.Due(now, holdDrift: _powerEcuTest) is string said && !muted(PowerCallKey) ? said : "";

    private void NotePowerCall(string varKey, double value, ScreenReaderAnnouncer announcer)
    {
        NotePowerCallValue(varKey, value, DateTime.UtcNow);
        if (!PowerCall.Pending) return;
        _powerCallAnnouncer = announcer;
        if (_powerCallTimer == null)
        {
            // Runs only while a call may be due.
            _powerCallTimer = new System.Windows.Forms.Timer { Interval = 50 };
            _powerCallTimer.Tick += (_, _) => UnderLoadSettle(_powerCallAnnouncer, FlushPowerCall);
        }
        if (!_powerCallTimer.Enabled) _powerCallTimer.Start();
    }

    private void FlushPowerCall()
    {
        // The Ctrl+M mute is checked here: this speaks from a timer, outside the monitor gate.
        string said = DuePowerCall(DateTime.UtcNow, Muted);
        if (!PowerCall.Pending) _powerCallTimer?.Stop();
        // Queued: closing the throttle in the flare must not cut off a height call-out.
        if (said.Length > 0) _powerCallAnnouncer?.Announce(said);
    }

    /// <summary>Stops the timer and forgets the values. Called when the aircraft is switched away.</summary>
    private void StopPowerCall()
    {
        _powerCallTimer?.Stop();
        _powerCallTimer?.Dispose();
        _powerCallTimer = null;
        _powerCallAnnouncer = null;
        PowerCall.Reset();
    }
}
