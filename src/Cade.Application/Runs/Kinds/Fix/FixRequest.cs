using Cade.Application.Queue.Leases;
using Cade.Application.Workspaces;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Application.Runs.Kinds.Fix;

public sealed record FixRequest(
    TaskSpec Spec, RepositoryId Repository, BranchName BaseBranch, Lease Lease, FixInput Fix, int Round)
    : RunRequest(Spec, Repository, BaseBranch)
{
    public override int? Attempt => Lease.Attempt;

    public override int Sequence => Round;

    public override WorkspaceOrigin? Origin => new WorkspaceOrigin.FromWorkspace(Fix.Source, Fix.Commit);
}
