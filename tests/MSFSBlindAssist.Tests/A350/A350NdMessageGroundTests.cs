using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.Aircraft.A350.Display;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>
/// The owner, 2026-11-26 ("Yes, quiet on ground"): the ND's messages stay quiet while the aircraft is on the ground. Measured on the stand:
/// four "ND message gone" lines beside "IRS aligned" as the IRS aligned, five lines, two red and interrupting, as the ADIRS went off. On
/// the ground every change is taken silently; in the air they are said as before; what stands at liftoff is a silent baseline. The clock
/// is the test's: each read half a second after the one before.
/// </summary>
public class A350NdMessageGroundTests
{
    private static readonly (string, string)[] None = Array.Empty<(string, string)>();
    private static readonly (string, string)[] Four =
    {
        ("HDG", "red"), ("MAP NOT AVAIL", "red"), ("TCAS", "amber"), ("NAV PRIMARY LOST", "amber"),
    };
    private static readonly (string, string)[] Two = { ("TCAS", "amber"), ("NAV ACCUR DOWNGRADED", "amber") };

    private const int ReadMs = 500;
    private long _now = 1_000_000;
    private readonly A350NdMessageCallout _c = new();

    private List<(string Said, bool Red)> For(int ms, (string, string)[] drawn, bool onGround)
    {
        var said = new List<(string, bool)>();
        for (int t = 0; t < ms; t += ReadMs)
        {
            _now += ReadMs;
            said.AddRange(_c.Observe(drawn, settling: false, _now, mode: null, onGround: onGround));
        }
        return said;
    }

    [Fact]
    public void On_the_ground_flags_that_appear_flash_and_go_say_nothing()
    {
        Assert.Empty(For(2000, None, onGround: true));
        var said = For(60000, Four, onGround: true);     // they appear and stand a minute (the stand before alignment)
        for (int i = 0; i < 4; i++)                       // HDG flashes
        {
            said.AddRange(For(1500, Four.Skip(1).ToArray(), onGround: true));
            said.AddRange(For(1500, Four, onGround: true));
        }
        said.AddRange(For(20000, None, onGround: true)); // the IRS aligns: all four go
        said.AddRange(For(3000, Four.Take(2).ToArray(), onGround: true));   // the ADIRS off: two red ones back
        Assert.Empty(said);                               // nothing at all, so nothing through speakNow either
    }

    [Fact]
    public void Two_messages_standing_at_liftoff_say_nothing()
    {
        Assert.Empty(For(2000, None, onGround: true));
        Assert.Empty(For(10000, Two, onGround: true));
        Assert.Empty(For(20000, Two, onGround: false));
    }

    [Fact]
    public void A_red_message_10_seconds_after_liftoff_is_said_red()
    {
        Assert.Empty(For(2000, None, onGround: true));
        Assert.Empty(For(10000, None, onGround: false));
        Assert.Equal(new[] { ("ND message: HDG, red", true) }, For(2000, Four.Take(1).ToArray(), onGround: false));
    }

    [Fact]
    public void A_message_said_in_the_air_that_goes_after_touchdown_says_nothing()
    {
        Assert.Empty(For(2000, None, onGround: false));
        Assert.Equal(new[] { ("ND message: TCAS, amber", false), ("ND message: NAV ACCUR DOWNGRADED, amber", false) },
            For(2000, Two, onGround: false));
        Assert.Empty(For(5000, Two, onGround: true));     // touchdown
        Assert.Empty(For(20000, None, onGround: true));   // gone on the ground
        Assert.Empty(For(20000, None, onGround: false));  // and not said gone later in the air either
    }

