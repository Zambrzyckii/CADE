using Cade.Domain.Repositories;

namespace Cade.Domain.Workspaces;

public sealed record Workspace(WorkspaceLocation Location, AgentBranch Branch, CommitId BaseCommit);
