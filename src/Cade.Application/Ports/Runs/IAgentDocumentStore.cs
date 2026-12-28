using Cade.Application.Panel.AgentDocuments;
using Cade.Domain.Runs;
using Cade.Domain.Runs.AgentDocuments;

namespace Cade.Application.Ports.Runs;

public interface IAgentDocumentStore
{
    // Call it only after the sandbox of the run is removed. Null means that the agent left no document.
    AgentDocumentOutcome? Keep(RunId run, Func<string, string> redact);

    AgentDocumentCopy? FindCopy(string recordPath);

    AgentPicture? FindPicture(string recordPath, PictureName name);
}
