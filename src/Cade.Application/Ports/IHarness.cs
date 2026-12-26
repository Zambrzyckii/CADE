using Cade.Application.Policy;
using Cade.Application.Prompts;
using Cade.Application.Sandbox.Mounts;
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

    string ReadSkill(RepositoryId repository, RunKind kind);

    /// <summary>
    /// Null only when the project has no skill for the kind.
    /// A skill that holds no text throws <see cref="Cade.Domain.Errors.InvalidInputException"/>.
    /// </summary>
    string? FindSkill(RepositoryId repository, RunKind kind);

    VerificationRules ReadVerification(RepositoryId repository);

    IReadOnlyList<SidecarDefinition> ReadSidecars(RepositoryId repository);

    ProjectName? ProjectOf(RepositoryId repository);

    ProjectPolicy ReadPolicy(RepositoryId repository);
}
