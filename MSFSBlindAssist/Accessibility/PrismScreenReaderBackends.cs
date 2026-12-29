using MSFSBlindAssist.Utils.Logging;
using Prismatoid;

namespace MSFSBlindAssist.Accessibility;

/// <summary>
/// The screen readers Prism (the Prismatoid package, its native prism.dll) can reach, for
/// <see cref="ScreenReaderOutput"/>. One Prism context for the life of the process, created on first use.
///
/// <para>Only the screen readers are used (<see cref="IsScreenReader"/>: NVDA, JAWS, ZDSR, PC-Talker, Boy PC Reader,
/// ZoomText, Sense Reader, System Access, Window-Eyes), in Prism's priority order. Prism's speech engines (SAPI,
/// OneCore) and its UI Automation backend are not: the announcer keeps its own System.Speech voice for SAPI, and UIA
/// needs explicit selection and a window, and cannot tell whether anything is listening. The readers are named one
/// by one, so a backend a later Prism adds is used only once it is added here: a speech engine always starts, and
/// taken for a screen reader it would be "detected" on every PC.</para>
///
/// <para>Readers load what they need from their own installation: ZDSR's ZDSRAPI_x64.dll is found through ZDSR's
/// registry path, NVDA is reached over its own RPC endpoint (no nvdaControllerClient.dll), JAWS over COM. Nothing of
/// theirs is shipped.</para>
///
/// <para>Not safe to call from several threads as it stands (JAWS's COM connection belongs to the thread that made
/// it): <see cref="ScreenReaderOutput.Shared"/> wraps it in <see cref="SingleThreadScreenReaderBackends"/>.</para>
/// </summary>
internal sealed class PrismScreenReaderBackends : IScreenReaderBackends
{
    private static readonly HashSet<PrismBackendId> ScreenReaders = new()
    {
        PrismBackendId.Nvda, PrismBackendId.PcTalker, PrismBackendId.Zdsr, PrismBackendId.BoyPcReader,
        PrismBackendId.Jaws, PrismBackendId.ZoomText, PrismBackendId.SenseReader, PrismBackendId.SystemAccess,
        PrismBackendId.WindowEyes,
    };

    /// <summary>Whether a Prism backend is a screen reader MSFS Blind Assist speaks through.</summary>
    internal static bool IsScreenReader(PrismBackendId id) => ScreenReaders.Contains(id);

    /// <summary>simdutf's own switch for which of its kernels runs, read once, on its first use inside prism.dll.</summary>
    internal const string SimdutfKernelVariable = "SIMDUTF_FORCE_IMPLEMENTATION";

    /// <summary>The simdutf kernel to force, or null to leave simdutf's choice. Prism v0.17.3 (Prismatoid 0.4.0) bundles
    /// simdutf 9.0.0, whose AVX-512 kernel ("icelake") fails valid text in the UTF-8 to UTF-16 conversion every Windows
    /// reader backend makes before speaking or brailling. Measured 2026-11-29 on a Ryzen 9 9950X3D: "a▶", "a—" and
    /// "a↑" (a three-byte character at an odd UTF-16 position) came back "Invalid UTF-8", so NVDA refused GSX's menu
    /// ("Additional Services ▶") and Windows speech spoke it. Its AVX2 kernel ("haswell") converts them all, and on a
    /// CPU without AVX-512 it is the one simdutf picks anyway. Forced only where it runs (<paramref name="avx2"/>: AVX2,
    /// BMI1 and BMI2, what simdutf requires of it; elsewhere it would crash on an illegal instruction), never over a
    /// value the PC already sets (<paramref name="alreadySet"/>). Check this on a Prismatoid upgrade.</summary>
    internal static string? SimdutfKernelToForce(bool avx2, string? alreadySet) =>
        avx2 && string.IsNullOrEmpty(alreadySet) ? "haswell" : null;

