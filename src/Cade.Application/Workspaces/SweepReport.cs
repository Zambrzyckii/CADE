namespace Cade.Application.Workspaces;

public sealed record SweepReport(int WorkspacesArchived, int GitDirectoriesRemoved, IReadOnlyList<string> Failures);
