using Cade.Application.Delivery;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;

namespace Cade.Application.Workspaces;

public sealed record WorkspaceRequest(
    RunId Run, RepositoryId Repository, RemoteUrl Remote, BranchName Base, AgentBranch Branch, WorkspaceStart? Start = null);
