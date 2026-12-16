using Cade.Application.Outbox;
using Cade.Domain.Tasks;

namespace Cade.Application.Tasks;

public sealed record StageResult(TaskState Next, string? Reason, TimeSpan RetryDelay)
{
    // Written with the transition to Next. Not allowed with Queued or Delivering, see TaskPipeline.
    public IReadOnlyList<NewOutboxAction> Actions { get; init; } = [];

    public static StageResult Cancelled { get; } = Retry("attempt cancelled", TimeSpan.Zero);

    public static StageResult To(TaskState next, string? reason = null) => new(next, reason, TimeSpan.Zero);

    public static StageResult Retry(string reason, TimeSpan delay) => new(TaskState.Queued, reason, delay);
}
