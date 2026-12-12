using Cade.Domain.Tasks;

namespace Cade.Application.Queue;

public sealed record RetryResult(bool Requeued, TaskState? State);
