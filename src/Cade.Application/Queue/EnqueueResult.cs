using Cade.Domain.Tasks;
using Cade.Domain.Tasks.Lifecycle;

namespace Cade.Application.Queue;

public sealed record EnqueueResult(TaskKey Key, bool Created, TaskState State);
