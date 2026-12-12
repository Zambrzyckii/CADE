using Cade.Domain.Tasks;

namespace Cade.Application.Queue;

public sealed record EnqueueResult(long TaskId, bool Created, TaskState State);
