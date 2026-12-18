using Cade.Application.Delivery;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;

namespace Cade.Application.Workspaces;

public sealed record WorkspaceRequest(
    RunId Run, RepositoryId Repository, RemoteUrl CloneUrl, BranchName BaseBranch, AgentBranch Branch, WorkspaceOrigin Origin);
