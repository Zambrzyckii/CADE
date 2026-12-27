using Cade.Domain.Tasks.Lifecycle;

namespace Cade.Application.Panel.Statistics;

public sealed record StageFact(TaskState State, DateTimeOffset StartedAt, TimeSpan Duration);
