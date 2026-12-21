using System.Collections.Concurrent;

namespace MSFSBlindAssist.Accessibility;

/// <summary>
/// Runs every call to a set of screen reader backends on one thread of its own: starting them (Prism's context),
/// connecting to a reader, and each Speak, Braille and close of a connection.
///
/// <para>Announcements come from the UI thread and from background timers (the First Officer managers), and
/// <see cref="ScreenReaderOutput"/> shares one connection between them. Prism reaches JAWS over COM, where a call
/// from another thread than the one that made the connection is normally refused; before Prism, Tolk failed
/// silently off the UI thread for the same reason. With one thread the question does not arise, for any reader.
/// The thread is a single-threaded apartment, like the UI thread NVDA and ZDSR were measured on.</para>
///
/// <para>A caller waits for its call and gets its result or its exception, so a reader that refuses a message
/// still moves <see cref="ScreenReaderOutput"/> to the next one. It waits at most <see cref="CallTimeoutMs"/>: a
/// reader that hangs (JAWS's COM call while JAWS is busy) gets a <see cref="TimeoutException"/>, like a refusal, so
/// the message falls through to the next reader or SAPI instead of freezing the UI thread, which waits on the same
/// connection. Until the hung call returns, every later call fails at once. Prism's start is waited for without a
/// limit. The thread is a background thread and lives as long as the process; it ends at once when the backends
/// cannot start.</para>
/// </summary>
internal sealed class SingleThreadScreenReaderBackends : IScreenReaderBackends
{
    /// <summary>How long a caller waits for one call (a connection, a Speak, a Braille, a close) before giving up.</summary>
    internal const int CallTimeoutMs = 2000;

    private readonly BlockingCollection<Action> _work = new();
    private readonly Thread _thread;
    private readonly IScreenReaderBackends _inner;
    private readonly int _callTimeoutMs;
    // A call whose caller gave up and that has not returned yet: the thread is still inside it.
    private volatile Task? _overdue;

    public SingleThreadScreenReaderBackends(Func<IScreenReaderBackends> innerFactory, int callTimeoutMs = CallTimeoutMs)
    {
        _callTimeoutMs = callTimeoutMs;
        _thread = new Thread(Pump) { IsBackground = true, Name = "Screen reader output" };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        try
        {
            _inner = Run(innerFactory, Timeout.Infinite);
            Candidates = Run(() => _inner.Candidates.ToList(), Timeout.Infinite);
        }
        catch
        {
            _work.CompleteAdding();   // nothing will ever be asked of this thread
            throw;
        }
    }

    public IReadOnlyList<ScreenReaderCandidate> Candidates { get; }

    public IScreenReaderBackend? TryCreate(ScreenReaderCandidate candidate) => Run<IScreenReaderBackend?>(() =>
    {
        var reader = _inner.TryCreate(candidate);
        // What the reader can do is read here, once: Prism computes it when the connection is made.
        return reader == null ? null : new OnThread(this, reader, reader.Name, reader.CanSpeak, reader.CanBraille);
    });

    private void Pump()
    {
        foreach (var call in _work.GetConsumingEnumerable()) call();
    }

    private T Run<T>(Func<T> call) => Run(call, _callTimeoutMs);

    private T Run<T>(Func<T> call, int timeoutMs)
    {
        if (Thread.CurrentThread == _thread) return call();
        // Still inside a call that did not return in time: fail at once, rather than each caller waiting in turn.
        if (_overdue is { IsCompleted: false })
            throw new TimeoutException("The screen reader has not answered an earlier call yet");
        var done = new TaskCompletionSource<T>();
        int state = 0;   // 0 running, 1 answered, 2 the caller gave up
        _work.Add(() =>
        {
            try
            {
                T result = call();
                // Answered after the caller gave up: a connection made too late is closed here, never left open.
                if (Interlocked.CompareExchange(ref state, 1, 0) == 2 && result is IDisposable late) late.Dispose();
                done.SetResult(result);
            }
            catch (Exception ex)
            {
                Interlocked.CompareExchange(ref state, 1, 0);
                done.SetException(ex);
            }
        });
        bool answered;
        try { answered = done.Task.Wait(timeoutMs); }
        catch (AggregateException) { answered = true; }   // the call threw: GetResult below rethrows its own exception
        if (!answered && Interlocked.CompareExchange(ref state, 2, 0) == 0)
        {
            _overdue = done.Task;
            throw new TimeoutException($"The screen reader did not answer within {timeoutMs} ms");
        }
        return done.Task.GetAwaiter().GetResult();   // rethrows the call's own exception
    }

    private void Run(Action call) => Run<bool>(() => { call(); return true; });

    private sealed class OnThread : IScreenReaderBackend
    {
        private readonly SingleThreadScreenReaderBackends _owner;
        private readonly IScreenReaderBackend _reader;

        public OnThread(SingleThreadScreenReaderBackends owner, IScreenReaderBackend reader, string name, bool canSpeak, bool canBraille)
        {
            _owner = owner;
            _reader = reader;
            Name = name;
            CanSpeak = canSpeak;
            CanBraille = canBraille;
        }

        public string Name { get; }
        public bool CanSpeak { get; }
        public bool CanBraille { get; }
        public void Speak(string text, bool interrupt) => _owner.Run(() => _reader.Speak(text, interrupt));
        public void Braille(string text) => _owner.Run(() => _reader.Braille(text));
        public void Dispose() => _owner.Run(() => _reader.Dispose());
    }
}
