using MSFSBlindAssist.Accessibility;

namespace MSFSBlindAssist.FirstOfficer.SynapticA220;

/// <summary>
/// Altitude-crossing automation for the Synaptic A220 — the Headwind A330 monitor's structure.
///
/// 10,000 ft (FOAutoLights10kEnabled): climbing through 10,300 the left, right and nose landing
/// lights go OFF; descending through 9,700 they come ON. The three switches are plain
/// <c>A220_Switch</c> L:vars (Overhead/Lights.xml).
///
/// Transition altitude / level: the A220's STD button (<c>L:A22X L/R Altimeter STD</c>, CTP.xml
/// BTN_VAR) is a momentary PRESS with no readable STD state anywhere in the package, so a press
/// is a blind toggle (the iFly and MD-11 lesson: a toggle on an unread state can take a side
/// already at STD back to QNH). The FO therefore NEVER sets the altimeters here: it speaks the
/// reminder at each crossing whether or not "set altimeters automatically" is on, and says so in
/// the no-transition reminder. Seat-belt signs follow FOAutoSeatbeltMode.
/// </summary>
public sealed class A220FlightPhaseMonitor : IFoPhaseMonitor
{
    private readonly A220ActionExecutor _executor;
    private readonly ScreenReaderAnnouncer _announcer;
    private readonly SeatbeltAutomation _seatbelt;
    private readonly TransitionCrossingDetector _trans = new();

    private const int LandingLightThresholdFt = 10_000;
    private const int HysteresisFt = 300;
    private bool? _prevAbove10k;
    private bool _noTransReminderFired;

    public A220FlightPhaseMonitor(A220ActionExecutor executor, ScreenReaderAnnouncer announcer)
    {
        _executor = executor;
        _announcer = announcer;
        _seatbelt = new SeatbeltAutomation(on => { _ = _executor.SetSeatbeltSign(on); }, announcer.Announce);
    }

    public bool AutoLights10kEnabled { get; set; } = true;

    /// <summary>Stored for the interface; the A220 never writes an altimeter (see the summary).</summary>
    public bool AutoAltimetersEnabled { get; set; } = true;

    public FoSeatbeltMode AutoSeatbeltMode
    {
        get => _seatbelt.Mode;
        set => _seatbelt.Mode = value;
    }

    public void SetThresholds(int transAltFt, int transLevelFt) => _trans.SetThresholds(transAltFt, transLevelFt);

    public void SetPlannedCruiseAltitude(int? cruiseFt) => _seatbelt.PlannedCruiseFt = cruiseFt;

    public void Reset()
    {
        _prevAbove10k = null;
        _trans.Reset();
        _noTransReminderFired = false;
        _seatbelt.Reset();
    }

    public void Update(double altitudeFt, double verticalSpeedFpm, bool onGround)
    {
        if (!_executor.IsAvailable) return;
        bool climbing = verticalSpeedFpm > 150;
        bool descending = verticalSpeedFpm < -150;

        Check10kCrossing(altitudeFt, climbing, descending);
        _seatbelt.Update(altitudeFt, verticalSpeedFpm, onGround);

        if (_trans.HasThresholds)
        {
            // Always the reminder (never a write): see the summary.
            if (TransitionAltimeters.ReminderInstead(_trans.Update(altitudeFt, climbing, descending), false) is { } reminder)
                _announcer.Announce(reminder);
        }
        else if (!_noTransReminderFired && climbing && altitudeFt > 18_000 + HysteresisFt)
        {
            _noTransReminderFired = true;
            _announcer.Announce(TransitionAltimeters.NoTransitionLoadedReminder(false));
        }
        else if (_noTransReminderFired && altitudeFt < 17_000)
        {
            _noTransReminderFired = false;
        }
    }

    private void Check10kCrossing(double alt, bool climbing, bool descending)
    {
        bool nowAbove = alt > LandingLightThresholdFt + HysteresisFt;
        bool nowBelow = alt < LandingLightThresholdFt - HysteresisFt;
        if (AutoLights10kEnabled)
        {
            if (!descending && nowAbove && _prevAbove10k == false)
            {
                _ = _executor.SetLandingLights(false);
                _announcer.Announce("Above ten thousand. Landing lights off.");
            }
            else if (!climbing && nowBelow && _prevAbove10k == true)
            {
                _ = _executor.SetLandingLights(true);
                _announcer.Announce("Below ten thousand. Landing lights on.");
            }
        }
        if (nowAbove) _prevAbove10k = true;
        else if (nowBelow) _prevAbove10k = false;
    }
}
