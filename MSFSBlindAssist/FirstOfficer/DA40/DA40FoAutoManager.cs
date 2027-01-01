using MSFSBlindAssist.Accessibility;
using E = MSFSBlindAssist.FirstOfficer.DA40.DA40FoStateEvaluator;

namespace MSFSBlindAssist.FirstOfficer.DA40;

/// <summary>
/// The DA40 First Officer's automation layer, both parts off until the pilot asks for them: the flaps with
/// "Auto-manage flaps" on (<see cref="DA40FlapSchedule"/>, FOD-8) and the NG's fuel transfer with its own setting
/// (<see cref="DA40FuelTransfer"/>, FOD-9). The gear is fixed, and the autopilot engagement is the universal
/// <see cref="MSFSBlindAssist.Automation.UniversalAutomationService"/>'s job, floored at the GFC 700's own limit
/// (CowsDA40Definition.MinimumAutopilotEngageAltitudeAgl, FO-17).
/// </summary>
public sealed class DA40FoAutoManager : IFoAutoManager
{
    internal const string FlapsKey = "DA40_FLAPS_POSITION", TransferKey = "DA40_FUEL_TRANSFER";
    internal const string MainKey = "DA40_FUEL_MAIN_ACTUAL", AuxKey = "DA40_FUEL_AUX_ACTUAL";

    private readonly DA40FoActionExecutor _executor;
    private readonly DA40FoStateEvaluator _state;
    private readonly ScreenReaderAnnouncer _announcer;
    private readonly Func<bool> _manageFuelTransfer;
    private readonly DA40FlapSchedule _flaps;
    private readonly DA40FuelTransfer _transfer = new();
    private bool _autoFlaps;

    public DA40FoAutoManager(DA40FoActionExecutor executor, DA40FoStateEvaluator state, ScreenReaderAnnouncer announcer,
        Func<bool> manageFuelTransfer)
    {
        _executor = executor;
        _state = state;
        _announcer = announcer;
        _manageFuelTransfer = manageFuelTransfer;
        _flaps = new DA40FlapSchedule(state.Variant);
    }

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
        _flaps.Reset();
        _transfer.Reset();
    }

    public void Update(double altitudeMsl, double verticalSpeedFpm, double altitudeAgl, double airspeedKts, bool onGround)
    {
        if (!_executor.IsAvailable) return;

        // The schedule keeps tracking with the setting off, so switching it on mid-flight starts clean.
        if (_flaps.Feed(new DA40FlapSchedule.Sample(DateTime.UtcNow, onGround, altitudeMsl, altitudeAgl, verticalSpeedFpm,
                airspeedKts, _state.GetValue(FlapsKey)), _autoFlaps) is { } position)
        {
            _ = _executor.Set(FlapsKey, position);
            _announcer.Announce(FlapWords(position));
        }

        if (!_state.IsNg) return;
        switch (_transfer.Feed(new DA40FuelTransfer.Sample(onGround, altitudeAgl, _state.IsOn(E.EngineRunningField),
                    _state.GetValue(MainKey), _state.GetValue(AuxKey), _state.GetValue(TransferKey)), _manageFuelTransfer()))
        {
            case DA40FuelTransfer.Act.On:
                _ = _executor.Set(TransferKey, 1);
                _announcer.Announce(DA40FuelTransfer.OnWords(_state.GetValue(MainKey), _state.GetValue(AuxKey)));
                break;
            case DA40FuelTransfer.Act.Off:
                _ = _executor.Set(TransferKey, 0);
                _announcer.Announce(DA40FuelTransfer.OffWords(_state.GetValue(MainKey), _state.GetValue(AuxKey)));
                break;
            case DA40FuelTransfer.Act.Failed:
                _announcer.Announce(DA40FuelTransfer.FailedWords);
                break;
        }
    }

    internal static string FlapWords(int position) => position switch
    {
        DA40FlapSchedule.Up => "Speed checked. Flaps up.",
        DA40FlapSchedule.Takeoff => "Speed checked. Flaps T/O.",
        _ => "Speed checked. Flaps LDG.",
    };
}
