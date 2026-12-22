using Cade.Application.Workspaces;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Application.Runs;

public sealed record ReviewRequest(TaskSpec Spec, RepositoryId Repository, BranchName BaseBranch, ReviewInput Review, int Round)
    : RunRequest(Spec, Repository, BaseBranch)
{
    public override int Sequence => Round;

    public override WorkspaceOrigin? Origin => null;
}
