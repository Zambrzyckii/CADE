using Cade.Application.Outbox.Dispatch;

namespace Cade.Tests.Application.Outbox.Dispatch;

public sealed class OutboxRetryPolicyTests
{
    [Theory]
    [InlineData(0, 10)]
    [InlineData(1, 20)]
    [InlineData(2, 40)]
    [InlineData(3, 80)]
    public void Backoff_doubles_from_ten_seconds(int attemptsBefore, int seconds)
    {
        Assert.Equal(TimeSpan.FromSeconds(seconds), OutboxRetryPolicy.RetryAfter(attemptsBefore, 5));
    }

    [Fact]
    public void Fifth_failure_has_no_retry()
    {
        Assert.Null(OutboxRetryPolicy.RetryAfter(4, 5));
    }
}
