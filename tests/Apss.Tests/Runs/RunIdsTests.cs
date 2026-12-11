using Apss.Worker.Runs;

namespace Apss.Tests.Runs;

public sealed class RunIdsTests
{
    [Fact]
    public void Run_id_is_task_id_and_utc_timestamp()
    {
        var clock = new FixedClock(new DateTimeOffset(2026, 12, 10, 8, 9, 10, TimeSpan.Zero));

        Assert.Equal("t1-20261210080910", RunIds.Create("t1", clock));
    }
}
