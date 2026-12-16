using Cade.Domain.Repositories;
using Cade.Domain.Runs;
using Cade.Domain.Workspaces;

namespace Cade.Application.Runs;

public sealed record RunReport(
    RunOutcome Outcome, RunRecord Record, string? RecordLocation, Workspace? Workspace, CommitId? Commit,
    ArchiveResult? ArchiveResult)
{
    // The reason when the branch of a continued pull request was refused. A retry cannot change it.
    public string? WorkspaceRefusal { get; init; }
}
