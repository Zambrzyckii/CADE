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

    PromptTemplate ReadPromptTemplate(RunKind kind);

    ProjectInstructions ReadProjectInstructions(RepositoryId repository);

    string ReadReviewSkill(RepositoryId repository);

    ProjectVerification ReadVerification(RepositoryId repository);

    IReadOnlyList<SidecarDefinition> ReadSidecars(RepositoryId repository);

    string? ProjectOf(RepositoryId repository);

    ProjectPolicy ReadPolicy(RepositoryId repository);
}
