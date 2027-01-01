namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>One of the A350's six display units (the aircraft numbers them 1 to 6), in the order across the panel.</summary>
public enum A350Unit { OuterLeft, InnerLeft, CenterUpper, CenterLower, InnerRight, OuterRight }

/// <summary>A unit's state. Unknown for a number not measured.</summary>
public enum A350UnitState { Unknown, Off, Starting, On, Failed }

/// <summary>Which half of a unit's canvas a display is on.</summary>
public enum A350Half { Left, Right }

/// <summary>What a pilot calls a screen. The display type names it wherever it is shown.</summary>
public enum A350Screen
{
    CaptainPfd, CaptainNd, FirstOfficerPfd, FirstOfficerNd, EngineWarning, SystemDisplay,
    CaptainMfd, FirstOfficerMfd, CaptainOis, FirstOfficerOis,
    CaptainOuterMfd, FirstOfficerOuterMfd   // display types 10 and 11
}

/// <summary>A display on a unit, in its own coordinates (<see cref="Capture"/>), with where it was found.</summary>
public sealed record A350ShownDisplay(A350Screen Screen, A350Unit Unit, A350Half Half, A350DrawCapture Capture,
                                      float OriginX, float OriginY, float Scale);

/// <summary>The measured tables of the 2.0.0 display units. A number they do not know maps to nothing: never a guess.</summary>
public static class A350UnitTables
{
    public static A350Unit? UnitOf(int duType) => duType switch
    {
        1 => A350Unit.OuterLeft,
        2 => A350Unit.InnerLeft,
        3 => A350Unit.CenterUpper,
        4 => A350Unit.CenterLower,
        5 => A350Unit.InnerRight,
        6 => A350Unit.OuterRight,
        _ => null,
    };

    public static A350UnitState StateOf(int duState) => duState switch
    {
        0 => A350UnitState.Off,
        1 => A350UnitState.Starting,
        2 => A350UnitState.On,
        3 => A350UnitState.Failed,
        _ => A350UnitState.Unknown,
    };

    /// <summary>The screen a display type names, when the display's class is the one that type has. Type 9 (BLANK) is no
    /// screen; the OIS screens are never a unit's display.</summary>
    public static A350Screen? ScreenOf(int displayType, string displayClass)
    {
        var (screen, cls) = displayType switch
        {
            1 => (A350Screen.CaptainPfd, "PFD"),
            2 => (A350Screen.FirstOfficerPfd, "PFD"),
            3 => (A350Screen.CaptainNd, "ND"),
            4 => (A350Screen.FirstOfficerNd, "ND"),
            5 => (A350Screen.EngineWarning, "EWD"),
            6 => (A350Screen.SystemDisplay, "SD"),
            7 => (A350Screen.CaptainMfd, "FMGS"),
            8 => (A350Screen.FirstOfficerMfd, "FMGS"),
            10 => (A350Screen.CaptainOuterMfd, "FMGS"),
            11 => (A350Screen.FirstOfficerOuterMfd, "FMGS"),
            _ => (default(A350Screen), (string?)null),
        };
        return cls != null && cls == displayClass ? screen : null;
    }

    /// <summary>The classes a display object has: the ones <see cref="ScreenOf"/> pairs with a type.</summary>
    public static readonly string[] DisplayClasses = { "PFD", "ND", "EWD", "SD", "FMGS" };

    /// <summary>The screen a display type names, with no object to check the class of (the units' facts alone); null for BLANK and
    /// for a number the tables do not know.</summary>
    public static A350Screen? ScreenOfType(int displayType) =>
        DisplayClasses.Select(c => ScreenOf(displayType, c)).FirstOrDefault(s => s != null);

    public static A350Unit HomeOf(A350Screen screen) => screen switch
    {
        A350Screen.CaptainPfd or A350Screen.CaptainNd => A350Unit.InnerLeft,
        A350Screen.FirstOfficerPfd or A350Screen.FirstOfficerNd => A350Unit.InnerRight,
        A350Screen.EngineWarning or A350Screen.SystemDisplay => A350Unit.CenterUpper,
        A350Screen.CaptainMfd or A350Screen.FirstOfficerMfd => A350Unit.CenterLower,
        A350Screen.CaptainOis or A350Screen.CaptainOuterMfd => A350Unit.OuterLeft,
        A350Screen.FirstOfficerOis or A350Screen.FirstOfficerOuterMfd => A350Unit.OuterRight,
        _ => throw new ArgumentOutOfRangeException(nameof(screen), screen, null),
    };

    public static string Name(A350Unit unit) => unit switch
    {
        A350Unit.OuterLeft => "captain's outer",
        A350Unit.InnerLeft => "captain's inner",
        A350Unit.CenterUpper => "center upper",
        A350Unit.CenterLower => "center lower",
        A350Unit.InnerRight => "first officer's inner",
        A350Unit.OuterRight => "first officer's outer",
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, null),
    };

    /// <summary>"On the center lower screen." when the screen is not on its home unit, null at home.</summary>
    public static string? Elsewhere(A350Screen screen, A350Unit shownOn) =>
        HomeOf(screen) == shownOn ? null : "On the " + Name(shownOn) + " screen.";
}
