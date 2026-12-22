using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.FirstOfficer.Models;
using MSFSBlindAssist.Settings;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.FirstOfficer.SynapticA220;

/// <summary>
/// Synaptic A220-300 First Officer profile. Its read-back checklists are the aircraft's OWN
/// electronic normal checklists (the stock checklists.json pack, the same content the live ECL
/// window on Ctrl+Shift+C and the generated A220_Checklist.txt show), so the First Officer
/// window (Shift+C) and the live ECL never disagree about what a list says; the action groups
/// and flows follow the Synaptic solo-pilot guide's flow order. The live ECL window keeps working
/// beside it, unchanged. Writes go through <see cref="SynapticA220Definition.HandleUIVariableSet"/>
/// (the panels' path), so the definition instance is handed in by the caller
/// (<c>Forms.FirstOfficer.FirstOfficerWindows.Create</c>).
/// </summary>
public sealed class A220FoProfile : IFoProfile<A220ActionExecutor, A220StateEvaluator>
{
    private readonly SynapticA220Definition _def;
    private readonly ScreenReaderAnnouncer _announcer;
    private A220StateEvaluator? _state;

    public A220FoProfile(SynapticA220Definition def, ScreenReaderAnnouncer announcer)
    {
        _def = def;
        _announcer = announcer;
    }

    public string Title => "First Officer — Synaptic A220-300";

    public A220ActionExecutor CreateExecutor() => new();
    public A220StateEvaluator CreateEvaluator() => _state = new A220StateEvaluator();

    public void BindDataManager(A220StateEvaluator state, SimConnectManager sc) => state.SetSimConnect(sc);

    public void SetExecutorSimConnect(A220ActionExecutor exec, SimConnectManager? sc)
    {
        exec.SetDefinition(_def);
        exec.SetAnnouncer(_announcer);
        exec.SetSimConnect(sc);
        var state = _state;
        if (state != null) exec.SetStateReader(state.GetValue);
    }

    public List<FlowDefinition<A220StateEvaluator>> BuildFlows() => A220FlowDefinitions.Build();

    public List<ChecklistGroup<A220ActionExecutor, A220StateEvaluator>> BuildChecklists() => A220ChecklistDefinitions.Build();

    public IFoAutoManager CreateAutoManager(A220ActionExecutor exec, A220StateEvaluator state,
        ScreenReaderAnnouncer a, UserSettings s) => new A220FOAutoManager { AutoFlapsEnabled = s.FOAutoFlapsEnabled };

    public IFoPhaseMonitor CreatePhaseMonitor(A220ActionExecutor exec, A220StateEvaluator state, ScreenReaderAnnouncer a)
        => new A220FlightPhaseMonitor(exec, a);
}
