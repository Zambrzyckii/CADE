using Cade.Domain.Errors;
using Cade.Domain.Findings;
using Cade.Domain.Planning;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Application.Outbox;

// DependsOnKeys are the idempotency keys of the create_issue actions whose issues this one depends on.
public sealed record CreateIssuePayload(
    RepositoryId Repository, IssueBody Body, IssueNumber? Parent, IReadOnlyList<string> DependsOnKeys, IssueLabelKind Label,
    long? ApprovedByCommentId, TaskKey? ReplacesTask, FindingKey? Finding = null)
{
    public const string StartNeedsApproval = "An issue with the label agent needs the id of the owner's approving comment.";
    public const string FiledFindingIsProposed = "A filed finding carries the label agent:proposed.";

    // The label agent starts paid work, so only the owner's approval may put it on an issue, and never on a filed finding,
    // which he has not seen yet. The three members are get-only, so no with expression can get around either rule.
    public IssueLabelKind Label { get; } = (Label, ApprovedByCommentId, Finding) switch
    {
        (not IssueLabelKind.Proposed, _, not null) => throw new InvalidInputException(FiledFindingIsProposed),
        (IssueLabelKind.Start, null, _) => throw new InvalidInputException(StartNeedsApproval),
        _ => Label,
    };

    public long? ApprovedByCommentId { get; } = ApprovedByCommentId;

    public FindingKey? Finding { get; } = Finding;
}
