using Cade.Domain.Tasks;

namespace Cade.Application.Queue;

public sealed record EnqueueResult(TaskKey Key, bool Created, TaskState State);
