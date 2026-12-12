using Cade.Domain.Runs;
using Cade.Worker.Git;

namespace Cade.Worker.Agent;

public sealed record AgentRunRequest(
    RunId RunId,
    string Prompt,
    Workspace Workspace,
    string OAuthToken,
    string TranscriptPath,
    string StderrPath);
