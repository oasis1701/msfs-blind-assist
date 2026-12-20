using System.Collections.Generic;
using System.Threading.Tasks;
using MSFSBlindAssist.Aircraft.Citation680;
using Xunit;

namespace MSFSBlindAssist.Tests.FirstOfficer.C680;

/// <summary>
/// A First Officer avionics setting (the radar, the traffic mode) is done only once the MFD view took it: no answer, or a
/// send still queued behind the view's listener, is a failed step, never a quiet success (FOC-1).
/// </summary>
public class C680AvionicsSettingsTests
{
    private static Task<bool> Send(params string[] answers)
    {
        var queue = new Queue<string>(answers);
        return C680AvionicsSettings.SendAndConfirmAsync(_ => Task.FromResult(queue.Count > 1 ? queue.Dequeue() : queue.Peek()), "script",
            _ => Task.CompletedTask);
    }

    [Fact]
    public async Task Sent_is_done() => Assert.True(await Send("sent"));

    [Fact]
    public async Task No_answer_is_not_sent() => Assert.False(await Send(""));

    [Fact]
    public async Task A_queued_send_is_done_once_the_queue_went_out() => Assert.True(await Send("queued", "queued", "\"sent\""));

    [Fact]
    public async Task A_queue_that_never_goes_out_is_not_sent() => Assert.False(await Send("queued"));

    [Theory]
    [InlineData("Off", 0)]
    [InlineData("Standby", 1)]
    [InlineData("Weather", 2)]
    public void Each_radar_mode_is_its_index(string mode, int index)
        => Assert.Equal(index, C680AvionicsSettings.RadarIndex(mode));

    [Fact]
    public void Traffic_auto_is_its_index() => Assert.Equal("Auto", C680AvionicsSettings.TrafficModes[C680AvionicsSettings.TrafficAutoIndex]);
}
