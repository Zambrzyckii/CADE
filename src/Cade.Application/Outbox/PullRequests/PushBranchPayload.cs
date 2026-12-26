using Cade.Domain.Repositories;
using Cade.Domain.Workspaces;

namespace Cade.Application.Outbox.PullRequests;

public sealed record PushBranchPayload(
    RepositoryId Repository, WorkspaceLocation Workspace, AgentBranch Branch, CommitId BaseCommit, CommitId Commit,
    PushMode Mode);
