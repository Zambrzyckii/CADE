using Cade.Application.Intake.Commands;
using Cade.Domain.Repositories;

namespace Cade.Application.Panel.Commands;

// ChangedAt is the last write of the row of the action.
public abstract record SentCommand(OwnerCommandKind Kind, IssueNumber Number, DateTimeOffset ChangedAt)
{
    public sealed record Waiting(OwnerCommandKind Kind, IssueNumber Number, DateTimeOffset ChangedAt)
        : SentCommand(Kind, Number, ChangedAt);

    // Comment is the id that GitHub gave the comment.
    public sealed record Posted(OwnerCommandKind Kind, IssueNumber Number, DateTimeOffset ChangedAt, long Comment)
        : SentCommand(Kind, Number, ChangedAt);

    // Error can be null for an action that a stop or another failed action of the attempt skipped.
    public sealed record NotSent(OwnerCommandKind Kind, IssueNumber Number, DateTimeOffset ChangedAt, string? Error)
        : SentCommand(Kind, Number, ChangedAt);
}
