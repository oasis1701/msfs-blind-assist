using System.Globalization;
using System.Text.RegularExpressions;
namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>The SD page shown, as the ECAM Control Panel's status display reads it (pure; the A380's
/// "System Display Page" box): the page's name, its values named with their colours (A350SdPage), then the
/// permanent data line.
/// The rows come from the CTR draw the E/WD monitor keeps, whose left part is the center upper unit's left display (class EWD) in its
/// own coordinates: the system page and the permanent data are that display's (plan v2-05). A capture of that display alone reads the
/// same.</summary>
public static class A350SdText
{
    public static string PageName(double page) => A350Levers.SdPageWord(page) ?? string.Create(CultureInfo.InvariantCulture, $"Page {page:0}");

    private static readonly Regex Spaces = new(@"\s{2,}", RegexOptions.Compiled);

    /// <summary>A text as drawn on a 2.0.0 system page, as read: a "{" is the label's line break and reads as a space ("BAT{EMER{1" is
    /// "BAT EMER 1"), runs of spaces are one, and the ends are trimmed.</summary>
    public static string Clean(string drawn) => Spaces.Replace(drawn.Replace('{', ' '), " ").Trim();

    /// <summary>The page number a draw with an unknown title is read as: no page has a table under it.</summary>
    public const int UnreadablePage = -1;

    /// <summary>The page drawn under the SD page number and its title: the STATUS key with nothing for STATUS shows another page
    /// under its number, said as "Status page, showing the Cruise page" and read as that page.
    /// A draw whose title names no page MSFSBA reads (<see cref="A350SdPage.UnknownTitle"/>) is named by its title as
    /// drawn and read as no page (<see cref="UnreadablePage"/>), so its reader refuses it in words whatever the variable says.</summary>
    public static (string Title, int Page) Shown(IReadOnlyList<IReadOnlyList<DrawnCell>> rows, double page)
    {
        var title = PageName(page) + " page";
        int shown = (int)Math.Round(page);
        if (A350SdPage.UnknownTitle(rows) is string drawn)
            return (shown == 14 ? $"{title}, showing the {drawn} page" : $"{drawn} page", UnreadablePage);
        if (shown == 14 && A350SdPage.StatusShowing(rows) is int other)
            return ($"{title}, showing the {PageName(other)} page", other);
        return (title, shown);
    }

    /// <summary>The page to read a draw of the SD by (plan 26's re-review): the page the draw itself shows (<see cref="A350SdPage.PageOf"/>),
    /// since the A350's page variable reaches MSFSBA a moment after the draw shows a new page; the variable where the draw names none.
    /// While the variable says STATUS it stands (<paramref name="statusStands"/>): STATUS with nothing to say draws another page
    /// (<see cref="Shown"/> names it so); not just after a key that may leave STATUS (re-review M1), when the draw is read as itself.
    /// Null with neither.</summary>
    public static double? PageToRead(IReadOnlyList<IReadOnlyList<DrawnCell>> rows, double? variable, bool statusStands = true) =>
        PageToRead(A350SdPage.PageOf(rows), variable, statusStands);

    /// <summary><see cref="PageToRead(IReadOnlyList{IReadOnlyList{DrawnCell}}, double?, bool)"/> with the page the draw shows found
    /// already (<paramref name="drawn"/>, <see cref="A350SdPage.PageOf"/>'s).</summary>
    public static double? PageToRead(int? drawn, double? variable, bool statusStands = true) =>
        variable is 14 && statusStands ? 14 : drawn ?? variable;

    /// <summary>The SD text. <paramref name="hold"/> is the reader's own (<see cref="A350SymbolHold"/>: the SD window and the status display
    /// each pass theirs); without one, a symbol caught turning reads nothing.</summary>
    public static string Build(A350DrawCapture? capture, double page, A350SymbolHold? hold = null) => Build(capture, page, hold, null);

