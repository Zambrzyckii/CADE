using Cade.Application.Workspaces;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Application.Runs;

public sealed record ContinueRequest(
    TaskSpec Spec, RepositoryId Repository, BranchName BaseBranch, ContinueInput Continue, int Round)
    : RunRequest(Spec, Repository, BaseBranch)
{
    public override int Sequence => Round;

    public override WorkspaceOrigin? Origin => new WorkspaceOrigin.FromBranch(Continue.LastPushed);
}
