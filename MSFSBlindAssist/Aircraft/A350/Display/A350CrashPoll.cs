using System.Globalization;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>
/// Asks the aircraft's own crash window (<see cref="A350CrashWindow"/>) every <see cref="Interval"/> on a loop of its own, never on the
/// display service's worker or the UI thread, and says it once as it appears (<see cref="A350CrashWatch"/>): a background change the pilot
/// did not trigger ([CORE-7]), queued. While it shows, <see cref="Sentence"/> is the sentence every A350 display window puts first
/// (<see cref="A350DisplayRows.Headed(string?, IReadOnlyList{string})"/>). Silence on doubt: an evaluation with no answer (null) or one that
/// throws changes nothing, says nothing, and the next one tries again. One debug-log line when the state changes.
/// </summary>
public sealed class A350CrashPoll : IDisposable
{
    /// <summary>The wait between two evaluations: at least 2 seconds, at most 5.</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(3);

    private readonly Func<CancellationToken, Task<string?>> _evaluate;
    private readonly Action<string> _said;
    private readonly Func<bool> _active;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private readonly A350CrashWatch _watch = new();
    private readonly CancellationTokenSource _cts = new();
    private volatile string? _sentence;
    private bool? _answering;   // the loop's own: whether the last evaluation answered (null before the first)
    private volatile bool _disposed;
    private int _started;

    /// <param name="evaluate">The crash window's script in the center upper unit's view: null when it could not be asked (no answer, no
    /// view), "" when the window is not shown, else its shown lines joined by a line feed (<see cref="A350CrashWindow.ReadJs"/>).</param>
    /// <param name="said">Where the sentence is said, once a crash; called on the loop's thread.</param>
    /// <param name="active">Whether to ask at all now (an A350 flight runs); not asked is no answer.</param>
    /// <param name="delay">The wait between evaluations (tests replace it).</param>
    /// <param name="gate">The turn at the unit views' sockets (<see cref="A350UnitViews.Gate"/>; tests give their own): an evaluation
    /// runs only in a turn it finds free, and a turn a click holds is skipped as no answer, so the poll never costs a click its view.</param>
    public A350CrashPoll(Func<CancellationToken, Task<string?>> evaluate, Action<string> said, Func<bool>? active = null,
        Func<TimeSpan, CancellationToken, Task>? delay = null, SemaphoreSlim? gate = null)
    {
        _evaluate = evaluate;
        _said = said;
        _active = active ?? (() => true);
        _delay = delay ?? Task.Delay;
        _gate = gate ?? A350UnitViews.Gate;
    }

    private readonly SemaphoreSlim _gate;

    /// <summary>The A350 windows' first line while the crash window shows (<see cref="A350CrashWindow.Row"/>), else null. Any thread.</summary>
    public string? Sentence => _sentence;

    /// <summary>Whether the crash window shows, as last asked.</summary>
    public bool Showing => _watch.Showing;

    /// <summary>Starts the loop; idempotent.</summary>
    public void Start()
    {
        if (_disposed || Interlocked.Exchange(ref _started, 1) == 1) return;
        _ = Task.Run(() => RunAsync(_cts.Token));
    }

    private async Task RunAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            await PollOnceAsync(ct).ConfigureAwait(false);
            try { await _delay(Interval, ct).ConfigureAwait(false); }
            catch (OperationCanceledException) { return; }
        }
    }

    /// <summary>One evaluation: the sentence said the first time a shown window is seen, <see cref="Sentence"/> kept while it shows and
    /// dropped once it has gone. No answer, or an evaluation that throws, leaves everything as it was, and so does a turn skipped
    /// because a click holds the views' gate (nothing logged: the next turn asks again). Never throws.</summary>
    public async Task PollOnceAsync(CancellationToken ct = default)
    {
        if (_disposed || ct.IsCancellationRequested) return;
        try { if (!_active()) return; }   // no A350 flight: not asked, no answer
        catch (Exception) { return; }
        // Never wait for a click: a turn it holds is this poll's to give up.
        if (!_gate.Wait(0)) return;
        string? answer;
        try { answer = await _evaluate(ct).ConfigureAwait(false); }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            Note(false, "threw: " + ex.GetType().Name + ": " + ex.Message);
            return;
        }
        catch (OperationCanceledException) { return; }
        finally { _gate.Release(); }
        if (answer is null)
        {
            Note(false, "no answer");
            return;
        }
        Note(true, null);
        var lines = A350CrashWindow.Lines(answer);
        bool was = _watch.Showing;
        string? first = _watch.Observe(lines);
        _sentence = _watch.Showing ? A350CrashWindow.Row(lines) : null;
        if (_watch.Showing != was)
            Log.Debug("A350Display", _watch.Showing ? "crash window shown: " + _sentence : "crash window gone");
        if (first != null && !_disposed) _said(first);
    }

    /// <summary>One debug line when the view starts or stops answering, never one a poll.</summary>
    private void Note(bool answering, string? why)
    {
        if (_answering == answering) return;
        _answering = answering;
        Log.Debug("A350Display", answering ? "crash window: its view answers" : "crash window: its view does not answer (" + why + ")");
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _cts.Cancel();
    }
}

