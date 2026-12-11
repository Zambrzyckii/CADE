using Cade.Worker.Git;

namespace Cade.Worker.Agent;

public sealed record AgentRunRequest(
    string RunId,
    string Prompt,
    Workspace Workspace,
    string OAuthToken,
    string TranscriptPath,
    string StderrPath);
