using System.Globalization;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tools.A350Capture;

/// <summary>The loop of a watch, with its file, clock and pause given from outside, so it is tested without a simulator.</summary>
/// <param name="attached">Whether the A350 is there, looking for it again when it is not.</param>
/// <param name="write">Writes a capture into a file of that name and gives its size.</param>
/// <param name="index">Takes one line of the index.</param>
/// <param name="elapsed">How long the watch has run.</param>
/// <param name="pause">Waits that many milliseconds; true when the user ended the watch.</param>
internal sealed class CaptureWatchRun(CaptureReader reader, Func<bool> attached, WatchLimits limits, Func<string, A350DrawCapture, long> write,
    Action<string> index, Func<TimeSpan> elapsed, Func<int, bool> pause)
{
    /// <summary>The wait after the A350 was not there or a reading threw (a look that finds nothing takes over a second itself).</summary>
    public const int TroubleMs = 5000;

    public CaptureWatch Watch { get; } = new(limits);

    /// <summary>Watches for <paramref name="length"/>; the summary, which is the index's last line too.</summary>
    public string Run(string prefix, TimeSpan length, int everyMs)
    {
        index("time\tfile\tsource\twhat changed");
        var numbers = new Dictionary<string, int>(StringComparer.Ordinal);
        string? trouble = null;
        int readings = 0;
        double busy = 0;
        bool stopped = false;
        while (!stopped && elapsed() < length && !Watch.Full)
        {
            var began = elapsed();
            int every = everyMs;
            string? now = null;
            try
            {
                if (attached())
                {
                    ReadOnce(prefix, numbers);
                    readings++;
                    busy += (elapsed() - began).TotalMilliseconds;
                }
                else (now, every) = ("the A350 is not there: looked for again every 5 s", TroubleMs);
            }
            catch (Exception ex) when (ex is not (IOException or UnauthorizedAccessException))   // a full disk ends the watch
            {
                (now, every) = ("a reading failed: " + ex.Message, TroubleMs);   // the sim closing, or the aircraft reloading under it
            }
            if (now is not null && now != trouble) index(CaptureWatch.IndexLine(DateTime.UtcNow, "", "", now));
            trouble = now;
            stopped = pause((int)Math.Max(50, every - (elapsed() - began).TotalMilliseconds));
        }
        string end = string.Create(CultureInfo.InvariantCulture,
                $"{readings} readings in {elapsed().TotalSeconds:0} s ({busy / Math.Max(1, readings):0} ms each), {Watch.Files} files, {Watch.Bytes / 1048576.0:0.0} MB")
            + (Watch.Withheld > 0 ? string.Create(CultureInfo.InvariantCulture, $", {Watch.Withheld} changes not saved for the limits") : "")
            + (Watch.Full ? ", ended at the limit" : "");
        index(CaptureWatch.IndexLine(DateTime.UtcNow, "", "", end));
        return end;
    }

    private void ReadOnce(string prefix, Dictionary<string, int> numbers)
    {
        foreach (var draw in reader.Read(_ => CaptureTargets.All).Draws)
        {
            // A dark or blank screen is no file; what it shows when it lights is news.
            if (draw.Capture is not { } capture || CaptureReader.Nothing(draw) is not null) continue;
            string source = draw.Target.Name;
            if (Watch.News(source, CaptureMarks.Of(capture)) is not { } what) continue;
            int number = numbers[source] = numbers.GetValueOrDefault(source) + 1;
            string file = CaptureTargets.FileName(string.Create(CultureInfo.InvariantCulture, $"{source}_{prefix}_{number:000}"));
            Watch.Wrote(source, write(file, capture));
            index(CaptureWatch.IndexLine(DateTime.UtcNow, file, source, what));
        }
    }
}
