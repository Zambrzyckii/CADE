using Apss.Worker.Git;

namespace Apss.Worker.Agent;

public sealed record AgentRunRequest(
    string RunId,
    string Prompt,
    Workspace Workspace,
    string OAuthToken,
    string TranscriptPath,
    string StderrPath);