    // Review fix round 1 (Minor 2): a message taken on the ground was never heard, so its going is silent whatever its age, in the air
    // too: a lone "gone" would have no antecedent. Drawn again after it went, it is a new message like any other.
    [Fact]
    public void A_message_that_stood_through_the_ground_for_minutes_goes_silently_in_the_air()
    {
        Assert.Empty(For(2000, None, onGround: true));
        Assert.Empty(For(180000, Two, onGround: true));
        Assert.Empty(For(10000, Two, onGround: false));
        Assert.Empty(For(10000, Two.Take(1).ToArray(), onGround: false));
        Assert.Equal(new[] { ("ND message: NAV ACCUR DOWNGRADED, amber", false) }, For(2000, Two, onGround: false));
    }

    // The 30 s rule stays for a message taken silently in the air: standing longer, its going is said.
    [Fact]
    public void A_message_taken_silently_in_the_air_and_standing_past_30_s_is_said_gone()
    {
        Assert.Empty(For(2000, Two, onGround: false));    // the baseline, in the air
        Assert.Empty(For(31000, Two, onGround: false));
        Assert.Equal(new[] { ("ND message gone: NAV ACCUR DOWNGRADED", false) }, For(6000, Two.Take(1).ToArray(), onGround: false));
    }

    // Minor 3: a message gone in the air, then touchdown inside its 5 s hold: nothing said, not even late.
    [Fact]
    public void A_touchdown_inside_a_gone_hold_says_nothing()
    {
        Assert.Empty(For(2000, None, onGround: false));
        For(2000, Two, onGround: false);                   // said in the air
        Assert.Empty(For(2000, Two.Take(1).ToArray(), onGround: false));   // gone 2 s, its hold still running
        Assert.Empty(For(10000, Two.Take(1).ToArray(), onGround: true));   // touchdown
        Assert.Empty(For(10000, Two.Take(1).ToArray(), onGround: false));  // a touch-and-go: still nothing
    }

    // A bounce: the ground for 2 s with a message up throughout, then a real new message in the air is said.
    [Fact]
    public void A_bounce_then_a_new_message_in_the_air_is_said()
    {
        Assert.Empty(For(2000, None, onGround: false));
        For(2000, Two.Take(1).ToArray(), onGround: false);
        Assert.Empty(For(2000, Two.Take(1).ToArray(), onGround: true));
        Assert.Empty(For(3000, Two.Take(1).ToArray(), onGround: false));
        Assert.Equal(new[] { ("ND message: NAV ACCUR DOWNGRADED, amber", false) }, For(2000, Two, onGround: false));
    }

    // ---- The definition: the ground the next-waypoint call-out in the same observer uses ----

    /// <summary>The captain's ND's own capture while the IRS aligns (2.0.0, plan v2-04 Task 5).</summary>
    private static A350DrawCapture Aligning() => A350Fixtures.OwnOf("v2_pfd_cpt_aligning.json", "ND")!;

    private static A350DrawCapture Quiet()
    {
        var cap = Aligning();
        return cap with { Texts = cap.Texts.Where(t => t.ColourName is not ("red" or "amber")).ToList() };
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_definition_is_quiet_on_the_ground_and_speaks_in_the_air(bool onGround)
    {
        long clock = 1_000_000;
        var def = new IniBuildsA350Definition { Clock = () => clock };
        def.ProcessSimVarUpdate("SIM_ON_GROUND", onGround ? 1 : 0, new SpeechCapture());
        var queued = new List<string>();
        var now = new List<string>();
        var aligning = Aligning();
        foreach (var cap in new[] { Quiet(), Quiet(), aligning, aligning, aligning })
        {
            clock += ReadMs;
            def.ObserveCaptainNd(cap, DateTime.UtcNow, settling: false, _ => false, queued.Add, now.Add);
        }
        if (onGround)
        {
            Assert.Empty(queued);
            Assert.Empty(now);
        }
        else
        {
            Assert.Equal(new[] { "ND message: HDG, red", "ND message: MAP NOT AVAIL, red" }, now);
            Assert.Equal(new[] { "ND message: TCAS, amber", "ND message: NAV ACCUR DOWNGRADED, amber" }, queued);
        }
    }
}
