namespace MSFSBlindAssist.Aircraft.DA40;

/// <summary>What one ECU's part of the NG's ECU test came to.</summary>
internal enum EcuTestOutcome { NotRun, Running, Pass, Fail }

/// <summary>
/// The result of the NG's ECU test, one per ECU, told from the test's stage and each ECU's fault.
///
/// ⚠️ Never from <c>L:FADEC_ECUTEST_FAIL_A/B:1</c>, whatever they are called: the model holds both at
/// 1 from the first stage to the last of every healthy test, clears both when it completes, and
/// clears both when it is let go or never started (Logic 14, 136, 1027). So they read "Fail" all
/// the way through a good test and "Pass" for one that was never run, and never carry a result.
///
/// What the model does have: the stage reaches Complete only once BOTH ECUs have pulled the
/// propeller down on their own governor, so Complete is a pass for both; and an ECU that does not
/// raises its fault, which aborts the test (the stage drops to 0). A test let go early drops to 0
/// too, with no fault, and is no result.
/// </summary>
internal sealed class DA40EcuTestResult
{
    /// <summary>The model's stage when the test has finished.</summary>
    internal const double CompleteStage = 10;

    /// <summary>
    /// How long after the stage drops back a fault still belongs to that test. The stage and the
    /// faults ride one 1 Hz batch, in either order, so it outlasts a batch period.
    /// </summary>
    internal const int FaultGraceMs = 2500;

    private bool _known, _running;
    private long _endedAt = long.MinValue;
    private readonly bool[] _fault = new bool[2];
    private readonly bool[] _failureSaid = new bool[2];

    public EcuTestOutcome A { get; private set; }
    public EcuTestOutcome B { get; private set; }

    /// <summary>The stage as delivered. True once, when a test just completed.</summary>
    public bool NoteStage(double stage, long now)
    {
        bool first = !_known;
        _known = true;

        if (stage >= CompleteStage)
        {
            bool completed = _running && !first;
            _running = false;
            _endedAt = long.MinValue;
            A = B = EcuTestOutcome.Pass;
            _failureSaid[0] = _failureSaid[1] = false;
            return completed;
        }

        if (stage > 0)
        {
            if (!_running) A = B = EcuTestOutcome.Running;
            _running = true;
            return false;
        }

        if (_running)
        {
            // Short of Complete: let go, or an ECU failed, which its fault says.
            _running = false;
            _endedAt = now;
            A = _fault[0] ? EcuTestOutcome.Fail : EcuTestOutcome.NotRun;
            B = _fault[1] ? EcuTestOutcome.Fail : EcuTestOutcome.NotRun;
        }
        return false;
    }

    /// <summary>An ECU's fault as delivered (0 A, 1 B). During a test, or just after one stopped
    /// short, it is that test's failure.</summary>
    public void NoteFault(int ecu, bool faulted, long now)
    {
        bool rose = faulted && !_fault[ecu];
        _fault[ecu] = faulted;
        if (!rose) return;
        if (!_running && (_endedAt == long.MinValue || now - _endedAt > FaultGraceMs)) return;
        if (ecu == 0) A = EcuTestOutcome.Fail; else B = EcuTestOutcome.Fail;
    }

    /// <summary>
    /// Whether this ECU's failure is still to be said. Once: with the button held on, the model
    /// starts the test again when the fault clears and fails it again. A completed test or a new
    /// press (<see cref="NewPress"/>) makes the next one news.
    /// </summary>
    public bool TakeFailure(int ecu)
    {
        if ((ecu == 0 ? A : B) != EcuTestOutcome.Fail || _failureSaid[ecu]) return false;
        return _failureSaid[ecu] = true;
    }

    public void NewPress() => _failureSaid[0] = _failureSaid[1] = false;

    /// <summary>A flight loaded or the sim came back: nothing is known of any test.</summary>
    public void Reset()
    {
        _known = _running = false;
        _endedAt = long.MinValue;
        Array.Clear(_fault);
        Array.Clear(_failureSaid);
        A = B = EcuTestOutcome.NotRun;
    }

    public static string Describe(EcuTestOutcome outcome) => outcome switch
    {
        EcuTestOutcome.Running => "Test running",
        EcuTestOutcome.Pass => "Pass",
        EcuTestOutcome.Fail => "Fail",
        _ => "Not run"
    };

    /// <summary>
    /// What a completed test says, in one sentence: the end of the test and both results, less what
    /// the pilot muted. Null when all of it is.
    /// </summary>
    public static string? CompletedText(bool sayComplete, bool sayA, bool sayB)
    {
        var parts = new List<string>();
        if (sayA) parts.Add("ECU A pass");
        if (sayB) parts.Add("ECU B pass");
        if (!sayComplete && parts.Count == 0) return null;
        return string.Join(", ", parts.Prepend(sayComplete ? "ECU test complete" : "ECU test"));
    }
}