    // Before the first call into prism.dll. The variable is the process's, so programs BA starts inherit it: only
    // simdutf reads it, and the kernel runs on this CPU.
    private static void ForceSimdutfKernel()
    {
        string? kernel = SimdutfKernelToForce(
            System.Runtime.Intrinsics.X86.Avx2.IsSupported && System.Runtime.Intrinsics.X86.Bmi1.IsSupported
                && System.Runtime.Intrinsics.X86.Bmi2.IsSupported,
            Environment.GetEnvironmentVariable(SimdutfKernelVariable));
        if (kernel == null) return;
        Environment.SetEnvironmentVariable(SimdutfKernelVariable, kernel);
        Log.Debug("Accessibility", $"Prism converts text with simdutf's {kernel} kernel ({SimdutfKernelVariable})");
    }

    private readonly PrismContext _context;

    public PrismScreenReaderBackends()
    {
        ForceSimdutfKernel();
        RouteLog();
        _context = new PrismContext();
        Candidates = _context.AvailableBackends
            .Where(info => IsScreenReader(info.Id))
            .OrderByDescending(info => info.Priority)
            .Select(info => new ScreenReaderCandidate(info.Id.Value, info.Name, info.Priority))
            .ToList();
        Log.Info("Accessibility", "Screen readers through Prism, in order: " + string.Join(", ", Candidates.Select(c => c.Name)));
    }

    public IReadOnlyList<ScreenReaderCandidate> Candidates { get; }

    public IScreenReaderBackend? TryCreate(ScreenReaderCandidate candidate)
    {
        try
        {
            // A fresh instance every time, never the context's cached one (AcquireBackend): each connection made
            // here is closed by whoever asked for it (DetectNow's probe, a reader given one message to try), and
            // closing a shared cached instance would close it under the reader in use. Measured 2026-11-24
            // (Prismatoid 0.4.0): one connection to NVDA or ZDSR keeps speaking across a restart of the reader.
            return new Reader(candidate.Name, _context.CreateBackend(new PrismBackendId(candidate.Id)));
        }
        catch (PrismException ex)
        {
            // Not running is the usual answer and not worth a line; anything else is.
            if (ex.Error != Prismatoid.NativeInterop.PrismError.PRISM_ERROR_BACKEND_NOT_AVAILABLE)
                Log.Debug("Accessibility", $"Prism could not start {candidate.Name}: {ex.Error} {ex.Message}");
            return null;
        }
    }

    // Prism's warnings and errors go to debug.log, each distinct line once: a rescan with no reader running repeats
    // the same "left unresolved" warning for every reader that is not installed.
    private static void RouteLog()
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        PrismLog.SetLevel(PrismLogLevel.Warn);
        PrismLog.SetHandler((level, source, message) =>
        {
            string line = $"Prism {level} {source}: {message}";
            lock (seen)
            {
                if (seen.Count >= 200 || !seen.Add(line)) return;   // capped, in case Prism's wording ever varies
            }
            Log.Debug("Accessibility", line);
        });
    }

    private sealed class Reader : IScreenReaderBackend
    {
        private readonly IPrismBackend _backend;

        public Reader(string name, IPrismBackend backend)
        {
            Name = name;
            _backend = backend;
            // What this reader's backend says it can do, read once (Prism computes it at creation): NVDA, ZDSR and
            // JAWS all speak and braille; a reader without braille is never sent any.
            var features = backend.Features;
            CanSpeak = features.HasFlag(PrismBackendFeature.SupportsSpeak);
            CanBraille = features.HasFlag(PrismBackendFeature.SupportsBraille);
        }

        public string Name { get; }
        public bool CanSpeak { get; }
        public bool CanBraille { get; }

        public void Speak(string text, bool interrupt) => _backend.Speak(text, interrupt);

        // Braille and Speak separately, never Prism's Output: Output fails as a whole when braille does, and ZDSR
        // with no braille display fails every braille call.
        public void Braille(string text) => _backend.Braille(text);

        public void Dispose() => _backend.Dispose();
    }
}
