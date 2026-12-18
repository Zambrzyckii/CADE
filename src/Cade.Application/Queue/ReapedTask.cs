using Cade.Domain.Tasks;

namespace Cade.Application.Queue;

public sealed record ReapedTask(TaskKey Key, TaskState State);
