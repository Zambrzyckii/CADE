using Cade.Application.Delivery;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;

namespace Cade.Application.Workspaces;

public sealed record WorkspaceRequest(
    RunId Run, RepositoryId Repository, RemoteUrl CloneUrl, BranchName BaseBranch, AgentBranch Branch, WorkspaceStart? Start = null,
    PullRequestStart? PullRequest = null)
{
    public PullRequestStart? PullRequest { get; init; } = Start is not null && PullRequest is not null
        ? throw new ArgumentException("A workspace starts either from an earlier workspace or from a pull request branch, not both.", nameof(PullRequest))
        : PullRequest;
}
