using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Application.Intake;

public sealed record IssueTask(
    TaskKey Key,
    TaskId Id,
    IssueKey IssueKey,
    IssueNumber Issue,
    TaskState State,
    int Attempt,
    DateTimeOffset StateSince,
    string? StateReason,
    int? PullRequestNumber,
    PullRequestState? MergeState,
    bool FailureReported);
