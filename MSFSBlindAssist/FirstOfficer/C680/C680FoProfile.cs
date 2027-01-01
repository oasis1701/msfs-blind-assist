using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Aircraft.Citation680;
using MSFSBlindAssist.FirstOfficer.Models;
using MSFSBlindAssist.Settings;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.FirstOfficer.C680;

/// <summary>
/// The Skyward Citation Sovereign+ First Officer profile. The executor writes through the live
/// <see cref="SkywardC680Definition"/>, so the definition is passed in by
/// <c>Forms.FirstOfficer.FirstOfficerWindows.Create</c>, as the DA40 and FlyByWire profiles take theirs.
///
/// The evaluator is created ONCE and is also the executor's reading of the aircraft (an engine start's N2, the
/// APU's RPM): the window calls CreateEvaluator before CreateExecutor, and two evaluators would leave the
/// executor reading one nothing feeds. The read-back checklists are BA's own state checklists (<see cref="C680FoReadbacks"/>).
/// </summary>
public sealed class C680FoProfile : IFoProfile<C680FoActionExecutor, C680FoStateEvaluator>
{
    private readonly SkywardC680Definition _def;
    private readonly ScreenReaderAnnouncer _announcer;
    private readonly Func<bool> _manageYawDamper;
    private C680FoStateEvaluator? _state;

    public C680FoProfile(SkywardC680Definition def, ScreenReaderAnnouncer announcer)
        : this(def, announcer, () => SettingsManager.Current.FOManageYawDamperEnabled) { }

    /// <summary>Test seam: where the "Manage yaw damper" setting comes from.</summary>
    internal C680FoProfile(SkywardC680Definition def, ScreenReaderAnnouncer announcer, Func<bool> manageYawDamper)
    {
        _def = def;
        _announcer = announcer;
        _manageYawDamper = manageYawDamper;
    }

    public string Title => "First Officer — Skyward Citation Sovereign+";

    public C680FoStateEvaluator CreateEvaluator()
    {
        if (_state != null) return _state;
        _state = new C680FoStateEvaluator();
        _state.Attach(_def);
        return _state;
    }

    public C680FoActionExecutor CreateExecutor()
    {
        var exec = new C680FoActionExecutor();
        exec.SetState(CreateEvaluator());
        return exec;
    }

    public void BindDataManager(C680FoStateEvaluator state, SimConnectManager sc) => state.SetSimConnect(sc);

    public void SetExecutorSimConnect(C680FoActionExecutor exec, SimConnectManager? sc)
    {
        exec.SetDefinition(_def);
        exec.SetAnnouncer(_announcer);
        exec.SetSimConnect(sc);
    }

    public List<FlowDefinition<C680FoStateEvaluator>> BuildFlows() => C680FoFlowDefinitions.Build(_manageYawDamper);

    public List<ChecklistGroup<C680FoActionExecutor, C680FoStateEvaluator>> BuildChecklists()
        => C680FoChecklistDefinitions.Build(_manageYawDamper);

    public IFoAutoManager CreateAutoManager(C680FoActionExecutor exec, C680FoStateEvaluator state,
        ScreenReaderAnnouncer a, UserSettings s)
        => new C680FoAutoManager(exec, state, a, _manageYawDamper) { AutoFlapsEnabled = s.FOAutoFlapsEnabled };

    public IFoPhaseMonitor CreatePhaseMonitor(C680FoActionExecutor exec, C680FoStateEvaluator state,
        ScreenReaderAnnouncer a)
        => new C680FoFlightPhaseMonitor(exec, a);
}
