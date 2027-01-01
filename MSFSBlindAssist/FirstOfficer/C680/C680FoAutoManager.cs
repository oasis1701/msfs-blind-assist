using MSFSBlindAssist.Accessibility;

namespace MSFSBlindAssist.FirstOfficer.C680;

/// <summary>
/// When the yaw damper comes off for a landing. Pure: fed one sample at a time.
///
/// The aircraft's Before Landing list has the autopilot disengaged before its minimum use height and the yaw
/// damper before landing, in that order; with the yaw damper on, the rudder does not steer the nosewheel
/// ([C680-50]). So the yaw damper is switched off:
/// <list type="bullet">
/// <item>on an approach (descending below <see cref="ApproachBelowAglFt"/> with the gear handle down), as soon
/// as the autopilot reads off: the First Officer follows the pilot, however low the autopilot is flown;</item>
/// <item>at touchdown, if it is still on: the backstop for the roll-out.</item>
/// </list>
/// It is NEVER switched off in the air while the autopilot is engaged or unread: the autopilot may depend on
/// it. Once per approach: after it has acted, it waits for a climb back above the gate or a touchdown, so a yaw
/// damper the pilot switches on again is not fought.
/// </summary>
public sealed class C680YawDamperLanding
{
    /// <summary>The approach gate: below this height above the ground, descending, with the gear handle down.</summary>
    public const double ApproachBelowAglFt = 1500;

    private bool _actedThisApproach;
    private bool _wasOnGround = true;

    public void Reset()
    {
        _actedThisApproach = false;
        _wasOnGround = true;
    }

    /// <summary>
    /// True when the yaw damper should be switched off now. <paramref name="yawDamperOn"/> and
    /// <paramref name="autopilotOn"/> are null while unread: an unread yaw damper is never written, an unread
    /// autopilot counts as engaged in the air.
    /// </summary>
    public bool Feed(bool onGround, double altitudeAglFt, double verticalSpeedFpm, bool gearHandleDown,
        bool? yawDamperOn, bool? autopilotOn)
    {
        bool touchdown = onGround && !_wasOnGround;
        _wasOnGround = onGround;

        if (onGround)
        {
            _actedThisApproach = false;
            return touchdown && yawDamperOn == true;
        }

        if (altitudeAglFt > ApproachBelowAglFt) { _actedThisApproach = false; return false; }
        if (_actedThisApproach || yawDamperOn != true || autopilotOn != false) return false;
        if (!gearHandleDown || verticalSpeedFpm > 0) return false;
        _actedThisApproach = true;
        return true;
    }
}

/// <summary>
/// How long both engines have run with the throttles at idle: the Parking list's "two minutes at idle" before the
/// RUN/STOP buttons go to Stop. Pure: fed one sample at a time, clock in milliseconds.
/// </summary>
public sealed class C680IdleTimer
{
    /// <summary>"Engines: operate at idle for two minutes prior to shutdown".</summary>
    public const int CoolSeconds = 120;

    private bool _fed;
    private long? _idleSinceMs;

    public void Reset()
    {
        _fed = false;
        _idleSinceMs = null;
    }

    /// <summary><paramref name="idleAndRunning"/> is null while unread: an unread sample tells nothing and is dropped.</summary>
    public void Feed(bool? idleAndRunning, long nowMs)
    {
        if (idleAndRunning == null) return;
        _fed = true;
        if (idleAndRunning == false) _idleSinceMs = null;
        else _idleSinceMs ??= nowMs;
    }

    /// <summary>1 once idle for <see cref="CoolSeconds"/>, 0 before, NaN while never fed.</summary>
    public double Cooled(long nowMs)
        => !_fed ? double.NaN : _idleSinceMs is { } since && nowMs - since >= CoolSeconds * 1000L ? 1 : 0;

