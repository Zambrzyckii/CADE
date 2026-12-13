using Cade.Domain.Repositories;
using Cade.Domain.Tasks;
using Cade.Domain.Workspaces;

namespace Cade.Application.Verification;

public sealed record VerifierRunRequest(
    TaskSpec Task,
    Workspace Head,
    CommitId Commit,
    ProjectVerification Project,
    IReadOnlyList<SidecarDefinition> Sidecars,
    int Sequence);
