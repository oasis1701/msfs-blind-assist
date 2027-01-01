namespace MSFSBlindAssist.FirstOfficer.C680;

using MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// When "Auto-manage flaps" moves the Citation's flap selector ([FOC-11]). Pure: fed one sample at a time with the clock.
/// Every speed is the aircraft's own (<see cref="C680FlapNumbers"/>); a number that is not read holds the flaps.
///
/// Approach: the next setting comes out once the airspeed is down to that setting's own speed on the touchscreen's Flap
/// Speeds page, always below its limit, and full only with the gear down and locked (full flaps with the gear up sound the
/// gear warning). Those speeds are also what the FMS holds with each setting out, so with the speed source on FMS the
/// aircraft would never slow to the next one: below <see cref="LandingGateAglFt"/> on an established descent the next
/// setting waits only for its limit (the A350's rule).
///
/// After a takeoff this watched: up at V2 plus 10 above 400 feet, the aircraft's own checklist line, on the V2 last read on
/// the ground when the avionics have dropped it since (the same flight); with no V2 set they stay the Captain's, as does
/// everything after a go-around. The approach context, the climb and the one-way commands follow the FlyByWire jets'
/// schedule: a setting the pilot moved is never fought.
/// </summary>
public sealed class C680FlapSchedule
{
    /// <summary>"FLAP Selector: UP (at or above V2 + 10 knots and above 400 feet AGL)", the aircraft's After Takeoff line.</summary>
    public const double RetractAboveV2Kts = 10, RetractAboveAglFt = 400;
    /// <summary>The approach context: a real descent (this far below the leg's highest altitude) below this height.</summary>
    public const double ApproachArmDescentFt = 300, ApproachBelowAglFt = 5000;
    /// <summary>Below this height on an established descent the next setting waits only for its limit.</summary>
    public const double LandingGateAglFt = 1500, LandingGateSinkFpm = 300, LandingGateSinkSeconds = 5;
    /// <summary>A held speed hunts around its target: this close above it counts as reached.</summary>
    public const double ReachedWithinKts = 3;
    /// <summary>Never extended closer than this to the next setting's limit.</summary>
    public const double LimitMarginKts = 5;
    /// <summary>Between two movements.</summary>
    public const double DwellSeconds = 4;
    /// <summary>A go-around: this climb with this much height regained above the approach's lowest.</summary>
    public const double GoAroundClimbFpm = 500, GoAroundGainFt = 200;
    private const double MinimumIasKts = 30;

    public readonly record struct Sample(DateTime Now, bool OnGround, double Msl, double Agl, double VerticalSpeedFpm, double Ias,
        double Flaps, bool GearDownLocked, C680FlapNumbers? Numbers);

    private bool? _wasOnGround;
    private bool _retractionArmed, _approach;
    private double _peakMsl = double.NaN, _lowestAgl = double.MaxValue;
    private int _lastExtended = -1;
    private double? _groundV2;
    private DateTime? _sinkingSince;
    private DateTime _lastMove = DateTime.MinValue;

    public void Reset()
    {
        _wasOnGround = null;
        _retractionArmed = false;
        _groundV2 = null;
        LeaveApproach();
        _sinkingSince = null;
        _lastMove = DateTime.MinValue;
    }

    /// <summary>The setting was switched on: in the air the takeoff's retraction is left to the pilot.</summary>
    public void SwitchedOn()
    {
        if (_wasOnGround != true) _retractionArmed = false;
    }

    private void LeaveApproach()
    {
        _approach = false;
        _peakMsl = double.NaN;
        _lowestAgl = double.MaxValue;
        _lastExtended = -1;
    }

    /// <summary>The position to select now, null for none. With <paramref name="act"/> false it only keeps track.</summary>
    public int? Feed(Sample s, bool act)
    {
        if (s.OnGround)
        {
            // A touchdown ends the flight: its V2 is not the next takeoff's.
            if (_wasOnGround != true) { LeaveApproach(); _sinkingSince = null; _groundV2 = null; }
            _groundV2 = s.Numbers?.V2Kts ?? _groundV2;
            _wasOnGround = true;
            _retractionArmed = true;
            return null;
        }
        _wasOnGround = false;
        if (double.IsNaN(s.Agl) || double.IsNaN(s.Msl) || double.IsNaN(s.Ias) || double.IsNaN(s.Flaps) || s.Ias < MinimumIasKts) return null;

        if (double.IsNaN(_peakMsl) || s.Msl > _peakMsl) _peakMsl = s.Msl;
        if (s.VerticalSpeedFpm < -LandingGateSinkFpm) _sinkingSince ??= s.Now; else _sinkingSince = null;
        int flaps = (int)Math.Round(s.Flaps);
        // The takeoff's retraction is over once the flaps read up, whoever moved them.
        if (flaps == 0) _retractionArmed = false;

        if (!_approach && s.VerticalSpeedFpm < -100 && s.Agl < ApproachBelowAglFt && s.Msl <= _peakMsl - ApproachArmDescentFt)
        {
            _approach = true;
            _retractionArmed = false;
        }
        if (_approach)
        {
            _lowestAgl = Math.Min(_lowestAgl, s.Agl);
            if (s.VerticalSpeedFpm > GoAroundClimbFpm && s.Agl >= _lowestAgl + GoAroundGainFt) LeaveApproach();
        }

        if (!act || s.Numbers is not { } n || (s.Now - _lastMove).TotalSeconds < DwellSeconds) return null;
        int? move = _approach ? Extend(s, n, flaps) : Retract(s, n, flaps);
        if (move == null) return null;
        _lastMove = s.Now;
        if (move == 0) _retractionArmed = false; else _lastExtended = move.Value;
        return move;
    }

    private int? Extend(Sample s, C680FlapNumbers n, int flaps)
    {
        int next = flaps + 1;
        // One way per approach: a setting the pilot took back is not put out again.
        if (s.VerticalSpeedFpm > 200 || next <= _lastExtended || n.For(next) is not { } step) return null;
        if (s.Ias >= step.LimitKts - LimitMarginKts) return null;
        if (next == n.Last && !s.GearDownLocked) return null;
        bool gate = s.Agl < LandingGateAglFt && _sinkingSince is { } since && (s.Now - since).TotalSeconds >= LandingGateSinkSeconds;
        return gate || s.Ias <= step.SpeedKts + ReachedWithinKts ? next : null;
    }

    private int? Retract(Sample s, C680FlapNumbers n, int flaps)
        => _retractionArmed && flaps > 0 && flaps < n.Last && s.VerticalSpeedFpm >= -100 && s.Agl > RetractAboveAglFt
           && (n.V2Kts ?? _groundV2) is { } v2 && s.Ias >= v2 + RetractAboveV2Kts ? 0 : null;
}
