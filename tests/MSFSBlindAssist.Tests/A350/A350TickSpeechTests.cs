using MSFSBlindAssist.Aircraft.A350.Display;
using Xunit;

namespace MSFSBlindAssist.Tests.A350;

// Plan 28 Task 11, ruling R6: what a display tick says is collected and spoken at its end, the interrupting line first, so an
// interrupt never cancels a line queued ahead of it in the same tick.
public class A350TickSpeechTests
{
    private static (A350TickSpeech Tick, List<(bool Now, string Line)> Log) Make()
    {
        var log = new List<(bool Now, string Line)>();
        return (new A350TickSpeech(l => log.Add((false, l)), l => log.Add((true, l))), log);
    }

    [Fact]
    // Final review M5: the tick's red lines come first, the first interrupting and the others queued right behind it, then the
    // rest in the order said.
    public void Flush_says_the_red_lines_first_then_the_rest_in_order()
    {
        var (tick, log) = Make();
        tick.Say("FMA engagement: 1 FD 2, white");
        tick.Say("HYD G SYS LO PR, amber");
        tick.SayNow("PULL UP, red");
        tick.Say("DH, amber");
        tick.SayNow("ENG 1 FIRE, red");
        Assert.Empty(log);   // nothing before the tick's end
        tick.Flush();
        Assert.Equal(new[]
        {
            (true, "PULL UP, red"),
            (false, "ENG 1 FIRE, red"),   // a later red line is queued right behind the interrupt
            (false, "FMA engagement: 1 FD 2, white"),
            (false, "HYD G SYS LO PR, amber"),
            (false, "DH, amber"),
        }, log);
    }

    [Fact]
    public void Flush_with_nothing_says_nothing()
    {
        var (tick, log) = Make();
        tick.Flush();
        Assert.Empty(log);
        tick.Say("DH, amber");
        tick.Flush();
        Assert.Equal(new[] { (false, "DH, amber") }, log);   // no interrupt in the tick: queued only
    }

    [Fact]
    public void A_flush_empties_the_batch()
    {
        var (tick, log) = Make();
        tick.SayNow("PULL UP, red");
        tick.Say("DH, amber");
        tick.Flush();
        log.Clear();
        tick.Flush();
        Assert.Empty(log);
        tick.SayNow("ATT, red");
        tick.Flush();
        Assert.Equal(new[] { (true, "ATT, red") }, log);   // the next tick's first interrupt is its own
    }
}
