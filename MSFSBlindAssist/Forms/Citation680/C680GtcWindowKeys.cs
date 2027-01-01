using MSFSBlindAssist.Aircraft.Citation680;

namespace MSFSBlindAssist.Forms.Citation680;

/// <summary>
/// Which open touchscreen window holds which unit, keyed by the unit it is on NOW, not the seat it was opened for: a
/// window switched to the other seat's touchscreen moves to that key, so a key for that unit brings it forward and no
/// second window (a second socket on the view, [C680-4], DBG-9) opens. Pure.
/// </summary>
internal static class C680GtcWindowKeys
{
    /// <summary>The key of the touchscreen <paramref name="isMfd"/> on <paramref name="seat"/>'s side ("MFD1", "PFD2").</summary>
    public static string For(bool isMfd, C680Seat.Side seat) => (isMfd ? "MFD" : "PFD") + (int)seat;

    /// <summary>
    /// Moves <paramref name="window"/> to <paramref name="newKey"/>: false, and nothing changed, when another open window
    /// already holds that key (the unit has its window, and its socket).
    /// </summary>
    public static bool TryMove<T>(IDictionary<string, T> windows, T window, string newKey, Func<T, bool> isOpen) where T : class
    {
        if (windows.TryGetValue(newKey, out var holder) && !ReferenceEquals(holder, window) && isOpen(holder)) return false;
        Forget(windows, window);
        windows[newKey] = window;
        return true;
    }

    /// <summary>Removes every key that names <paramref name="window"/> (it closed), leaving other windows' keys alone.</summary>
    public static void Forget<T>(IDictionary<string, T> windows, T window) where T : class
    {
        foreach (var key in windows.Where(p => ReferenceEquals(p.Value, window)).Select(p => p.Key).ToList())
            windows.Remove(key);
    }
}
