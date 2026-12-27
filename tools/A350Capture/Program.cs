using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tools.A350Capture;

/// <summary>Saves what the iniBuilds A350's displays draw as test fixtures, and says what Blind Assist reads of a saved one. It reads the
/// simulator and never writes to it. README.md describes each command.</summary>
internal static class Program
{
    private const int Done = 0, NothingRead = 1, Usage = 2;

    private const string Help = """
        A350Capture list
        A350Capture save NAME WHAT [SIDE]
        A350Capture all PREFIX
        A350Capture watch SECONDS PREFIX [EVERYms]
        A350Capture read FILE
        A350Capture gaps FILE...

        WHAT: PFD, ND, MFD, EWD or SD (the whole unit showing it is saved); a unit such as center_upper; a gauge: FCU, HUD, ISIS,
        RMP, BAT, SFD, SND. SIDE: cpt or fo; for an RMP 1, 2 or 3.
        Options: --out FOLDER (else %TEMP%\a350-capture)   --component FOLDER (an installed MSFSBA's a350-display folder)
        watch only: --max-files N (400)   --max-per-source N (60)   --max-mb N (200)
        """;

    private static readonly CancellationTokenSource Stopped = new();

    private static int Main(string[] args)
    {
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        Console.OutputEncoding = Encoding.UTF8;
        using (var self = Process.GetCurrentProcess()) self.PriorityClass = ProcessPriorityClass.BelowNormal;
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; Stopped.Cancel(); };

