using Cade.Application.Policy;
using Cade.Application.Ports;
using Cade.Application.Prompts;
using Cade.Application.Sandbox.Mounts;
using Cade.Application.Verification;
using Cade.Domain.Errors;
using Cade.Domain.Harness;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;

namespace Cade.Tests.Application.Intake.IntakeJobs;

internal sealed class UnreadableHarness(ProjectName? project, string problem) : IHarness
{
    public HarnessLocation Location => throw new NotSupportedException();

    public ProjectName? ProjectOf(RepositoryId repository) => project;

    public HarnessVersion ReadVersion() => throw new NotSupportedException();

    public PromptTemplate ReadPromptTemplate(PromptKind kind) => throw new InvalidInputException(problem);

    public ProjectInstructions ReadProjectInstructions(RepositoryId repository) => throw new InvalidInputException(problem);

    public string ReadSkill(RepositoryId repository, RunKind kind) => throw new InvalidInputException(problem);

    public string? FindSkill(RepositoryId repository, RunKind kind) => throw new InvalidInputException(problem);

    public VerificationRules ReadVerification(RepositoryId repository) => throw new InvalidInputException(problem);

    public IReadOnlyList<SidecarDefinition> ReadSidecars(RepositoryId repository) => throw new InvalidInputException(problem);

    public ProjectPolicy ReadPolicy(RepositoryId repository) => throw new InvalidInputException(problem);
}
