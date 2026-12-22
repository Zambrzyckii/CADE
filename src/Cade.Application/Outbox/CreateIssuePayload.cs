using Cade.Domain.Errors;
using Cade.Domain.Planning;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Application.Outbox;

// DependsOnKeys are the idempotency keys of the create_issue actions whose issues this one depends on.
public sealed record CreateIssuePayload(
    RepositoryId Repository, IssueBody Body, IssueNumber? Parent, IReadOnlyList<string> DependsOnKeys, IssueLabelKind Label,
    long? ApprovedByCommentId, TaskKey? ReplacesTask)
{
    public const string StartNeedsApproval = "An issue with the label agent needs the id of the owner's approving comment.";

    // The label agent starts paid work, so only the owner's approval may put it on an issue. Both members are get-only, so
    // no with expression can drop the approval from a payload that starts work.
    public IssueLabelKind Label { get; } =
        Label == IssueLabelKind.Start && ApprovedByCommentId is null
            ? throw new InvalidInputException(StartNeedsApproval)
            : Label;

    public long? ApprovedByCommentId { get; } = ApprovedByCommentId;
}
