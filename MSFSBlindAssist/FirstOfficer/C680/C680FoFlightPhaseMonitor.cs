using MSFSBlindAssist.Accessibility;

namespace MSFSBlindAssist.FirstOfficer.C680;

/// <summary>
/// The Citation Sovereign+'s altitude-crossing automation, each part behind its own setting.
///
/// 10,000 ft (FO-19): the aircraft's short card says "when passing 10,000" in Climb and Descent. Climbing through
/// 10,300 the recognition and taxi lights go off, descending through 9,700 they come back on.
///
/// Transition altitude and level (SimBrief only, no default; FO-23): climbing through the transition altitude both
/// altimeters are set to standard (the aircraft's own BARO STD press); descending through the transition level it
/// takes them out of standard again only if that climb set them, and says to set the local pressure
/// (<see cref="C680TransitionStd"/>). It never sets a QNH value itself: the local pressure is the Captain's to give.
///
/// Seat belt sign (<see cref="SeatbeltAutomation"/>): the SEAT BELTS button, at 10,000 ft or at top of climb and
/// top of descent, as the setting says.
/// </summary>
public sealed class C680FoFlightPhaseMonitor : IFoPhaseMonitor
{
    private readonly C680FoActionExecutor _executor;
    private readonly ScreenReaderAnnouncer _announcer;
    private readonly TransitionCrossingDetector _trans = new();
    private readonly C680TransitionStd _std = new();
    private readonly SeatbeltAutomation _seatbelt;

    private const int LightsThresholdFt = 10_000;
    private const int HysteresisFt = 300;
    private const int NoTransitionReminderFt = 18_000;

    private bool? _prevAbove10k;
    private bool _noTransReminderFired;

    public C680FoFlightPhaseMonitor(C680FoActionExecutor executor, ScreenReaderAnnouncer announcer)
    {
        _executor = executor;
        _announcer = announcer;
        _seatbelt = new SeatbeltAutomation(on => { _ = _executor.Set("C680_SEAT_BELTS", on ? 1 : 0); }, announcer.Announce);
    }

    public bool AutoLights10kEnabled { get; set; } = true;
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
        _std.Reset();
        _noTransReminderFired = false;
        _seatbelt.Reset();
    }

    public void Update(double altitudeFt, double verticalSpeedFpm, bool onGround)
    {
        if (!_executor.IsAvailable) return;

        bool climbing = verticalSpeedFpm > 150;
        bool descending = verticalSpeedFpm < -150;

        Check10kCrossing(altitudeFt, climbing, descending);

        if (_trans.HasThresholds)
            CheckTransitionCrossing(altitudeFt, climbing, descending);
        else
            CheckNoTransitionReminder(altitudeFt, climbing);

        _seatbelt.Update(altitudeFt, verticalSpeedFpm, onGround);
    }

    private void Check10kCrossing(double alt, bool climbing, bool descending)
    {
        bool nowAbove = alt > LightsThresholdFt + HysteresisFt;
        bool nowBelow = alt < LightsThresholdFt - HysteresisFt;

        if (AutoLights10kEnabled)
        {
            // Direction gates are "not descending" / "not climbing", so a vertical-speed lull on the crossing
            // sample cannot use up the latch without acting.
            if (!descending && nowAbove && _prevAbove10k == false)
            {
                _ = _executor.Set("C680_RECOG", 0);
                _ = _executor.Set("C680_TAXI", 0);
                _announcer.Announce("Above ten thousand. Recognition and taxi lights off.");
            }
            else if (!climbing && nowBelow && _prevAbove10k == true)
            {
                _ = _executor.Set("C680_RECOG", 1);
                _ = _executor.Set("C680_TAXI", 1);
                _announcer.Announce("Below ten thousand. Recognition and taxi lights on.");
            }
        }

        // The latch keeps tracking with the setting off, so turning it on mid-flight never acts on a crossing
        // already passed (FO-19).
        if (nowAbove) _prevAbove10k = true;
        else if (nowBelow) _prevAbove10k = false;
    }

    internal const string TransitionStandardWords = "Transition altitude. All three altimeters set to standard.";

    private void CheckTransitionCrossing(double alt, bool climbing, bool descending)
    {
        var crossing = _trans.Update(alt, climbing, descending);
        if (TransitionAltimeters.ReminderInstead(crossing, AutoAltimetersEnabled) is { } reminder)
        {
            _announcer.Announce(reminder);
            return;
        }

        switch (crossing)
        {
            case TransitionCrossingDetector.Crossing.ClimbToStd:
                // All three, the standby too, as Ctrl+B's Standard: "both" (the PFDs only) left the standby on QNH.
                _ = _executor.AltimetersStandard();
                _std.OnClimbSetStandard();
                _announcer.Announce(TransitionStandardWords);
                break;
            case TransitionCrossingDetector.Crossing.DescendToQnh:
                var (takeOut, speech) = _std.OnDescent();
                if (takeOut) _ = _executor.AltimetersOffStandard();
                _announcer.Announce(speech);
                break;
        }
    }

    private void CheckNoTransitionReminder(double alt, bool climbing)
    {
        if (!_noTransReminderFired && climbing && alt > NoTransitionReminderFt + HysteresisFt)
        {
            _noTransReminderFired = true;
            _announcer.Announce(TransitionAltimeters.NoTransitionLoadedReminder(AutoAltimetersEnabled));
        }
        else if (_noTransReminderFired && alt < NoTransitionReminderFt - 1000)
        {
            _noTransReminderFired = false;
        }
    }
}
