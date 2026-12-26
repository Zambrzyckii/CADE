using Cade.Application.Intake;
using Cade.Application.Intake.Commands;
using Cade.Application.Intake.FiledIssues;
using Cade.Application.Outbox;
using Cade.Application.Ports.Tasks;
using Cade.Application.Queue;
using Cade.Domain.Findings;
using Cade.Domain.Planning;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;
using Cade.Domain.Tasks.Lifecycle;
using static Cade.Tests.Application.Intake.IntakeJobsTests;

namespace Cade.Tests.Application.Intake.IntakeJobs;

internal sealed class RecordingLedger : IIssueLedger
{
    public int? FailingIssue { get; set; }

    public List<int> Recorded { get; } = [];

    public List<TaskKey> Closed { get; } = [];

    public List<AppliedCommand> Commands { get; } = [];

    public Task<IReadOnlyList<IssueTask>> IssueTasksAsync(RepositoryId repository, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<IssueKey> RecordIssueAsync(RepositoryId repository, IssueNumber number, CancellationToken ct)
    {
        if (number.Value == FailingIssue)
        {
            return Task.FromException<IssueKey>(
                new InvalidOperationException($"issue {number.Value} broke with {Token}"));
        }

        Recorded.Add(number.Value);
        return Task.FromResult(new IssueKey(100 + number.Value));
    }

    public Task<TransitionResult> CloseAsync(TaskKey task, CancellationToken ct)
    {
        Closed.Add(task);
        return Task.FromResult<TransitionResult>(
            new TransitionResult.Applied(From: TaskState.NeedsHuman, To: TaskState.Closed));
    }

    public Task<IReadOnlyList<FiledIssue>> FiledIssuesAsync(RepositoryId repository, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<FindingDecisionResult> AcceptFindingAsync(FindingKey finding, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<FindingDecisionResult> RejectFindingAsync(FindingKey finding, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<SplitProposal?> OpenSplitAsync(TaskKey task, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<TransitionResult> ApplyCommandAsync(
        OwnerCommand command, string appendix, IReadOnlyList<PurposedOutboxAction> actions, CancellationToken ct)
    {
        Commands.Add(new AppliedCommand(command, appendix, actions));
        return Task.FromResult<TransitionResult>(
            new TransitionResult.Applied(From: TaskState.NeedsHuman, To: TaskState.Queued));
    }
}
