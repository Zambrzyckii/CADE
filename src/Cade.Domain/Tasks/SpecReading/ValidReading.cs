namespace Cade.Domain.Tasks.SpecReading;

internal sealed record ValidReading(TaskTitle Title, TaskKind Kind, TaskId? Parent, IReadOnlyList<TaskId> DependsOn) : Reading;
