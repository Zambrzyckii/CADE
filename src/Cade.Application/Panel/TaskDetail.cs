namespace Cade.Application.Panel;

public sealed record TaskDetail(TaskRow Task, string Spec, IReadOnlyList<RunRow> Runs, string? PullRequestText);
