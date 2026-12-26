using Cade.Application.Policy;
using Cade.Application.Ports;
using Cade.Application.Prompts;
using Cade.Application.Sandbox.Mounts;
using Cade.Application.Verification;
using Cade.Domain.Harness;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;

namespace Cade.Tests.Application.Intake.IntakeJobs;

internal sealed class SampleHarness : IHarness
{
    public HarnessLocation Location => throw new NotSupportedException();

    public ProjectName? ProjectOf(RepositoryId repository) => ProjectName.Parse("sample");

    public HarnessVersion ReadVersion() => throw new NotSupportedException();

    public PromptTemplate ReadPromptTemplate(PromptKind kind) => new(SampleRun.TaskTemplate);

    public ProjectInstructions ReadProjectInstructions(RepositoryId repository) => new("Sample.\n");

    public string ReadSkill(RepositoryId repository, RunKind kind) => SampleRun.ReviewSkill;

    public string? FindSkill(RepositoryId repository, RunKind kind) => null;

    public VerificationRules ReadVerification(RepositoryId repository) => SampleRun.Verification();

    public IReadOnlyList<SidecarDefinition> ReadSidecars(RepositoryId repository) => [];

    public ProjectPolicy ReadPolicy(RepositoryId repository) => new([], [], "change", [], SelfStartGate.Default);
}
