namespace MSFSBlindAssist.FirstOfficer.C680;

/// <summary>
/// What the C680 First Officer does with the altimeters at the transition descent, with "auto altimeters" on. It takes
/// all three out of standard only when its own climb put them there, as the PMDG 777's does (<see cref="Pmdg777TransitionStd"/>),
/// the one other First Officer that sets standard itself on the climb (user, 2026-12-12: "do what you want"). Out of
/// standard each altimeter shows the pressure it held before; the local pressure stays the Captain's to set. A standard
/// the pilot set is left alone, with the reminder. Pure logic, for the tests.
/// </summary>
public sealed class C680TransitionStd
{
    public const string BackToQnhText = "Transition level. Altimeters set to local QNH. Set local pressure now.";

    /// <summary>True from this First Officer's own climb to standard until the next transition-level crossing or
    /// <see cref="Reset"/>.</summary>
    public bool SetStandard { get; private set; }

    /// <summary>The climb's standard was written.</summary>
    public void OnClimbSetStandard() => SetStandard = true;

    /// <summary>Descending through the transition level: true to take all three out of standard, with the words to
    /// speak. The climb's standard is forgotten either way, so a later crossing never acts on the pilot's setting.</summary>
    public (bool TakeOutOfStandard, string Speech) OnDescent()
    {
        bool takeBack = SetStandard;
        SetStandard = false;
        return takeBack ? (true, BackToQnhText) : (false, TransitionAltimeters.LevelReminder);
    }

    /// <summary>A new flight, or the monitor reset.</summary>
    public void Reset() => SetStandard = false;
}
