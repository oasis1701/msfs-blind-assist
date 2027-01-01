using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>
/// A click on a display at a point of its own coordinates, sent to the view of the display unit that shows it (plan v2-03 Task 5):
/// the display's reading says which unit and half show it, and at what origin
/// and scale; the six unit views are found by guid order and the cross-check, never by VCockpit number ([A350-8],
/// <see cref="A350UnitViews"/>); the view's point is the own point times the scale plus the origin (<see cref="A350UnitClick.ToView"/>),
/// never a constant per side. Nothing is clicked on a display that is dark, shown on no screen, or whose unit is not on, and each
/// refusal is in words a window says. The MFD's and the mailbox's input share it.
/// </summary>
internal sealed class A350DisplayClicker
{
    /// <summary>Said when the six views could not be found or did not take the click: nothing was clicked.</summary>
    public const string UnreachableSaid = "The A350's screens could not be reached for a click.";

    private readonly string _name;
    private readonly Func<A350Screen, Task<A350ScreenReading?>> _read;
    private readonly Func<A350UnitView, float, float, Task<string>> _click;
    private readonly Func<CancellationToken, Task<IReadOnlyDictionary<A350Unit, A350UnitView>?>> _views;
    private IReadOnlyDictionary<A350Unit, A350UnitView>? _known;
    private volatile bool _unreachableLogged;   // logged once, until a click lands again

    /// <param name="name">What the pilot calls the display, in a refusal ("MFD", "mailbox").</param>
    /// <param name="read">A fresh reading of a screen; null when none could be made.</param>
    /// <param name="click">Clicks a point of a unit view: "ok", "moved" (the view's guid changed, nothing clicked), anything else
    /// when it could not be sent.</param>
    /// <param name="views">The six unit views, or null (not six, or the cross-check failed).</param>
    public A350DisplayClicker(string name, Func<A350Screen, Task<A350ScreenReading?>> read, Func<A350UnitView, float, float, Task<string>> click,
        Func<CancellationToken, Task<IReadOnlyDictionary<A350Unit, A350UnitView>?>> views)
    {
        _name = name;
        _read = read;
        _click = click;
        _views = views;
    }

    public string DarkSaid => $"The {_name} is dark.";

    public string NotShownSaid => $"The {_name} is not shown on any screen.";

    public string MovedSaid => $"The {_name} moved to another screen: nothing was pressed. Try again.";

    public Task<A350ScreenReading?> ReadAsync(A350Screen screen) => ReadForPressAsync(_read, screen);

    /// <summary>The reading a press goes by. One that could not be made is made once more: the aircraft is caught between two frames now
    /// and then (three of its six units, once in six hours, live 2026-12-25), and the pilot's key was refused for it.</summary>
    internal static async Task<A350ScreenReading?> ReadForPressAsync(Func<A350Screen, Task<A350ScreenReading?>> read, A350Screen screen) =>
        await read(screen).ConfigureAwait(false) is var reading && reading is not { Failed: true } ? reading : await read(screen).ConfigureAwait(false);

    /// <summary>Why a display read so takes no click, with the words said; null when it can be clicked. A reading that could not be
    /// made says the reading's own words, as does a unit still starting that shows words of its own.</summary>
    public (MfdAction Action, string Said)? Refusal(A350ScreenReading? reading)
    {
        if (reading == null || reading.Failed) return (MfdAction.NotShown, A350ScreenReading.Unreadable);
        if (reading.Dark) return (MfdAction.Dark, DarkSaid);
        if (reading.Shown == null || reading.State != A350UnitState.On)
            return (MfdAction.NotShown, reading.Said is { } said && said != A350ScreenReading.NotShown ? said : NotShownSaid);
        return null;
    }

    /// <summary>Clicks an own point of the display <paramref name="planned"/> read. A fresh reading is made first: on the unit and half
    /// planned, the click goes there; elsewhere, one more reading is made, and the click goes where the two agree, or nowhere (the
    /// display is moving). A view whose guid changed is found again, once.</summary>
    public Task<(MfdAction Action, string? Said)> ClickAsync(A350ScreenReading planned, float x, float y, CancellationToken ct) =>
        ClickAsync(planned, _ => (x, y), ct);

    /// <summary>The same, the point found in the very reading the click goes by: null from <paramref name="place"/> (the display no
    /// longer shows what was to be pressed) clicks nothing, <see cref="MfdAction.Changed"/>.</summary>
    public async Task<(MfdAction Action, string? Said)> ClickAsync(A350ScreenReading planned, Func<A350ScreenReading, (float X, float Y)?> place,
        CancellationToken ct)
    {
        var fresh = await ReadAsync(planned.Screen).ConfigureAwait(false);
        if (Refusal(fresh) is { } no) return no;
        if (!SamePlace(planned.Shown!, fresh!.Shown!))
        {
            var again = await ReadAsync(planned.Screen).ConfigureAwait(false);
            if (Refusal(again) is { } notAgain) return notAgain;
            if (!SamePlace(fresh.Shown!, again!.Shown!))
            {
                Log.Info("A350Display", $"{_name} input: the display moved between two reads: nothing clicked");
                return (MfdAction.NotShown, MovedSaid);
            }
            fresh = again;
        }

        var shown = fresh.Shown!;
        if (place(fresh) is not var (x, y)) return (MfdAction.Changed, null);
        for (int attempt = 0; attempt < 2; attempt++)
        {
            _known ??= await _views(ct).ConfigureAwait(false);
            if (_known == null || !_known.TryGetValue(shown.Unit, out var view))
            {
                _known = null;
                NoteUnreachable("the six unit views could not be found");
                return (MfdAction.Unreachable, UnreachableSaid);
            }
            var (vx, vy) = A350UnitClick.ToView(shown, view, x, y);
            if (await _click(view, vx, vy).ConfigureAwait(false) == "ok")
            {
                _unreachableLogged = false;
                return (MfdAction.Done, null);
            }
            _known = null;   // a view was rebuilt (a new guid) or did not answer: found again, once
        }
        NoteUnreachable("the unit's view did not take the click");
        return (MfdAction.Unreachable, UnreachableSaid);
    }

    private static bool SamePlace(A350ShownDisplay a, A350ShownDisplay b) => a.Unit == b.Unit && a.Half == b.Half;

    private void NoteUnreachable(string why)
    {
        if (_unreachableLogged) return;
        _unreachableLogged = true;
        Log.Warn("A350Display", $"{_name} input: {why}");
    }
}
