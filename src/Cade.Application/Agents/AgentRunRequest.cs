using Cade.Application.Sandbox;
using Cade.Domain.Runs;
using Cade.Domain.Secrets;
using Cade.Domain.Workspaces;

namespace Cade.Application.Agents;

public sealed record AgentRunRequest(
    RunId Run, string Prompt, WorkspaceLocation Workspace, HarnessLocation Harness, SecretSet Secrets, ImageReference Image);
