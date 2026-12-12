using MSFSBlindAssist.Services;
using MSFSBlindAssist.Settings;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Forms.Global6000;

/// <summary>
/// Per-variable background-announcement manager for the iniBuilds Global 6000 (Ctrl+M). Rows come
/// from <see cref="MonitorRowBuilder"/>: every panel switch and the autopilot state. Unticked keys go
/// to <see cref="UserSettings.Global6000DisabledMonitorVariables"/>, which reaches the Global's own
/// announcements through MainForm's Suppressed wrap (DefAnnounceMuteSets), where a muted switch is
/// neither spoken nor counted in a burst summary. All behaviour lives in <see cref="MonitorManagerFormBase"/>.
/// </summary>
public sealed class Global6000MonitorManagerForm : MonitorManagerFormBase
{
    public Global6000MonitorManagerForm(Dictionary<string, SimVarDefinition> variables)
        : base("Global 6000 Monitor Manager", MonitorRowBuilder.Build(variables)) { }

    protected override ICollection<string> DisabledVariables
        => SettingsManager.Current.Global6000DisabledMonitorVariables;
}
