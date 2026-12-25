using Cade.Domain.Repositories;
using Cade.Domain.Repositories.PullRequests;
using Cade.Domain.Reviews;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;
using Cade.Domain.Tasks.Lifecycle;

namespace Cade.Application.Panel;

public sealed record TaskRow(
    TaskKey Key, TaskId Id, RepositoryId Repository, string Title, IssueNumber? Issue, TaskKind Kind, TaskState State,
    string? StateReason, PullRequestState? MergeState, int Attempt, PullRequestNumber? PullRequest, int Runs, decimal CostUsd,
    DateTimeOffset CreatedAt, DateTimeOffset StateSince, bool HasLiveLease, bool HasOpenSplit, RunKind? NewestRunKind,
    bool NewestRunFailedChecks, ReviewApproval? NewestRunApproval);
