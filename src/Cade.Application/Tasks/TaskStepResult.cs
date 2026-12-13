using Cade.Domain.Tasks;

namespace Cade.Application.Tasks;

public sealed record TaskStepResult(TaskState Next, string? Reason, TimeSpan RetryDelay)
{
    public static TaskStepResult Cancelled { get; } = Retry("attempt cancelled", TimeSpan.Zero);

    public static TaskStepResult To(TaskState next, string? reason = null) => new(next, reason, TimeSpan.Zero);

    public static TaskStepResult Retry(string reason, TimeSpan delay) => new(TaskState.Queued, reason, delay);
}
