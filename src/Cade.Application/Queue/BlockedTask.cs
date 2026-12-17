using Cade.Domain.Tasks;

namespace Cade.Application.Queue;

public sealed record BlockedTask(TaskId Id, TaskId Dependency);
