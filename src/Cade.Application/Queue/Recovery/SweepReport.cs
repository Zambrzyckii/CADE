namespace Cade.Application.Queue.Recovery;

public sealed record SweepReport(int WorkspacesArchived, int GitDirectoriesRemoved, IReadOnlyList<string> Failures);
