using System.Globalization;

namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>One display unit's Coherent view: the unit, the view's title, the guid of its DU_A350 instrument, and that instrument
/// element's size (for the record: the click's coordinates do not use it, see <see cref="A350UnitClick.ToView"/>).</summary>
public sealed record A350UnitView(A350Unit Unit, string Title, int Guid, float Width, float Height);

/// <summary>Finds the six unit views among the Coherent pages: every display unit is one view
/// whose page holds a <c>wasm-instrument</c> of the aircraft's module with <c>wasm_gauge=DU_A350</c>; the views' numbers and guids
/// change per session, their order does not.</summary>
public static class A350UnitViews
{
    /// <summary>The marks of a unit's instrument in its url: the aircraft's module and the display unit's gauge.</summary>
    internal const string ModuleMark = "inibuilds-A350.wasm", GaugeMark = "wasm_gauge=DU_A350";

    /// <summary>The JavaScript that sets <c>e</c> to the page's first wasm-instrument whose url names <see cref="GaugeMark"/>, from the
    /// list <c>l</c> of its wasm-instrument elements: one text for the views' search and the click's guard (<see cref="A350UnitClick"/>).</summary>
    internal const string PickUnitInstrument =
        "for(var i=0;i<l.length;i++){if((l[i].getAttribute('url')||'').indexOf('" + GaugeMark + "')>=0){e=l[i];break}}";

    /// <summary>One expression evaluated in each candidate view. It answers "guid|url|width|height|crash" (the width and height
    /// the element's integer offset size, crash 1 when the view also holds an ini-crash-report element, else 0) for the first
    /// wasm-instrument whose url names wasm_gauge=DU_A350, or an empty text when the page has none. A view can hold several
    /// wasm-instrument elements (one holds several 1 x 1 instruments, the first of them SystemsGauge), so the first element is
    /// never taken.</summary>
    public const string Find =
        "(function(){var l=document.querySelectorAll('wasm-instrument'),e=null;" + PickUnitInstrument +
        "if(!e)return '';" +
        "return [e.getAttribute('guid'),e.getAttribute('url'),e.offsetWidth,e.offsetHeight," +
        "document.querySelector('ini-crash-report')?1:0].join('|')})()";

    /// <summary>The panel.cfg order of the views by guid: the inner left, the inner right, the center upper (the one that also
    /// holds the crash reporter), the center lower, the outer left, the outer right. Not the order of <see cref="A350Unit"/>.</summary>
    private static readonly A350Unit[] GuidOrder =
    {
        A350Unit.InnerLeft, A350Unit.InnerRight, A350Unit.CenterUpper, A350Unit.CenterLower, A350Unit.OuterLeft, A350Unit.OuterRight,
    };

    private const int CrashReporterIndex = 2;

    /// <summary>The six views by unit, or null: not exactly six DU_A350 instruments of the aircraft's module, a repeated guid, or
    /// the crash reporter not in the third view by guid (the cross-check). Pages whose answer is empty, malformed or another
    /// module's gauge are passed over.</summary>
    public static IReadOnlyDictionary<A350Unit, A350UnitView>? Resolve(IEnumerable<(string Title, string FindResult)> pages)
    {
        var found = new List<(A350UnitView View, bool Crash)>();
        foreach (var (title, result) in pages)
            if (Parse(title, result) is { } one) found.Add(one);
        if (found.Count != GuidOrder.Length) return null;
        found.Sort((a, b) => a.View.Guid.CompareTo(b.View.Guid));
        for (int i = 0; i < found.Count; i++)
        {
            if (i > 0 && found[i].View.Guid == found[i - 1].View.Guid) return null;
            if (found[i].Crash != (i == CrashReporterIndex)) return null;
        }
        var map = new Dictionary<A350Unit, A350UnitView>();
        for (int i = 0; i < GuidOrder.Length; i++)
            map[GuidOrder[i]] = found[i].View with { Unit = GuidOrder[i] };
        return map;
    }

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(4) };

    /// <summary>One turn at the unit views' inspector sockets (Coherent takes one socket per view, and a one-shot eval on a busy view
    /// answers ""): a click's view search and its click wait their turn (<see cref="InTurnAsync"/>), the crash window's poll
    /// (<see cref="A350CrashPoll"/>) only takes a free one and skips its turn otherwise, so it never costs a click its view ([A350-35]).</summary>
    public static readonly SemaphoreSlim Gate = new(1, 1);

    /// <summary>Runs a click's work on the views in its turn: it waits only while another holds the gate (a poll evaluation in flight,
    /// another click), never skipped.</summary>
    public static async Task<T> InTurnAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken ct)
    {
        await Gate.WaitAsync(ct).ConfigureAwait(false);
        try { return await work(ct).ConfigureAwait(false); }
        finally { Gate.Release(); }
    }

    /// <summary>The six views as the Coherent debugger lists them now (<see cref="Resolve"/> over every WasmInstrument page's answer
    /// to <see cref="Find"/>); null when the debugger does not answer or the views do not resolve. Sim-facing: a click's view, searched
    /// in its turn (<see cref="Gate"/>).</summary>
    public static Task<IReadOnlyDictionary<A350Unit, A350UnitView>?> FindLiveAsync(CancellationToken ct) => InTurnAsync(FindUngatedAsync, ct);

    /// <summary><see cref="FindLiveAsync"/> for a caller that already holds <see cref="Gate"/> (the crash window's poll).</summary>
    internal static async Task<IReadOnlyDictionary<A350Unit, A350UnitView>?> FindUngatedAsync(CancellationToken ct)
    {
        try
        {
            string list = await Http.GetStringAsync("http://127.0.0.1:19999/pagelist.json", ct).ConfigureAwait(false);
            var titles = new List<string>();
            using (var doc = System.Text.Json.JsonDocument.Parse(list))
                foreach (var page in doc.RootElement.EnumerateArray())
                {
                    var title = page.TryGetProperty("title", out var t) ? t.GetString() ?? "" : "";
                    if (title.Contains("WasmInstrument", StringComparison.Ordinal)) titles.Add(title);
                }
            // All the pages at once, each on its own socket: the sim answers a page once a frame, so one after another the 17 pages
            // took 5 s at a busy airport (the first press of every display window), together 0.3 s (OMDB, 2026-12-24).
            var found = await Task.WhenAll(titles.Select(t => SimConnect.CoherentEvalClient.EvalAsync(t, Find, ct))).ConfigureAwait(false);
            return Resolve(titles.Zip(found));
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            Utils.Logging.Log.Debug("A350Display", "Unit views: the Coherent debugger did not answer: " + ex.Message);
            return null;
        }
    }

    private static (A350UnitView View, bool Crash)? Parse(string title, string result)
    {
        var parts = result.Split('|');
        if (parts.Length != 5) return null;
        string url = parts[1];
        if (!url.Contains(ModuleMark, StringComparison.OrdinalIgnoreCase) || !url.Contains(GaugeMark, StringComparison.Ordinal)) return null;
        var inv = CultureInfo.InvariantCulture;
        if (!int.TryParse(parts[0], NumberStyles.None, inv, out int guid)
            || !float.TryParse(parts[2], NumberStyles.Float, inv, out float w)
            || !float.TryParse(parts[3], NumberStyles.Float, inv, out float h)) return null;
        return (new A350UnitView(default, title, guid, w, h), parts[4] == "1");
    }
}
