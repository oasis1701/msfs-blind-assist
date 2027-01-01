using System.Text.RegularExpressions;
using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>
/// Plan v2-02 task 5, fix round 1: a stepped ND knob's run while it is in flight. The state reads are held open by the test, so the
/// run's moments (first read, steps sent, next read) are the test's to order, and the aircraft's deliveries go through the real
/// <see cref="IniBuildsA350Definition.ProcessSimVarUpdate"/>.
/// </summary>
public class A350SteppedRunTests
{
    private const string ModeLeft = "A350_EFIS_MODE_LEFT";

    private long _now = 100_000;
    private readonly List<string> _sent = new();
    private readonly List<TaskCompletionSource<double?>> _reads = new();
    private readonly SpeechCapture _speech = new();
    private readonly IniBuildsA350Definition _def;
    private readonly SimConnectManager _sim = new(IntPtr.Zero);
    private int _answered;

    public A350SteppedRunTests()
    {
        _def = new IniBuildsA350Definition
        {
            Clock = () => _now,
            CanLand = _ => true,
            ReRead = (_, _) => { },
            Delay = _ => Task.CompletedTask,
            Send = (_, rpn) => _sent.Add(rpn),
            Cached = (_, key) => key == _def!.KeyForInput("INI_EFIS_L_AVAIL") || key == _def.KeyForInput("INI_FMS_SELECTOR") ? 1 : null,
            ReadFresh = (_, _, _) =>
            {
                var read = new TaskCompletionSource<double?>();
                _reads.Add(read);
                return read.Task;
            },
        };
        _def.Attach(_sim);
    }

    private void Pick(double position) => _def.HandleUIVariableSet(ModeLeft, position, _def.GetVariables()[ModeLeft], _sim, _speech);

    /// <summary>The oldest read nobody has answered yet, answered with the knob's position.</summary>
    private void Answer(double position) => _reads[_answered++].SetResult(position);

    private static int Events(string rpn) => Regex.Matches(rpn, @"\(>B:").Count;

    [Fact]
    public void The_same_pick_again_while_its_run_goes_starts_nothing_and_sends_nothing()
    {
        Pick(3);
        Assert.Single(_reads);   // the run's first read, still out
        // The ND window's re-press (and any second press of the pick): the run is the answer, reported as sent, nothing begun.
        Pick(3);
        Assert.Single(_reads);
        Assert.Empty(_sent);

        Answer(0);   // the knob stands at 0: three steps up, in one string
        Assert.Equal(new[] { 3 }, _sent.Select(Events));
        Assert.Equal(2, _reads.Count);   // the run reads again, on a later update
        Pick(3);     // still its run
        Assert.Equal(2, _reads.Count);

        Answer(3);   // reached
        Assert.Single(_sent);
        Assert.Empty(_speech.All);

        // Once the run is over a pick is a pick: the knob has since been turned away, and the same target runs again.
        Pick(3);
        Assert.Equal(3, _reads.Count);
    }

    [Fact]
    public void A_pick_of_another_position_while_a_run_goes_supersedes_it()
    {
        Pick(3);
        Pick(2);   // another target: a run of its own, the first one's is dropped
        Assert.Equal(2, _reads.Count);

        Answer(0);   // the first run's read: superseded, sends nothing
        Assert.Empty(_sent);
        Answer(0);   // the second run's read
        Assert.Equal(new[] { 2 }, _sent.Select(Events));
        Assert.Empty(_speech.All);
    }

    [Fact]
    public void A_knobs_positions_on_the_way_are_never_spoken_and_the_one_it_stops_at_is_said_once()
    {
        Pick(3);
        Answer(0);
        // The aircraft's own updates of the row arrive while the run goes: each is the pick's way there, consumed, never said.
        foreach (double onTheWay in new double[] { 1, 2, 3 })
            Assert.True(_def.ProcessSimVarUpdate(ModeLeft, onTheWay, _speech));
        Assert.Empty(_speech.All);

        Answer(3);   // the run ends on the pick: nothing said
        // Its own echo, a batch period later, is quiet too.
        _now += 1000;
        Assert.True(_def.ProcessSimVarUpdate(ModeLeft, 3, _speech));
        Assert.Empty(_speech.All);

        // A change after that is the aircraft's or the pilot's own, and goes to MainForm's announce like any change elsewhere.
        _now += 2000;
        Assert.False(_def.ProcessSimVarUpdate(ModeLeft, 1, _speech));

        // A run that ends short says where, once, and still says nothing of the positions it passed.
        Pick(3);
        Assert.False(_reads.Count == _answered);
        while (_answered < _reads.Count)
        {
            Assert.True(_def.ProcessSimVarUpdate(ModeLeft, 1, _speech));
            Answer(1);   // held at VOR: the steps are spent without reaching 3
        }
        Assert.Equal(new[] { "ND mode stopped at Rose VOR" }, _speech.All);
    }
}
