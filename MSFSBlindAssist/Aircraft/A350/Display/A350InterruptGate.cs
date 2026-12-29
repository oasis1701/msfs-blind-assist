namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>
/// Whether a red line the A350's display monitors hand to speakNow really interrupts (plan 28, D11): one gate for the display
/// service, so the E/WD and the PFD flags together cut into speech at most once in <see cref="Quiet"/>; a line it refuses is queued
/// instead. Only a line let through keeps its time, and a TCAS resolution advisory's (<see cref="Note"/>). Safe from any thread:
/// the advisory notes from the SimConnect batch end and the lines ask from the UI thread they are posted to.
/// </summary>
public sealed class A350InterruptGate
{
    public static readonly TimeSpan Quiet = TimeSpan.FromSeconds(4);

    private readonly object _lock = new();
    private DateTime? _last;

    /// <summary>True, and <paramref name="now"/> kept, when no interrupt was let through within <see cref="Quiet"/>.</summary>
    public bool TryInterrupt(DateTime now)
    {
        lock (_lock)
        {
            if (_last is { } last && now - last < Quiet)
                return false;
            _last = now;
            return true;
        }
    }

    /// <summary>An interrupt spoken outside the gate (a TCAS resolution advisory, which always interrupts): its time is kept, so a
    /// red display line within <see cref="Quiet"/> of it is queued behind it rather than cutting it (final review I1).</summary>
    public void Note(DateTime now)
    {
        lock (_lock)
        {
            if (_last is not { } last || now > last)
                _last = now;
        }
    }

    /// <summary>Whether a spoken line holds red: its colors are words, and one of them is ", red" ("PULL UP, red",
    /// "ENG 1 FIRE, red; LAND ASAP, red"). A case-sensitive match is enough: the displays' own text is upper case ("RED" in a
    /// message never matches) and the color words the readers append are lower case, ", red" among them only for red.</summary>
    internal static bool HoldsRed(string line) => line.Contains(", red", StringComparison.Ordinal);
}
