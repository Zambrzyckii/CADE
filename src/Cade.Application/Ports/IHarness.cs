using Cade.Application.Policy;
using Cade.Application.Prompts;
using Cade.Application.Sandbox;
using Cade.Application.Verification;
using Cade.Domain.Harness;
using Cade.Domain.Repositories;

namespace Cade.Application.Ports;

public interface IHarness
{
    HarnessLocation Location { get; }

    HarnessVersion ReadVersion();

    PromptTemplate ReadPromptTemplate(PromptKind kind);

    ProjectInstructions ReadProjectInstructions(RepositoryId repository);

    string ReadReviewSkill(RepositoryId repository);

    VerificationRules ReadVerification(RepositoryId repository);

    IReadOnlyList<SidecarDefinition> ReadSidecars(RepositoryId repository);

    ProjectName? ProjectOf(RepositoryId repository);

    ProjectPolicy ReadPolicy(RepositoryId repository);
}
