namespace Cade.Application.Queue;

public sealed record SweepReport(int WorkspacesArchived, int GitDirectoriesRemoved, IReadOnlyList<string> Failures);
