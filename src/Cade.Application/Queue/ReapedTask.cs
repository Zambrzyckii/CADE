using Cade.Domain.Tasks;

namespace Cade.Application.Queue;

public sealed record ReapedTask(long TaskId, TaskState State);
