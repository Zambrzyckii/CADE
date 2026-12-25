namespace Cade.Application.Outbox.Dispatch;

public static class OutboxRetryPolicy
{
    private const double BaseSeconds = 10;

    public static TimeSpan? RetryAfter(int attemptsBefore, int maxAttempts) =>
        attemptsBefore + 1 < maxAttempts ? TimeSpan.FromSeconds(BaseSeconds * Math.Pow(2, attemptsBefore)) : null;
}
