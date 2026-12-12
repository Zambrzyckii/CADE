using Cade.Domain.Runs;
using Cade.Domain.Tasks;

namespace Cade.Tests.Domain;

public sealed class RunIdTests
{
    [Fact]
    public void Run_id_is_task_id_and_utc_timestamp()
    {
        var startedAt = new DateTimeOffset(2026, 12, 10, 10, 9, 10, TimeSpan.FromHours(2));

        Assert.Equal("t1-20261210080910", RunId.For(TaskId.Parse("t1"), startedAt).Value);
    }
}
