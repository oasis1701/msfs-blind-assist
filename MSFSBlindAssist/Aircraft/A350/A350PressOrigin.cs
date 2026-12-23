namespace MSFSBlindAssist.Aircraft.A350;

/// <summary>Where a press of a panel row came from: the main window's panel (which calls the write path directly), a window, a
/// hotkey or the First Officer (through <c>IniBuildsA350Definition.PressRow</c> or its own write). The panel's own words about
/// the press use the row's label in the panel (<see cref="SimConnect.SimVarDefinition.LabelInPanel"/>); every other origin says
/// its full name, as no panel names its side there.</summary>
internal enum A350PressOrigin
{
    Panel,
    Window,
    Hotkey,
    FirstOfficer,
}
