using Cade.Domain.Tasks;
using Cade.Domain.Tasks.Lifecycle;

namespace Cade.Application.Queue.Recovery;

public sealed record ReapedTask(TaskKey Key, TaskState State);