        var words = new List<string>();
        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        for (int i = 0; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--", StringComparison.Ordinal)) words.Add(args[i]);
            else if (args[i] is "--out" or "--component" or "--max-files" or "--max-per-source" or "--max-mb" && i + 1 < args.Length) options[args[i]] = args[++i];
            else return Fail($"no option \"{args[i]}\", or its value is missing", Usage);
        }
        string folder = Path.GetFullPath(options.GetValueOrDefault("--out") ?? Path.Combine(Path.GetTempPath(), "a350-capture"));
        string component = Path.GetFullPath(options.GetValueOrDefault("--component") ?? A350EngineLoader.DefaultFolder);
        try
        {
            switch (words.FirstOrDefault())
            {
                case "list" when words.Count == 1:
                    return Live(component, List);
                case "save" when words.Count is 3 or 4:
                    return Save(component, folder, words[1], words[2], words.ElementAtOrDefault(3));
                case "all" when words.Count == 2:
                    return CaptureTargets.CleanName(words[1]) is { } prefix ? Live(component, live => All(live, folder, prefix)) : Fail("no name left of the prefix", Usage);
                case "watch" when words.Count is 3 or 4:
                    return StartWatch(component, folder, words, options);
                case "read" when words.Count == 2:
                    return ReadFile(words[1]);
                case "gaps" when words.Count >= 2:
                    return words.Skip(1).Select(Gaps).Max();
                default:
                    Console.WriteLine(Help);
                    return Usage;
            }
        }
        catch (Exception ex) when (ex is A350EngineException or IOException or UnauthorizedAccessException or JsonException)
        {
            return Fail(ex.Message, NothingRead);
        }
    }

    private static int Fail(string why, int code)
    {
        Console.Error.WriteLine("A350Capture: " + why);
        return code;
    }

    private static void Warn(string line) => Console.Error.WriteLine("note: " + line);

    // ---- the simulator

    /// <summary>The prepared component with the A350 found, and what answers its asks.</summary>
    private sealed record LiveA350(IA350DisplayEngine Engine, SimAnswers Sim, CaptureReader Reader)
    {
        public bool CenterLowerShowsOis() =>
            IniBuildsA350Definition.CenterLowerShowsOis(Sim.LVar(IniBuildsA350Definition.OisPlaceVars(false).Pos), Sim.LVar(IniBuildsA350Definition.OisPlaceVars(true).Pos));
    }

    private static int Live(string component, Func<LiveA350, int> run)
    {
        using var engine = A350DisplayService.InstalledEngine(component, _ => { }, Warn);
        engine.Prepare(() => Console.Error.WriteLine("getting ready for this A350 (once per version)"));
        if (engine.Attach() is { } failure) return Fail(Words(failure), NothingRead);
        using var sim = new SimAnswers(Warn);
        engine.AVarAnswer = sim.AVar;
        engine.CalcStringAnswer = sim.CalcStrings.Answer;
        var live = new LiveA350(engine, sim, new CaptureReader(engine));
        live.CenterLowerShowsOis();   // asked for now, answered by the wait
        if (!sim.WaitAnswered(5000))
            Warn((sim.Failure ?? "the simulator did not answer everything") + ": what the displays take straight from it (N2, baro, position, idents) can read 0");
        return run(live);
    }

    private static string Words(A350ReaderFailure failure) => failure switch
    {
        A350ReaderFailure.NoSim => "the simulator is not running",
        A350ReaderFailure.AccessDenied => "no access to the simulator: run this as the same user, or as administrator when the simulator runs so",
        A350ReaderFailure.NotFound => "no A350 found in the simulator: load the flight first",
        _ => "the A350 could not be looked for",
    };

    private static int List(LiveA350 live)
    {
        var clock = Stopwatch.StartNew();
        var set = live.Reader.Read(_ => CaptureTargets.All);
        double first = clock.Elapsed.TotalMilliseconds;
        clock.Restart();
        live.Reader.Read(_ => CaptureTargets.All);
        double again = clock.Elapsed.TotalMilliseconds;
        Console.WriteLine("Display units:");
        if (set.Units is null) Console.WriteLine("  could not be read");
        else foreach (var line in CaptureText.Units(set.Units)) Console.WriteLine("  " + line);
        if (live.CenterLowerShowsOis()) Console.WriteLine("  an OIS covers the center lower unit: Blind Assist reads no display there");
        Console.WriteLine("What draws:");
        foreach (var draw in set.Draws) Console.WriteLine("  " + Describe(draw));
        Console.WriteLine(FormattableString.Invariant($"One reading of all of it took {first:0} ms, the next {again:0} ms."));
        Console.WriteLine(CheckWords(live));
        return set.Draws.Any(d => d.Capture is not null) ? Done : NothingRead;
    }

    private static string Describe(CaptureDraw draw) => $"{draw.Target.Label} ({draw.Target.Name}): " + (CaptureReader.Nothing(draw)
        ?? string.Create(CultureInfo.InvariantCulture, $"{draw.Capture!.Texts.Count} texts, {draw.Capture.Shapes?.Count ?? 0} shapes"));

    /// <summary>The component's own check of its reading against the A350's L:vars ([A350-15]). It says a disagreement once and nothing
    /// while it is undecided or content, so agreement can only be told as "none found".</summary>
    private static string CheckWords(LiveA350 live)
    {
        var streamed = new IniBuildsA350Definition().GetVariables().Values.Where(d => d.Type == SimConnect.SimVarType.LVar
            && d.UpdateFrequency == SimConnect.UpdateFrequency.Continuous).Select(d => d.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var asked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var answered = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        double? Cached(string name)
        {
            if (!streamed.Contains(name)) return null;
            asked.Add(name);
            var value = live.Sim.LVar(name);
            if (value is not null) answered.Add(name);
            return value;
        }

        const int Readings = 12;
        var found = A350Mismatch.None;
        for (int n = 0; n < Readings && !Stopped.IsCancellationRequested; n++)
        {
            if (n > 0) Thread.Sleep(500);
            live.Engine.Take();
            // What it compares is what the displays asked for as they drew, as after the service's draws.
            live.Engine.Draw("FCU", 0);
            found |= live.Engine.Check(streamed, Cached, DateTime.UtcNow);
        }
        string held = string.Create(CultureInfo.InvariantCulture, $"{Readings} readings held against {answered.Count} of the {asked.Count} L:vars it asked for");
        return found == A350Mismatch.None
            ? $"Check: {(answered.Count == 0 ? "nothing to compare" : "no disagreement found")}, {held}."
            : $"Check: DISAGREES on {found}, {held}. Do not use these captures as fixtures.";
    }

    // ---- saving

    private static int Save(string component, string folder, string name, string what, string? side)
    {
        if (CaptureTargets.CleanName(name) is not { } clean) return Fail("no name left of the name", Usage);
        var ask = CaptureTargets.Parse(what, side);
        if (ask.Error is { } error) return Fail(error, Usage);
        string path = Path.Combine(folder, CaptureTargets.FileName(clean));
        if (File.Exists(path)) return Fail($"{path} is there already: give another name", Usage);
        return Live(component, live =>
        {
            string? shown = null;
            var set = live.Reader.Read(units =>
            {
                if (ask.Target is { } target) return new[] { target };
                if (units is null || CaptureReader.Place(ask.Screens, units, live.CenterLowerShowsOis()) is not { } place) return Array.Empty<CaptureTarget>();
                shown = $"the {CaptureText.ScreenName(place.Screen)}, on the {A350UnitTables.Name(place.Host.Unit)} unit's {place.Host.Half.ToString().ToLowerInvariant()} half";
                return new[] { CaptureTargets.OfUnit(place.Host.Unit) };
            });
            if (set.Draws.Count == 0)
                return Fail(set.Units is null ? "the units could not be read" : $"{CaptureText.ScreenName(ask.Screens[0])}: shown on no unit that is on", NothingRead);
            var draw = set.Draws[0];
            if (draw.Capture is not { } capture) return Fail($"{draw.Target.Label}: {draw.Why}", NothingRead);
            Write(path, capture);
            Console.WriteLine($"{path}: {shown ?? draw.Target.Label}, {Describe(draw)}");   // a dark screen asked for by name is saved: it is a fixture too
            Privacy();
            return Done;
        });
    }

    private static int All(LiveA350 live, string folder, string prefix)
    {
        var files = CaptureTargets.All.Select(t => CaptureTargets.FileName(t, prefix)).Append(CaptureTargets.UnitsFileName(prefix)).ToList();
        if (files.FirstOrDefault(f => File.Exists(Path.Combine(folder, f))) is { } there)
            return Fail($"{Path.Combine(folder, there)} is there already: give another prefix", Usage);
        var set = live.Reader.Read(_ => CaptureTargets.All);
        int written = 0;
        if (set.Units is { } units) WriteUnits(Path.Combine(folder, CaptureTargets.UnitsFileName(prefix)), units);
        foreach (var draw in set.Draws)
        {
            if (CaptureReader.Nothing(draw) is { } why)
            {
                Console.WriteLine($"not saved, {draw.Target.Label}: {why}");
                continue;
            }
            string file = CaptureTargets.FileName(draw.Target, prefix);
            Write(Path.Combine(folder, file), draw.Capture!);
            Console.WriteLine($"{file}: {Describe(draw)}");
            written++;
        }
        Console.WriteLine($"{written} captures and the units' states in {folder}");
        if (written == 0) return NothingRead;
        Privacy();
        return Done;
    }

    private static long Write(string path, A350DrawCapture capture)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(capture, A350DrawCapture.Json);
        using var file = new FileStream(path, FileMode.CreateNew);
        file.Write(json);
        return json.Length;
    }

    private static readonly JsonSerializerOptions UnitsJson = new() { WriteIndented = true, IndentSize = 1 };

    private static void WriteUnits(string path, IReadOnlyList<UnitRow> units)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        // "Facts" is worked out, no field of the fixture.
        var rows = units.Select(u => new { u.Ptr, u.Type, u.State, u.LeftType, u.RightType, u.LeftDisplay, u.RightDisplay, u.LeftClass, u.RightClass });
        File.WriteAllText(path, JsonSerializer.Serialize(rows, UnitsJson));
    }

    private static void Privacy() =>
        Console.WriteLine("Before a capture is committed, read it (A350Capture read FILE): an MFD, a mailbox or a PFD can show a flight number, a name, a route or an account's ID.");

    // ---- watching

    private static int StartWatch(string component, string folder, List<string> words, Dictionary<string, string> options)
    {
        static bool Whole(string? s, int least, int most, out int value) =>
            int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out value) && value >= least && value <= most;
        if (!Whole(words[1], 1, 24 * 3600, out int seconds)) return Fail("SECONDS is a whole number, up to a day", Usage);
        if (CaptureTargets.CleanName(words[2]) is not { } prefix) return Fail("no name left of the prefix", Usage);
        string every = words.ElementAtOrDefault(3) ?? "1000";
        if (every.EndsWith("ms", StringComparison.OrdinalIgnoreCase)) every = every[..^2];
        if (!Whole(every, 250, 600_000, out int ms)) return Fail("EVERYms is a whole number of milliseconds, 250 or more", Usage);
        var usual = new WatchLimits();
        int files = usual.Files, perSource = usual.PerSource, mb = (int)(usual.Bytes >> 20);
        if (options.TryGetValue("--max-files", out var f) && !Whole(f, 1, 5000, out files)
            || options.TryGetValue("--max-per-source", out var p) && !Whole(p, 1, 5000, out perSource)
            || options.TryGetValue("--max-mb", out var m) && !Whole(m, 1, 2000, out mb))
            return Fail("a limit is a whole number: files up to 5000, megabytes up to 2000", Usage);
        string index = Path.Combine(folder, "index_" + prefix + ".tsv");
        if (File.Exists(index)) return Fail($"{index} is there already: give another prefix", Usage);
        return Live(component, live => Watch(live, folder, prefix, index, seconds, ms, new WatchLimits(files, perSource, (long)mb << 20)));
    }

    private static int Watch(LiveA350 live, string folder, string prefix, string index, int seconds, int every, WatchLimits limits)
    {
        Directory.CreateDirectory(folder);
        using var log = new StreamWriter(new FileStream(index, FileMode.CreateNew, FileAccess.Write, FileShare.Read)) { AutoFlush = true };
        var clock = Stopwatch.StartNew();
        var run = new CaptureWatchRun(live.Reader, () => Attached(live.Engine), limits, (file, capture) => Write(Path.Combine(folder, file), capture),
            log.WriteLine, () => clock.Elapsed, ms => Stopped.Token.WaitHandle.WaitOne(ms));
        Console.WriteLine($"watching for {seconds} s, every {every} ms, into {folder}; Ctrl+C ends it");
        Console.WriteLine(run.Run(prefix, TimeSpan.FromSeconds(seconds), every) + "; the index: " + index);
        if (run.Watch.Files == 0) return NothingRead;
        Privacy();
        return Done;
    }

    private static bool Attached(IA350DisplayEngine engine)
    {
        if (engine.Attached) return true;
        if (engine.Attach() is not null) return false;
        if (engine.AircraftChanged)
        {
            engine.Prepare(() => { });
            return engine.Attach() is null;
        }
        return true;
    }

    // ---- saved captures

    private static A350DrawCapture Load(string file) =>
        JsonSerializer.Deserialize<A350DrawCapture>(File.ReadAllText(file), A350DrawCapture.Json) ?? throw new JsonException(file + " holds no capture");

    private static int ReadFile(string file)
    {
        if (File.ReadAllText(file).TrimStart().StartsWith('['))
        {
            foreach (var line in CaptureText.Units(JsonSerializer.Deserialize<List<UnitRow>>(File.ReadAllText(file))!)) Console.WriteLine(line);
            return Done;
        }
        foreach (var part in CaptureText.Read(Load(file)))
        {
            Console.WriteLine($"{part.Name}{(part.Note is null ? "" : " (" + part.Note + ")")}:");
            foreach (var line in part.Lines) Console.WriteLine("  " + line);
        }
        return Done;
    }

    private static int Gaps(string file)
    {
        Console.WriteLine(Path.GetFileName(file));
        if (File.ReadAllText(file).TrimStart().StartsWith('['))
        {
            Console.WriteLine("  the units' states, no draw");
            return Done;
        }
        var capture = Load(file);
        foreach (var part in CaptureText.Read(capture))
        {
            string cls = part.Own.Displays is { Count: 1 } own && capture.Gauge == CaptureTargets.UnitGauge ? own[0].Class : part.Own.Gauge;
            if (part.Note is { } note || CaptureText.ReaderOf(cls) is not { } reader)
            {
                Console.WriteLine($"  {part.Name}: not compared, {part.Note}");
                continue;
            }
            var gaps = CaptureGaps.Of(part.Own, reader);
            Console.WriteLine($"  {part.Name}: {gaps.Texts.Count} texts and {gaps.Shapes.Count} kinds of shape no line rests on"
                + $" ({gaps.LeftOut} off the screen, clear, black or letters left out)");
            foreach (var t in gaps.Texts) Console.WriteLine("    text " + t);
            foreach (var t in gaps.Repeated) Console.WriteLine("    text whose words a line has anyway " + t);
            foreach (var s in gaps.Shapes) Console.WriteLine("    " + s);
        }
        return Done;
    }
}
