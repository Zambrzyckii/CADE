using Cade.Application.Queue.Leases;
using Cade.Application.Workspaces;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Application.Runs.Kinds.Fix;

public sealed record ContinueRequest(
    TaskSpec Spec, RepositoryId Repository, BranchName BaseBranch, Lease Lease, ContinueInput Continue, int Round)
    : RunRequest(Spec, Repository, BaseBranch)
{
    public override int? Attempt => Lease.Attempt;

    public override int Sequence => Round;

    public override WorkspaceOrigin? Origin => new WorkspaceOrigin.FromBranch(Continue.LastPushed);
}
