using Cade.Application.Policy;
using Cade.Application.Prompts;
using Cade.Application.Sandbox;
using Cade.Application.Verification;
using Cade.Domain.Harness;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;

namespace Cade.Application.Ports;

public interface IHarness
{
    HarnessLocation Location { get; }

    HarnessVersion ReadVersion();

    PromptTemplate ReadPromptTemplate(PromptKind kind);

    ProjectInstructions ReadProjectInstructions(RepositoryId repository);

    // The project skill of a run kind. ReadSkill throws InvalidInputException when the file is missing or holds no text.
    // FindSkill returns null when the file is missing and validates it when it exists.
    string ReadSkill(RepositoryId repository, RunKind kind);

    string? FindSkill(RepositoryId repository, RunKind kind);

    VerificationRules ReadVerification(RepositoryId repository);

    IReadOnlyList<SidecarDefinition> ReadSidecars(RepositoryId repository);

    ProjectName? ProjectOf(RepositoryId repository);

    ProjectPolicy ReadPolicy(RepositoryId repository);
}
