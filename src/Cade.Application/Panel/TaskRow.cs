using Cade.Domain.Repositories;
using Cade.Domain.Reviews;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;

namespace Cade.Application.Panel;

/// <summary>Runs counts the recorded runs of the task, and CostUsd adds up the costs that are known.</summary>
public sealed record TaskRow(
    TaskKey Key, TaskId Id, RepositoryId Repository, string Title, IssueNumber? Issue, TaskKind Kind, TaskState State,
    string? StateReason, PullRequestState? MergeState, int Attempt, PullRequestNumber? PullRequest, int Runs, decimal CostUsd,
    DateTimeOffset CreatedAt, DateTimeOffset StateSince, bool HasLiveLease, bool HasOpenSplit, RunKind? NewestRunKind,
    bool NewestRunFailedChecks, ReviewApproval? NewestRunApproval);
