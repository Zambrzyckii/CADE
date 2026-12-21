using Cade.Application.Workspaces;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Application.Runs;

public sealed record ImplementRequest(TaskSpec Spec, RepositoryId Repository, BranchName BaseBranch)
    : RunRequest(Spec, Repository, BaseBranch)
{
    public override WorkspaceOrigin? Origin => new WorkspaceOrigin.FromBase();
}
