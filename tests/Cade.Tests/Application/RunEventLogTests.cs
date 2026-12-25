using Cade.Application.Panel;
using Cade.Application.Runs.Events;
using Cade.Domain.Runs;

namespace Cade.Tests.Application;

public sealed class RunEventLogTests
{
    private static readonly RunId Run = RunId.Parse("a-20261224101500");

    [Fact]
    public async Task A_follower_gets_the_past_and_then_the_new()
    {
        using var deadline = Deadline();
        var log = new RunEventLog();
        Append(log, 1, 2, 3);

        await using var follower = log.FollowAsync(Run, deadline.Token).GetAsyncEnumerator(deadline.Token);
        var first = await ReadAsync(follower, count: 1);
        Append(log, 3, 4, 5);
        var rest = await ReadAsync(follower, count: 4);

        Assert.Equal([1, 2, 3, 4, 5], [.. first, .. rest]);
    }

    [Fact]
    public async Task A_slow_follower_is_cut_off_and_the_log_goes_on()
    {
        using var deadline = Deadline();
        var log = new RunEventLog();
        Append(log, 1);

        await using var follower = log.FollowAsync(Run, deadline.Token).GetAsyncEnumerator(deadline.Token);
        await ReadAsync(follower, count: 1);
        const int Newer = RunEventLog.FollowerBacklog + 10;
        Append(log, [.. Enumerable.Range(2, Newer)]);
        var rest = await ReadAsync(follower, count: int.MaxValue);

        Assert.Equal(Newer + 1, log.EventsOf(Run).Count);
        Assert.Equal(Enumerable.Range(2, RunEventLog.FollowerBacklog), rest);
    }

    /// <summary>Cancels after a time, because a follower that is never ended would hang the test.</summary>
    private static CancellationTokenSource Deadline()
    {
        var deadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(10));
        return deadline;
    }

    private static void Append(RunEventLog log, params int[] numbers)
    {
        foreach (var number in numbers)
        {
            var content = new RunEventContent.Said("x");
            log.Append(new RunEvent(Run, number, DateTimeOffset.UnixEpoch, TraceParent: null, content));
        }
    }

    private static async Task<List<int>> ReadAsync(IAsyncEnumerator<RunEvent> follower, int count)
    {
        var numbers = new List<int>();
        while (numbers.Count < count && await follower.MoveNextAsync())
        {
            numbers.Add(follower.Current.Sequence);
        }

        return numbers;
    }
}
