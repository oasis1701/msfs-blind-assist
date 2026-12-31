namespace MSFSBlindAssist.Aircraft.G1000.Window;

public enum G1000Do
{
    /// <summary>Speak <see cref="G1000Action.Text"/> and touch nothing.</summary>
    Say,
    /// <summary><c>A.winAct(id, Verb, Text)</c> on the line.</summary>
    Act,
    Pick, TypeWaypoint, OpenThenType, SetRadio, SwapRadio, MoveTuningBox, SetBaro, SetXpdr, Accept, Back, ClearScratchpad
}

/// <summary>What a key does. <paramref name="KeepsText"/>: the scratchpad's text was not for this line and stays.</summary>
public sealed record G1000Action(G1000Do Do, string Verb = "", string Text = "", bool KeepsText = false);

/// <summary>
/// What Enter, Delete, Plus, Minus and Backspace do to a line of the G1000 window, by its kind and by
/// whether the scratchpad holds anything: the design's tables, with no display and no speech in them.
/// </summary>
public static class G1000Keys
{
    public const string TypeFirst = "Type the entry first";
    public const string NothingToPress = "Nothing to press on this line";
    public const string Unavailable = "Unavailable";
    public const string CannotClear = "Cannot be cleared";
    public const string NothingToGoBackFrom = "Nothing to go back from";
    public const string UsePlusAndMinus = "Use plus and minus";
    public const string TunedOnPfd = "The radios are tuned on the PFD";
    public const string NothingToHighlight = "Nothing to highlight on this line";

    private static G1000Action Say(string text, bool keeps = true) => new(G1000Do.Say, "", text, keeps);
    private static G1000Action Act(string verb, string text = "", bool keeps = false) => new(G1000Do.Act, verb, text, keeps);

    public static G1000Action Enter(G1000Line line, string typed, string side)
    {
        if (line.Dim) return Say(Unavailable);
        typed = typed.Trim();
        bool empty = typed.Length == 0;

        switch (line.Kind)
        {
            case G1000Kind.Text:
                return Say(line.State == "radio" ? TunedOnPfd : NothingToPress);
            case G1000Kind.Accept:
                return new G1000Action(G1000Do.Accept, KeepsText: true);
            case G1000Kind.Combo:
                return empty ? Act("open") : new G1000Action(G1000Do.Pick, "", typed);
            case G1000Kind.Spin:
                return Say(UsePlusAndMinus);
            case G1000Kind.Item:
                return Act(line.State == "pick" ? "ent" : "focus", keeps: true);
            case G1000Kind.Leg when empty:
                return Act(line.State == "runway" ? "open" : "ent");
            case G1000Kind.Leg when typed[0] == '/':
                if (!G1000Entry.TryAltitude(typed, out string feet)) return Say("Type the altitude in feet after the slash, for example /5000");
                return feet.Length > 0 ? Act("altitude", feet) : Act("altclr");
            case G1000Kind.Edit or G1000Kind.Blank or G1000Kind.Number or G1000Kind.Digits or G1000Kind.Baro or G1000Kind.Xpdr when empty:
                return Say(TypeFirst, keeps: false);
            case G1000Kind.Edit:
                return Waypoint(G1000Do.TypeWaypoint, typed);
            case G1000Kind.Leg or G1000Kind.Blank:
                return Waypoint(G1000Do.OpenThenType, typed);
            case G1000Kind.Number:
                return Act("number", typed);
            case G1000Kind.Digits:
                return Act("digits", typed.Replace(',', '.'));
            case G1000Kind.Baro:
                return new G1000Action(G1000Do.SetBaro, "", typed);
            case G1000Kind.Xpdr:
                return new G1000Action(G1000Do.SetXpdr, "", typed);
            case G1000Kind.RadioActive or G1000Kind.RadioStandby when side != "PFD":
                return Say(TunedOnPfd);
            case G1000Kind.RadioActive:
                return new G1000Action(G1000Do.SwapRadio, KeepsText: true);
            case G1000Kind.RadioStandby:
                return empty ? new G1000Action(G1000Do.MoveTuningBox, KeepsText: true) : new G1000Action(G1000Do.SetRadio, "", typed);
            default:   // Button, Menu, Check
                return Act("ent", keeps: true);
        }
    }

    private static G1000Action Waypoint(G1000Do how, string typed)
    {
        if (typed[0] == '/') return Say("An altitude goes on a waypoint line");
        int letters = typed.Count(char.IsAsciiLetterOrDigit);
        if (letters == 0) return Say("Letters and digits only");
        return letters > 6 ? Say("Six characters at most") : new G1000Action(how, "", G1000Entry.Ident(typed));
    }

    public static G1000Action Delete(G1000Line line) =>
        line.Dim ? Say(Unavailable)
        : line.Kind == G1000Kind.Leg || line is { Kind: G1000Kind.Text, State: "heading", Id: > 0 } ? Act("clr", keeps: true)
        : line.Kind == G1000Kind.Edit ? Act("empty", keeps: true)
        : Say(CannotClear);

    public static G1000Action Step(G1000Line line, bool up) =>
        line.Dim ? Say(Unavailable)
        : line.Kind == G1000Kind.Spin ? Act(up ? "inc" : "dec", keeps: true)
        : Say("Plus and minus do nothing on this line");

    /// <summary>Whether Space highlights the line with the G1000's own cursor: a waypoint of the flight plan or one of its headings.</summary>
    public static bool Selects(G1000Line line) => line is { Kind: G1000Kind.Leg or G1000Kind.Text, Id: > 0, Dim: false };

    /// <summary>It never sends CLR to a page, because CLR on a flight plan leg removes it.</summary>
    public static G1000Action Backspace(G1000Screen screen, string typed) =>
        typed.Length > 0 ? new G1000Action(G1000Do.ClearScratchpad)
        : screen.Over ? new G1000Action(G1000Do.Back, KeepsText: true)
        : Say(NothingToGoBackFrom);
}
