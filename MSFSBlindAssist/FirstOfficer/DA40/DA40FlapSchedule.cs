using MSFSBlindAssist.Aircraft.DA40;

namespace MSFSBlindAssist.FirstOfficer.DA40;

/// <summary>
/// When "Auto-manage flaps" moves the DA40's flap switch ([FOD-8]). Pure: fed one sample at a time with the clock.
/// The speeds are the flight manual's (<see cref="DA40Speeds"/>); a number that is not read holds the flaps.
///
/// After a take-off it watched: UP above 400 feet once at the climb speed with flaps T/O. On an approach: T/O below
/// <see cref="TakeoffFlapsBelowAglFt"/>, LDG below <see cref="LandingFlapsBelowAglFt"/>, each only under its limit speed,
/// so a pilot who comes in fast gets them late or not at all. After a go-around they are the Captain's.
/// One way per approach: a setting the pilot moved is never fought.
/// </summary>
public sealed class DA40FlapSchedule
{
    public const int Up = 0, Takeoff = 1, Landing = 2;

    public const double RetractAboveAglFt = 400;
    /// <summary>T/O on the base leg of a 1,000 ft circuit and at about the final approach fix of an ILS: the COWS checklist's places.</summary>
    public const double TakeoffFlapsBelowAglFt = 1500;
    /// <summary>LDG on final, half a minute before the light aircraft's stable gate at 300 ft.</summary>
    public const double LandingFlapsBelowAglFt = 600;
    /// <summary>The approach context: a real descent, this far below the leg's highest altitude.</summary>
    public const double ApproachArmDescentFt = 300;
    /// <summary>Never extended closer than this to the setting's limit.</summary>
    public const double LimitMarginKts = 5;
    /// <summary>Between two movements.</summary>
    public const double DwellSeconds = 10;
    /// <summary>A go-around: this climb with this much height regained above the approach's lowest.</summary>
    public const double GoAroundClimbFpm = 300, GoAroundGainFt = 200;
    private const double MinimumIasKts = 30;

    public readonly record struct Sample(DateTime Now, bool OnGround, double Msl, double Agl, double VerticalSpeedFpm, double Ias, double Flaps);

    private readonly DA40Speeds _speeds;
    private bool? _wasOnGround;
    private bool _retractionArmed, _approach;
    private double _peakMsl = double.NaN, _lowestAgl = double.MaxValue;
    private int _lastExtended = -1;
    private DateTime _lastMove = DateTime.MinValue;

    public DA40FlapSchedule(DA40Variant variant) => _speeds = DA40Speeds.For(variant);

    public void Reset()
    {
        _wasOnGround = null;
        _retractionArmed = false;
        LeaveApproach();
        _lastMove = DateTime.MinValue;
    }

    /// <summary>The setting was switched on: in the air the take-off's retraction is left to the pilot.</summary>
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
            if (_wasOnGround != true) LeaveApproach();
            _wasOnGround = true;
            _retractionArmed = true;
            return null;
        }
        _wasOnGround = false;
        if (double.IsNaN(s.Agl) || double.IsNaN(s.Msl) || double.IsNaN(s.VerticalSpeedFpm) || double.IsNaN(s.Ias) || double.IsNaN(s.Flaps)
            || s.Ias < MinimumIasKts) return null;

        if (double.IsNaN(_peakMsl) || s.Msl > _peakMsl) _peakMsl = s.Msl;
        int flaps = (int)Math.Round(s.Flaps);
        // The take-off's retraction is over once the flaps read up, whoever moved them.
        if (flaps == Up) _retractionArmed = false;

        if (!_approach && s.VerticalSpeedFpm < -100 && s.Msl <= _peakMsl - ApproachArmDescentFt)
        {
            _approach = true;
            _retractionArmed = false;
        }
        if (_approach)
        {
            _lowestAgl = Math.Min(_lowestAgl, s.Agl);
            if (s.VerticalSpeedFpm > GoAroundClimbFpm && s.Agl >= _lowestAgl + GoAroundGainFt) LeaveApproach();
        }

        if (!act || (s.Now - _lastMove).TotalSeconds < DwellSeconds) return null;
        int? move = _approach ? Extend(s, flaps) : Retract(s, flaps);
        if (move == null) return null;
        _lastMove = s.Now;
        if (move == Up) _retractionArmed = false; else _lastExtended = move.Value;
        return move;
    }

    private int? Extend(Sample s, int flaps)
    {
        int next = flaps + 1;
        if (next > Landing || next <= _lastExtended || s.VerticalSpeedFpm > 200) return null;
        double below = next == Takeoff ? TakeoffFlapsBelowAglFt : LandingFlapsBelowAglFt;
        double limit = next == Takeoff ? _speeds.VfeTakeoff : _speeds.VfeLanding;
        return s.Agl < below && s.Ias <= limit - LimitMarginKts ? next : null;
    }

    private int? Retract(Sample s, int flaps)
        => _retractionArmed && flaps == Takeoff && s.VerticalSpeedFpm >= -100 && s.Agl > RetractAboveAglFt
           && s.Ias >= _speeds.VyFlapsTakeoff ? Up : null;
}
