namespace Cade.Application.Panel;

/// <summary>Runs holds every run of the task, the oldest first.</summary>
public sealed record TaskDetail(TaskRow Task, string Spec, IReadOnlyList<RunRow> Runs);
