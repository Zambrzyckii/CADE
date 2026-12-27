using Cade.Application.Panel;
using Cade.Application.Queue.Leases;
using Cade.Domain.Repositories.PullRequests;
using Cade.Domain.Tasks;
using Cade.Domain.Tasks.Lifecycle;
using Cade.Panel.Api.Decisions;

namespace Cade.Panel.Api.Tasks;

internal sealed record TaskLineDto(
    TaskRefDto Task, string Kind, string State, string? MergeState, string? Reason, int Step, string? WaitsFor, int Attempt,
    int? PullRequest, string? PullRequestUrl, int Runs, decimal CostUsd, DateTimeOffset CreatedAt, DateTimeOffset StateSince,
    bool Interrupted, bool CanStop, bool StoppedByOwner)
{
    public static TaskLineDto For(TaskRow task) => new(
        Task: TaskRefDto.For(task),
        Kind: TaskKindNames.Name(task.Kind),
        State: task.State.Name,
        MergeState: task.MergeState is { } merge ? PullRequestStateNames.Name(merge) : null,
        Reason: task.StateReason,
        Step: LineSteps.StepOf(task),
        WaitsFor: WaitingCards.WaitsForOf(task),
        Attempt: task.Attempt,
        PullRequest: task.PullRequest?.Value,
        PullRequestUrl: GitHubLinks.PullRequestOf(task.Repository, task.PullRequest),
        Runs: task.Runs,
        CostUsd: task.CostUsd,
        CreatedAt: task.CreatedAt,
        StateSince: task.StateSince,
        Interrupted: task.State.IsLeased && !task.HasLiveLease,
        CanStop: OwnerStop.Takes(task.State),
        StoppedByOwner: OwnerStop.IsStopped(task.State, task.StateReason));
}
