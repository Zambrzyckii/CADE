using Cade.Application.Policy;
using Cade.Application.Ports;
using Cade.Application.Prompts;
using Cade.Application.Sandbox.Mounts;
using Cade.Application.Verification;
using Cade.Domain.Harness;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;

namespace Cade.Tests.Application.Delivery;

internal sealed class PolicyHarness(params long[] reviewers) : IHarness
{
    public HarnessLocation Location => throw new NotSupportedException();

    public ProjectName? ProjectOf(RepositoryId repository) => throw new NotSupportedException();

    public HarnessVersion ReadVersion() => throw new NotSupportedException();

    public PromptTemplate ReadPromptTemplate(PromptKind kind) => throw new NotSupportedException();

    public ProjectInstructions ReadProjectInstructions(RepositoryId repository) => throw new NotSupportedException();

    public string ReadSkill(RepositoryId repository, RunKind kind) => throw new NotSupportedException();

    public string? FindSkill(RepositoryId repository, RunKind kind) => throw new NotSupportedException();

    public VerificationRules ReadVerification(RepositoryId repository) => throw new NotSupportedException();

    public IReadOnlyList<SidecarDefinition> ReadSidecars(RepositoryId repository) => throw new NotSupportedException();

    public ProjectPolicy ReadPolicy(RepositoryId repository) => new([], [], "code", reviewers, SelfStartGate.Default);
}
