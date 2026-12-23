using System.Diagnostics;
using System.Runtime.InteropServices;

namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>
/// The reader's numbers for its log (pure; the service feeds it): one line a minute in a350_display.log, what the readings
/// and draws cost and how many failed, beside what memory the machine had left, so a slow or silent display can be read
/// against what the reader was doing, and the sim's growth (17-35 GB an hour on long A350 flights) can be measured on any
/// pilot's PC. Each draw failure's text goes in the log too, each display's each error once a minute at most: a display
/// that fails twice a second would fill it, and the minute's line counts them all.
/// </summary>
public sealed class A350ReaderStats
{
    public static readonly TimeSpan Every = TimeSpan.FromMinutes(1);

    /// <summary>How many display and error pairs are remembered: errors with a number in them can all be distinct.</summary>
    public const int MaxFailureKeys = 64;

    private DateTime? _since;
    private int _readings, _draws, _retries, _retriesDrew, _torn;
    private double _readingMs, _readingMax, _drawMs, _drawMax;
    private string _slowest = "";
    private readonly SortedDictionary<string, int> _failed = new(StringComparer.Ordinal);
    private readonly Dictionary<(string, int, string), DateTime> _logged = new();

    internal int FailureKeys => _logged.Count;

    /// <summary>A reading taken at <paramref name="at"/> and how long it took.</summary>
    public void Taken(DateTime at, double milliseconds)
    {
        _since ??= at;
        _readings++;
        _readingMs += milliseconds;
        _readingMax = Math.Max(_readingMax, milliseconds);
    }

    /// <summary>A draw of a display: its time, whether it failed and how many of its texts came out torn (a character no text
    /// holds).</summary>
    public void Drew(string gauge, int index, double milliseconds, bool ok, int tornTexts)
    {
        string display = $"{gauge}#{index}";
        _draws++;
        _drawMs += milliseconds;
        if (milliseconds > _drawMax)
        {
            _drawMax = milliseconds;
            _slowest = display;
        }
        _torn += tornTexts;
        if (!ok) _failed[display] = _failed.GetValueOrDefault(display) + 1;
    }

    /// <summary>A torn draw tried again from a new reading.</summary>
    public void Retried() => _retries++;

    /// <summary>The draw tried again from a new reading drew.</summary>
    public void RetryDrew() => _retriesDrew++;

    /// <summary>Whether a line is due: a minute has passed since the first reading it counts.</summary>
    public bool IsDue(DateTime now) => _since is { } since && now - since >= Every;

    /// <summary>The minute's line once one is due, else null; the counts then start again. <paramref name="component"/> is the
    /// display component's own words (<see cref="IA350DisplayEngine.MinuteWords"/>).</summary>
    public string? Due(DateTime now, A350MachineMemory? machine = null, string? component = null)
    {
        if (!IsDue(now) || _since is not { } since) return null;
        var line = FormattableString.Invariant($"{(now - since).TotalSeconds:0} s: {_readings} readings, avg {_readingMs / Math.Max(1, _readings):0} ms, max {_readingMax:0} ms; ")
            + FormattableString.Invariant($"{_draws} draws, avg {_drawMs / Math.Max(1, _draws):0} ms, max {_drawMax:0} ms ({_slowest}); ")
            + (_failed.Count == 0 ? "no failures"
                : FormattableString.Invariant($"{_failed.Values.Sum()} failed ({string.Join(", ", _failed.Select(f => $"{f.Key} {f.Value}"))})"))
            + FormattableString.Invariant($", {_retries} retried")
            + (_retries > 0 ? FormattableString.Invariant($", {_retriesDrew} drew") : "")
            + FormattableString.Invariant($", {_torn} torn texts")
            + (machine is { } m ? "; " + m.Line : "")
            + (component != null ? "; " + component : "");
        _since = null;
        _readings = _draws = _retries = _retriesDrew = _torn = 0;
        _readingMs = _readingMax = _drawMs = _drawMax = 0;
        _slowest = "";
        _failed.Clear();
        return line;
    }

    /// <summary>Whether this failure's text goes in the log now.</summary>
    public bool LogFailure(string gauge, int index, string error, DateTime now)
    {
        var key = (gauge, index, error);
        if (_logged.TryGetValue(key, out var at) && now - at < Every) return false;
        if (_logged.Count >= MaxFailureKeys) _logged.Clear();
        _logged[key] = now;
        return true;
    }
}

/// <summary>What memory the machine has left, and what the sim and MSFSBA hold, in bytes (0: could not be read). For the log
/// only: nothing is said of it. The spoken warning that free commit under 10 and under 5 GB once raised ("Memory low: 9 gigabytes
/// left. The sim may close soon") was taken out on 2026-12-19 at the owner's word; on his PC it spoke with more than 24 GB of RAM
/// free, Windows managing the page file and growing it when commit runs short (A350NoMemoryWarningTests).</summary>
public readonly record struct A350MachineMemory(long SimCommit, long FreeCommit, long FreePhysical, long OwnCommit)
{
    public string Line => FormattableString.Invariant(
        $"sim commit {Gb(SimCommit):0.0} GB, free commit {Gb(FreeCommit):0.0} GB, free physical {Gb(FreePhysical):0.0} GB, MSFSBA {Gb(OwnCommit):0.0} GB");

    private static double Gb(long bytes) => bytes / 1073741824.0;

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatusEx
    {
        public uint Length, MemoryLoad;
        public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile, TotalVirtual, AvailVirtual, AvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx status);

    /// <summary>The machine now; nothing here throws (it only feeds a log line).</summary>
    public static A350MachineMemory Read()
    {
        long sim = 0, own = 0, freeCommit = 0, freePhysical = 0;
        try
        {
            foreach (var name in new[] { "FlightSimulator2024", "FlightSimulator" })
            {
                var found = Process.GetProcessesByName(name);
                foreach (var p in found)
                {
                    sim = Math.Max(sim, p.PrivateMemorySize64);
                    p.Dispose();
                }
                if (sim > 0) break;
            }
            using var me = Process.GetCurrentProcess();
            own = me.PrivateMemorySize64;
            var status = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
            if (GlobalMemoryStatusEx(ref status))
            {
                freeCommit = (long)status.AvailPageFile;
                freePhysical = (long)status.AvailPhys;
            }
        }
        catch (Exception) { /* a figure that cannot be read reads 0 */ }
        return new A350MachineMemory(sim, freeCommit, freePhysical, own);
    }
}
