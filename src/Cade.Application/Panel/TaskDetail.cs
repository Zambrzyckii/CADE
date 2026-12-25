namespace Cade.Application.Panel;

// Runs holds every run of the task, the oldest first.
public sealed record TaskDetail(TaskRow Task, string Spec, IReadOnlyList<RunRow> Runs);