    /// <summary>
    /// Whether the Parking flow may go past its idle wait: the two minutes have run, or both engines are already
    /// stopped (stopped by hand, or BA started after they were), where there is nothing left to cool. Without this the
    /// wait could never pass and the flow stopped there, leaving the lights, signs and transponder (parked at TJSJ,
    /// 2026-12-17). <paramref name="enginesStopped"/> unread (NaN) decides nothing. Pure.
    /// </summary>
    public static double CooledOrStopped(double cooled, double enginesStopped)
        => enginesStopped > 0.5 ? 1 : cooled;
}

/// <summary>
/// The Citation Sovereign+ First Officer's automation layer: the "Manage yaw damper" setting's landing part
/// (<see cref="C680YawDamperLanding"/>) and, with "Auto-manage flaps" on, the flap schedule on the aircraft's own
/// speeds (<see cref="C680FlapSchedule"/>, [FOC-11]). The gear and the autopilot engagement are the universal
/// automation's, floored at the aircraft's own 400 ft (FO-17).
/// </summary>
public sealed class C680FoAutoManager : IFoAutoManager
{
    private readonly C680FoActionExecutor _executor;
    private readonly C680FoStateEvaluator _state;
    private readonly ScreenReaderAnnouncer _announcer;
    private readonly Func<bool> _manageYawDamper;
    private readonly C680YawDamperLanding _landing = new();

    public C680FoAutoManager(C680FoActionExecutor executor, C680FoStateEvaluator state, ScreenReaderAnnouncer announcer,
        Func<bool> manageYawDamper)
    {
        _executor = executor;
        _state = state;
        _announcer = announcer;
        _manageYawDamper = manageYawDamper;
    }

    private readonly C680FlapSchedule _flaps = new();
    private bool _autoFlaps;

    public bool AutoFlapsEnabled
    {
        get => _autoFlaps;
        set
        {
            if (value && !_autoFlaps) _flaps.SwitchedOn();
            _autoFlaps = value;
        }
    }

    public void Reset()
    {
        _landing.Reset();
        _flaps.Reset();
        _state.IdleTimer.Reset();
    }

    public void Update(double altitudeMsl, double verticalSpeedFpm, double altitudeAgl, double airspeedKts, bool onGround)
    {
        // The idle timer counts whether or not the First Officer can write: Parking's cut waits on it.
        double idle = _state.GetValue(C680FoStateEvaluator.ThrottlesIdleField);
        double running = _state.GetValue(C680FoStateEvaluator.EnginesRunningField);
        _state.IdleTimer.Feed(double.IsNaN(idle) || double.IsNaN(running) ? null : idle > 0.5 && running > 0.5, Environment.TickCount64);

        if (!_executor.IsAvailable) return;
        // The schedule keeps tracking with the setting off; the aircraft's speeds are only read while it is on.
        double flaps = _state.GetValue(C680FlapsKey);
        if (_flaps.Feed(new C680FlapSchedule.Sample(DateTime.UtcNow, onGround, altitudeMsl, altitudeAgl, verticalSpeedFpm, airspeedKts, flaps,
                _state.IsOn(C680FoStateEvaluator.GearDownLockedField), _autoFlaps ? _state.FlapNumbers : null), _autoFlaps) is { } position)
        {
            _ = _executor.Set(C680FlapsKey, position);
            string words = _state.Describe(C680FlapsKey, position)?.ToLowerInvariant() ?? position.ToString(System.Globalization.CultureInfo.InvariantCulture);
            _announcer.Announce($"Speed checked. Flaps {words}.");
        }
        // The detector keeps tracking with the setting off, so switching it on mid-approach starts clean.
        bool act = _landing.Feed(onGround, altitudeAgl, verticalSpeedFpm, _state.IsOn("C680_GEAR"),
            Flag(_state.GetValue("C680_AP_YD")), Flag(_state.GetValue("C680_AP_MASTER")));
        if (!act || !_manageYawDamper()) return;
        _ = _executor.Set("C680_AP_YD", 0);
        _announcer.Announce("Yaw damper off.");
    }

    private const string C680FlapsKey = MSFSBlindAssist.Aircraft.Citation680.SkywardC680Definition.FlapsKey;

    private static bool? Flag(double v) => double.IsNaN(v) ? null : v > 0.5;
}
