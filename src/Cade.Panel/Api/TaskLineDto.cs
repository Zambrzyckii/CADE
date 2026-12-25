using Cade.Application.Panel;
using Cade.Domain.Repositories;
using Cade.Domain.Reviews;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;

namespace Cade.Panel.Api;

internal sealed record TaskLineDto(
    TaskRefDto Task, string Kind, string State, string? MergeState, string? Reason, int Step, string? WaitsFor, int Attempt,
    int? PullRequest, string? PullRequestUrl, int Runs, decimal CostUsd, DateTimeOffset CreatedAt, DateTimeOffset StateSince,
    bool Interrupted)
{
    private const int QueueStep = 0;
    private const int AgentStep = 1;
    private const int ChecksStep = 2;
    private const int ReviewStep = 3;
    private const int GateStep = 4;
    private const int DeliveryStep = 5;
    private const int PastTheLine = 6;

    public static TaskLineDto For(TaskRow task) => new(
        Task: TaskRefDto.For(task),
        Kind: TaskKindNames.Name(task.Kind),
        State: task.State.Name,
        MergeState: task.MergeState is { } merge ? PullRequestStateNames.Name(merge) : null,
        Reason: task.StateReason,
        Step: StepOf(task),
        WaitsFor: WaitsForOf(task),
        Attempt: task.Attempt,
        PullRequest: task.PullRequest?.Value,
        PullRequestUrl: GitHubLinks.PullRequestOf(task.Repository, task.PullRequest),
        Runs: task.Runs,
        CostUsd: task.CostUsd,
        CreatedAt: task.CreatedAt,
        StateSince: task.StateSince,
        Interrupted: task.State.IsLeased && !task.HasLiveLease);

    /// <summary>
    /// Only for a state that alone tells the step, which every state of an active task does.
    /// Any other state throws.
    /// </summary>
    public static int StepOf(TaskState state) => state switch
    {
        TaskState.Queued => QueueStep,
        TaskState.Running or TaskState.Fixing or TaskState.AwaitingAnswer => AgentStep,
        TaskState.Verifying => ChecksStep,
        TaskState.Reviewing => ReviewStep,
        TaskState.Gated => GateStep,
        TaskState.Delivering => DeliveryStep,
        TaskState.Closed => PastTheLine,
        _ => throw new InvalidOperationException($"The state {state.Name} alone does not tell the step of a task."),
    };

    private static int StepOf(TaskRow task) => task.State switch
    {
        TaskState.Delivered => task.MergeState == PullRequestState.Open ? DeliveryStep : PastTheLine,
        TaskState.AwaitingDecision => task.HasOpenSplit ? AgentStep : GateStep,
        TaskState.NeedsHuman => StoppedStepOf(task),
        _ => StepOf(task.State),
    };

    /// <summary>
    /// A stopped task stands where its newest run left it.
    /// After an approving review that is the delivery, which was next.
    /// </summary>
    private static int StoppedStepOf(TaskRow task) => task switch
    {
        { NewestRunKind: null } => QueueStep,
        { NewestRunFailedChecks: true } => ChecksStep,
        { NewestRunKind: RunKind.Review, NewestRunApproval: ReviewApproval.Approve } => DeliveryStep,
        { NewestRunKind: RunKind.Review } => ReviewStep,
        _ => AgentStep,
    };

    /// <summary>
    /// The kind of the card that Decisions shows for the task, or null for none.
    /// The cases follow the rules of <see cref="Cade.Application.Ports.IPanelQueries.ListWaitingAsync"/>.
    /// </summary>
    private static string? WaitsForOf(TaskRow task) => task.State switch
    {
        TaskState.AwaitingAnswer => CardDto.QuestionKind,
        TaskState.NeedsHuman => CardDto.FailureKind,
        TaskState.Delivered when task.MergeState == PullRequestState.Open => CardDto.MergeKind,
        TaskState.AwaitingDecision => task.HasOpenSplit ? CardDto.SplitKind : CardDto.HeldChangeKind,
        _ => null,
    };
}
