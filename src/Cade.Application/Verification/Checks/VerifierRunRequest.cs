using Cade.Domain.Repositories;
using Cade.Domain.Tasks;
using Cade.Domain.Workspaces;

namespace Cade.Application.Verification.Checks;

public sealed record VerifierRunRequest(
    TaskSpec Spec,
    Workspace Source,
    CommitId Commit,
    ProjectVerification Project,
    IReadOnlyList<SidecarDefinition> Sidecars,
    int Sequence);
