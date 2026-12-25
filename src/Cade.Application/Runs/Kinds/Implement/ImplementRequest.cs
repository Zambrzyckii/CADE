using Cade.Application.Queue.Leases;
using Cade.Application.Workspaces;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Application.Runs.Kinds.Implement;

public sealed record ImplementRequest(TaskSpec Spec, RepositoryId Repository, BranchName BaseBranch, Lease Lease)
    : RunRequest(Spec, Repository, BaseBranch)
{
    public override int? Attempt => Lease.Attempt;

    public override WorkspaceOrigin? Origin => new WorkspaceOrigin.FromBase();
}