    /// <summary>The SD text, or <paramref name="instead"/> under the page's name when it is given: the words the engine and warning display's
    /// reading says in place of its lines while it is starting or shown on no screen (IniBuildsA350Definition.NoDisplayWords: the paired draw
    /// leaves that display out, which would read as "no power", review 2, Important 2), or the display reader's refusal while there is no
    /// draw (final review I1). With neither and no draw: not available yet.</summary>
    /// <param name="packs"><see cref="A350CondPacks.Colour"/> of each pack, COND's colours put right; none, they stay as drawn.</param>
    /// <param name="value">A variable as the sim streams it, for <see cref="A350WheelGears"/>; none, the gears stay as drawn.</param>
    public static string Build(A350DrawCapture? capture, double page, A350SymbolHold? hold, string? instead, Func<int, string?>? packs = null,
        Func<string, double?>? value = null)
    {
        if (instead is null && capture != null) return Build(capture, A350Ewd.Read(capture), page, hold, packs, value);
        hold?.Read(null, null);
        return PageName(page) + " page\r\n" + (instead ?? A350DisplayStatus.NotAvailableYet);
    }

    /// <summary>The text from a draw already read (<paramref name="view"/> is <paramref name="capture"/>'s). The page and the permanent
    /// data are the engine and warning display's: with that display dark the SD is off, said in the one dark sentence
    /// (<see cref="IniBuildsA350Definition.DarkScreen"/>, fix wave item 10) under the page's name.</summary>
    public static string Build(A350DrawCapture capture, A350EwdView view, double page, A350SymbolHold? hold = null, Func<int, string?>? packs = null,
        Func<string, double?>? value = null)
    {
        var head = PageName(page) + " page";
        if (!view.Powered || view.EngineDark)
        {
            hold?.Read(null, null);
            return head + "\r\n" + IniBuildsA350Definition.DarkScreen;
        }
        var (title, shown) = Shown(view.SystemDisplay, page);
        var o = new List<string> { title };
        var own = OwnOf(capture);
        var symbols = Symbols(own, shown, hold);
        if (value != null) symbols = A350WheelGears.Righted(symbols, value);   // only WHEEL draws gears
        // A text a symbol's line says (an actuator's letter, a computer's number: rule A350-38) is said there only, not again as drawn.
        var rows = shown == A350CondPacks.Page && packs != null ? A350CondPacks.Coloured(view.SystemDisplay, packs) : view.SystemDisplay;
        var lines = A350SdPage.Read(rows, shown, symbols.SelectMany(s => s.Covers).ToList());
        // DOOR: each door's line with its slide, before the page's other lines (plan v2-05 Task 8); VIDEO: its picture after its texts.
        if (shown == A350SdPage.DoorPage) o.AddRange(A350SdPage.WithDoors(lines, symbols));
        else
        {
            o.AddRange(lines);
            o.AddRange(symbols.Select(A350SdSymbols.Speak));
        }
        if (shown == A350SdPage.VideoPage && A350SdPage.DrawsPicture(own)) o.Add(A350SdPage.Picture);
        if (view.PageMenu != null) o.Add(view.PageMenu);   // drawn over the permanent data for a few seconds after ALL
        o.Add("Permanent data:");
        o.AddRange(A350SdPage.ReadPermanentData(view.PermanentData));
        return string.Join("\r\n", o);
    }

    /// <summary>The system page's own capture: the left display's (class EWD) of the unit's or the paired readings' draw; null from a draw
    /// that names no such display.</summary>
    private static A350DrawCapture? OwnOf(A350DrawCapture capture) =>
        A350UnitSplit.Split(capture).Where(p => p.Display.Class == A350Ewd.EngineWarningClass).Select(p => p.Own).FirstOrDefault();

    /// <summary>The page's symbols, read from the system page's own capture (<see cref="OwnOf"/>); none without one.</summary>
    private static IReadOnlyList<A350Symbol> Symbols(A350DrawCapture? capture, int shown, A350SymbolHold? hold)
    {
        var page = A350SdPage.TitleOfPage(shown);
        var own = page == null ? null : capture;
        if (hold != null) return hold.Read(page, own);
        return page == null ? Array.Empty<A350Symbol>() : A350SdSymbols.Read(page, own, null);
    }
}
