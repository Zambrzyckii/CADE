using Cade.Application.Night.Triage;
using Cade.Application.Workspaces;
using Cade.Domain.Jobs;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Application.Runs.Kinds.Triage;

public sealed record TriageRequest(
    TaskSpec Spec, RepositoryId Repository, BranchName BaseBranch, JobKey JobKey, DateOnly Night, TriageInput Triage)
    : RunRequest(Spec, Repository, BaseBranch)
{
    public override JobKey? Job => JobKey;

    public override WorkspaceOrigin? Origin => new WorkspaceOrigin.FromBase();
}
