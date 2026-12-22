using Cade.Application.Outbox;
using Cade.Domain.Planning;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Application.Intake;

public static class SplitIssues
{
    private const string ChildPurpose = "child";

    // The create_issue actions of an approved split, in creation order, so that the outbox opens every child after the
    // children it depends on. A child names its dependencies by the keys of their actions, which the ledger writes for the
    // same task and attempt, and the handler reads their issue numbers from those keys.
    public static IReadOnlyList<PurposedOutboxAction> ActionsFor(
        RepositoryId repository, TaskKey epic, int attempt, IssueNumber epicIssue, SplitProposal split, long commentId) =>
    [
        .. split.CreationOrder().Select(position =>
        {
            var child = split.Children[position - 1];
            return new PurposedOutboxAction(
                OutboxActionType.CreateIssue,
                new CreateIssuePayload(
                    Repository: repository,
                    Body: child.Body,
                    Parent: epicIssue,
                    DependsOnKeys: [.. child.DependsOn.Select(dependency => KeyOf(epic, attempt, dependency))],
                    Label: IssueLabelKind.Start,
                    ApprovedByCommentId: commentId,
                    ReplacesTask: null),
                PurposeOf(position));
        }),
    ];

    // The delivery ledger finds the children whose create_issue action did not succeed by it, so both agree on one key.
    public static string KeyOf(TaskKey epic, int attempt, int position) =>
        OutboxKeys.For(epic, attempt, OutboxActionType.CreateIssue, PurposeOf(position));

    private static OutboxPurpose PurposeOf(int position) => OutboxPurpose.For(ChildPurpose, position);
}
