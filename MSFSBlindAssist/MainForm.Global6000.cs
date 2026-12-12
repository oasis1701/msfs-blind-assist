using MSFSBlindAssist.Aircraft;

namespace MSFSBlindAssist;

/// <summary>
/// iniBuilds Global 6000 windows and menu entry.
/// </summary>
public partial class MainForm
{
    /// <summary>
    /// The Global's monitor manager (Ctrl+M): mute individual auto-announced variables. Rebuilt from
    /// the live definition each time it is created. Guarded on the aircraft, as the MD-11's is, so a
    /// queued call that runs after a switch never lists another aircraft's variables under this list.
    /// </summary>
    public void ShowGlobal6000MonitorManagerDialog()
    {
        if (currentAircraft is not IniBuildsGlobal6000Definition global) return;
        hotkeyManager.ExitOutputHotkeyMode();
        if (global6000MonitorManagerForm == null || global6000MonitorManagerForm.IsDisposed)
            global6000MonitorManagerForm = new Forms.Global6000.Global6000MonitorManagerForm(global.GetVariables());
        global6000MonitorManagerForm.ShowForm();
    }

    private void IniBuildsGlobal6000MenuItem_Click(object? sender, EventArgs e)
    {
        SwitchAircraft(new IniBuildsGlobal6000Definition());
    }
}
