using Cade.Application.Outbox;
using Cade.Domain.Planning;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Application.Intake;

public static class ProposedEpic
{
    internal static readonly OutboxPurpose Purpose = OutboxPurpose.For("proposal");

    /// <summary>The epic gets the label agent:proposed, so nothing runs before the owner adds the label agent.</summary>
    public static NewOutboxAction ActionFor(RepositoryId repository, TaskKey task, TaskSpec spec, IssueNumber source) => new(
        OutboxActionType.CreateIssue,
        new CreateIssuePayload(
            Repository: repository,
            Body: new IssueBody(
                Title: TaskTitle.Parse($"Split issue #{source} into smaller changes"),
                Goal: $"Issue #{source} is too large for one pull request after a fix round. Plan it as an epic. "
                    + $"Its text follows.\n\n{SpecAppendix.Quoted(OutboxMarker.WithoutMarkers(spec.Body))}",
                AcceptanceCriteria:
                    $"- Every child fits the size limit of this project\n- The children together deliver #{source}",
                Kind: TaskKind.Epic,
                Area: null,
                OutOfScope: null),
            Parent: spec.Parent is { } parent && IssueTaskIds.TryRead(parent, out _, out var number)
                ? new IssueNumber(number)
                : null,
            DependsOnKeys: [],
            Label: IssueLabelKind.Proposed,
            ApprovedByCommentId: null,
            ReplacesTask: task),
        Purpose);
}
