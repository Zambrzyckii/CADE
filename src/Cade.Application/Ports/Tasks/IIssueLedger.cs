using Cade.Application.Intake;
using Cade.Application.Intake.Commands;
using Cade.Application.Intake.FiledIssues;
using Cade.Application.Outbox;
using Cade.Application.Queue;
using Cade.Domain.Findings;
using Cade.Domain.Planning;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Application.Ports.Tasks;

public interface IIssueLedger
{
    Task<IReadOnlyList<IssueTask>> IssueTasksAsync(RepositoryId repository, CancellationToken ct);

    Task<IssueKey> RecordIssueAsync(RepositoryId repository, IssueNumber number, CancellationToken ct);

    Task<TransitionResult> CloseAsync(TaskKey task, CancellationToken ct);

    Task<IReadOnlyList<FiledIssue>> FiledIssuesAsync(RepositoryId repository, CancellationToken ct);

    Task<FindingDecisionResult> AcceptFindingAsync(FindingKey finding, CancellationToken ct);

    Task<FindingDecisionResult> RejectFindingAsync(FindingKey finding, CancellationToken ct);

    Task<SplitProposal?> OpenSplitAsync(TaskKey task, CancellationToken ct);

    Task<bool> IsAppliedAsync(CommentId comment, CancellationToken ct);

    Task<TransitionResult> ApplyCommandAsync(
        OwnerCommand command, string appendix, IReadOnlyList<PurposedOutboxAction> actions, CancellationToken ct);
}
