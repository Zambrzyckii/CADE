using Cade.Application.Outbox;
using Cade.Domain.Tasks;

namespace Cade.Application.Tasks;

public sealed record TaskStepResult(TaskState Next, string? Reason, TimeSpan RetryDelay)
{
    // Written with the transition to Next. Not allowed with Queued or Delivering, see TaskPipeline.
    public IReadOnlyList<NewOutboxAction> Actions { get; init; } = [];

    public static TaskStepResult Cancelled { get; } = Retry("attempt cancelled", TimeSpan.Zero);

    public static TaskStepResult To(TaskState next, string? reason = null) => new(next, reason, TimeSpan.Zero);

    public static TaskStepResult Retry(string reason, TimeSpan delay) => new(TaskState.Queued, reason, delay);
}
