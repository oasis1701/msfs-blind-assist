using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Aircraft.A350;

/// <summary>One page the A350's MFD menus reach: its name as the menus say it, its KCCU key where one opens it, and the clicks that
/// open it from any page (each in the side's own MFD coordinates).</summary>
internal sealed record A350MfdPageNav(string Label, string? KccuKey, IReadOnlyList<(int X, int Y)> MenuClicks);

/// <summary>
/// Every page of the MFD's menus on 2.0.0 (walked 2026-12-19 at EDHI): the
/// system selector (116, 26) opens FMS 1, ATC COM, SURV, C/L MENU and FCU BKUP down x 105 from y 66, 32 px apart; each system's
/// header keys and tabs stand on the row at y 77; an FMS header key opens its list under itself from y 125, 42 px apart. Each click
/// is the center of what the captures draw there, in the side's own coordinates. Added by 2.0.0: SEC INDEX's WHAT IF key (on the
/// page SEC 1 opens) for SEC1/WHAT IF; DATA/STATUS shows a second navigation database beside the active one. SEC 2 and SEC 3 draw
/// the page of SEC 1. The KCCU keys: INIT, FPLAN, PERF open ACTIVE's pages, RADNAV POSITION/NAVAIDS, SEC the SEC INDEX, DIR_TO the
/// DIRECT TO page, ATC REQUEST, SURV CONTROLS, CL_MENU the checklists. FUEL and REF are variables 1.2.8 took and the
/// cockpit's KCCU has no key for (<see cref="A350Kccu.LeftoverKeys"/>); on 1.2.8 FUEL opened ACTIVE/FUEL&amp;LOAD and REF DATA/STATUS.
/// Both are unmeasured on 2.0.0 (the walk of 2026-12-19 pressed neither): this list, BA's own way to a page, keeps them as its
/// shortcut to pages its menu clicks also reach, until a 2.0.0 press shows what they open. The window's keys and buttons take none
/// of them [A350-28].
/// </summary>
internal static class A350MfdPages
{
    private static readonly (int X, int Y) Selector = (116, 26);
    private static (int, int) SystemAt(int i) => (105, 66 + 32 * i);
    private static (int, int) ItemAt(int x, int i) => (x, 125 + 42 * i);

    /// <summary>SEC INDEX's WHAT IF key, on the page SEC 1 opens (v2_mfd_sec_index).</summary>
    private static readonly (int X, int Y) WhatIfKey = (686, 768);

    private static IEnumerable<A350MfdPageNav> Listed(int system, string key, int keyX, string?[] keys, params string[] items) =>
        items.Select((item, i) => new A350MfdPageNav($"{key}: {item}", keys[i], new[] { Selector, SystemAt(system), (keyX, 77), ItemAt(keyX, i) }));

    private static A350MfdPageNav Keyed(string label, int system, int keyX, string? kccu = null) =>
        new(label, kccu, new[] { Selector, SystemAt(system), (keyX, 77) });

    /// <summary>Menu order.</summary>
    public static readonly IReadOnlyList<A350MfdPageNav> All = new List<A350MfdPageNav>()
        .Concat(Listed(0, "ACTIVE", 115, new[] { "FPLAN", "PERF", "FUEL", null, "INIT" }, "F-PLN", "PERF", "FUEL&LOAD", "WIND", "INIT"))
        .Append(new A350MfdPageNav("ACTIVE: F-PLN: DIRECT TO", "DIR_TO", Array.Empty<(int, int)>()))
        .Concat(Listed(0, "POSITION", 308, new[] { null, null, "RADNAV", null, null, null }, "MONITOR", "REPORT", "NAVAIDS", "IRS", "GNSS", "TIME"))
        .Concat(Listed(0, "SEC INDEX", 501, new[] { "SEC", null, null }, "SEC 1", "SEC 2", "SEC 3"))
        .Append(new A350MfdPageNav("SEC INDEX: WHAT IF", null, new[] { Selector, SystemAt(0), (501, 77), ItemAt(501, 0), WhatIfKey }))
        .Concat(Listed(0, "DATA", 694, new[] { "REF", null, null, null, null, null }, "STATUS", "WAYPOINT", "NAVAID", "ROUTE", "AIRPORT", "PRINTER"))
        .Append(Keyed("ATC COM: CONNECT", 1, 87))
        .Append(Keyed("ATC COM: REQUEST", 1, 216, "ATC"))
        .Append(Keyed("ATC COM: REPORT & MODIFY", 1, 363))
        .Append(Keyed("ATC COM: MSG RECORD", 1, 508))
        .Append(Keyed("ATC COM: D-ATIS", 1, 627))
        .Append(Keyed("ATC COM: EMER", 1, 735))
        .Append(Keyed("SURV: CONTROLS", 2, 93, "SURV"))
        .Append(Keyed("SURV: STATUS & SWITCHING", 2, 316))
        .Append(Keyed("SURV: TRAFFIC", 2, 536))
        .Append(new A350MfdPageNav("C/L MENU", "CL_MENU", new[] { Selector, SystemAt(3) }))
        .Append(Keyed("FCU BKUP: EFIS CP", 4, 96))
        .Append(Keyed("FCU BKUP: AFS CP", 4, 301))
        .ToList();

    /// <summary>Whether a menu item stands at a click point and is offered: an item drawn grey is not (a page greyed in a phase).</summary>
    public static bool Offered(IReadOnlyList<MfdLine> lines, int x, int y) =>
        lines.FirstOrDefault(l => l.Kind is "menuitem" or "button" && Math.Abs(l.ClickX - x) <= 3 && Math.Abs(l.ClickY - y) <= 3) is { } item
        && !item.Spoken.EndsWith(", grey", StringComparison.Ordinal);
}

/// <summary>A choice taken once it has settled: a closed drop-down list fires a change on every arrow, and arrowing over pages must
/// navigate once, to where the arrowing stopped (the A380 window's page list, 350 ms).</summary>
internal sealed class A350SettledChoice
{
    private readonly TimeSpan _settle;
    private int? _pending;
    private DateTime _at;

    public A350SettledChoice(TimeSpan settle) => _settle = settle;

    public void Changed(int index, DateTime now) => (_pending, _at) = (index, now);

    /// <summary>The choice to act on now, once, or null while it is still moving or already taken.</summary>
    public int? Due(DateTime now)
    {
        if (_pending is not int index || now - _at < _settle) return null;
        _pending = null;
        return index;
    }
}
