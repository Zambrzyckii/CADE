using Cade.Domain.Tasks;

namespace Cade.Application.Queue;

public sealed record BlockedTask(TaskId Task, TaskId Dependency);
