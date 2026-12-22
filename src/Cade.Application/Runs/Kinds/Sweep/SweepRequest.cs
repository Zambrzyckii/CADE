using Cade.Application.Workspaces;
using Cade.Domain.Jobs;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Application.Runs.Kinds.Sweep;

public sealed record SweepRequest(
    TaskSpec Spec, RepositoryId Repository, BranchName BaseBranch, JobKey JobKey, DateOnly Night)
    : RunRequest(Spec, Repository, BaseBranch)
{
    public override JobKey? Job => JobKey;

    public override WorkspaceOrigin? Origin => new WorkspaceOrigin.FromBase();
}
