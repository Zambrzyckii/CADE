using Cade.Application.Queue.Leases;
using Cade.Application.Workspaces;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Application.Runs.Kinds.Review;

public sealed record ReviewRequest(
    TaskSpec Spec, RepositoryId Repository, BranchName BaseBranch, Lease Lease, ReviewInput Review, int Round)
    : RunRequest(Spec, Repository, BaseBranch)
{
    public override int? Attempt => Lease.Attempt;

    public override int Sequence => Round;

    public override WorkspaceOrigin? Origin => null;
}
