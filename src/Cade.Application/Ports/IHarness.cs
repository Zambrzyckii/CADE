using Cade.Application.Prompts;
using Cade.Application.Sandbox;
using Cade.Domain.Harness;
using Cade.Domain.Repositories;

namespace Cade.Application.Ports;

public interface IHarness
{
    HarnessLocation Location { get; }

    HarnessVersion ReadVersion();

    PromptTemplate ReadPromptTemplate();

    ProjectInstructions ReadProjectInstructions(RepositoryId repository);
}