/// <summary>The crash window's script evaluated in the center upper unit's view, over the Coherent debugger's one-shot eval
/// (<see cref="SimConnect.CoherentEvalClient"/>) the unit clicks use, the view found as they find it
/// (<see cref="A350UnitViews.FindUngatedAsync"/>, [A350-8]) and kept until it stops answering. Called only by <see cref="A350CrashPoll"/>,
/// inside the turn it holds on <see cref="A350UnitViews.Gate"/>. Sim-facing.</summary>
public sealed class A350CrashView
{
    /// <summary>What an answer starts with when the script ran in the right view: an empty answer is the debugger's failure, never "not shown".</summary>
    internal const string Mark = "A350CW|";

    /// <summary>How long after a search that found no view, or a found view that answered without the mark, the next search waits:
    /// each search asks every WasmInstrument page.</summary>
    private static readonly TimeSpan FindAgainAfter = TimeSpan.FromSeconds(10);

    private readonly Func<CancellationToken, Task<IReadOnlyDictionary<A350Unit, A350UnitView>?>> _find;
    private readonly Func<string, string, CancellationToken, Task<string?>> _eval;
    private readonly Func<DateTime> _clock;
    private A350UnitView? _view;
    private DateTime _nextFind = DateTime.MinValue;

    /// <summary>The view found over the Coherent debugger and the script evaluated there.</summary>
    public A350CrashView() : this(A350UnitViews.FindUngatedAsync,
        async (title, js, ct) => await SimConnect.CoherentEvalClient.EvalAsync(title, js, ct).ConfigureAwait(false), () => DateTime.UtcNow) { }

    /// <summary>Tests' seams: the views' search (ungated: the poll holds the gate), the evaluation in a view by its title, the clock.</summary>
    internal A350CrashView(Func<CancellationToken, Task<IReadOnlyDictionary<A350Unit, A350UnitView>?>> find,
        Func<string, string, CancellationToken, Task<string?>> eval, Func<DateTime> clock)
    {
        _find = find;
        _eval = eval;
        _clock = clock;
    }

    /// <summary>The crash window's lines joined by a line feed, "" when not shown, null when the view could not be asked: the debugger
    /// did not answer, the six views did not resolve, the view holds another instrument now (the sim rebuilt it), or the script threw;
    /// the view is then searched for again once <see cref="FindAgainAfter"/> has passed.</summary>
    public async Task<string?> ReadAsync(CancellationToken ct)
    {
        if (_view is null)
        {
            if (_clock() < _nextFind) return null;
            // The poll already holds the views' gate for this turn (A350CrashPoll): the search must not take it again.
            _view = (await _find(ct).ConfigureAwait(false))?.GetValueOrDefault(A350Unit.CenterUpper);
            if (_view is null)
            {
                _nextFind = _clock() + FindAgainAfter;
                return null;
            }
        }
        string? raw = await _eval(_view.Title, Js(_view.Guid), ct).ConfigureAwait(false);
        if (Answer(raw) is { } answer) return answer;
        // Found, but no answer with the mark (the sim rebuilt the view, or the script throws there after an update): searched for
        // again only after the wait, never at every poll, which would ask every WasmInstrument page while clicks wait behind it.
        _view = null;
        _nextFind = _clock() + FindAgainAfter;
        return null;
    }

    /// <summary>The script, guarded as a click is: in a view whose DU_A350 instrument has another guid it answers "" (no mark), and a
    /// script that throws answers "" too; otherwise <see cref="Mark"/> then the script's own answer.</summary>
    internal static string Js(int guid) =>
        "(function(){var e=null,l=document.querySelectorAll('wasm-instrument');" + A350UnitViews.PickUnitInstrument +
        "if(!e||e.getAttribute('guid')!=='" + guid.ToString(CultureInfo.InvariantCulture) + "')return '';" +
        "try{return '" + Mark + "'+(" + A350CrashWindow.ReadJs + "\n)}catch(x){return ''}})()";

    /// <summary>The script's own answer from what the debugger returned: null without the mark (the debugger's failure, the wrong view,
    /// a script that threw, whose error text the debugger returns as the value).</summary>
    internal static string? Answer(string? raw) =>
        raw is not null && raw.StartsWith(Mark, StringComparison.Ordinal) ? raw[Mark.Length..] : null;
}
