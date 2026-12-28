using Cade.Application.Outbox;

namespace Cade.Application.Panel.Items;

public abstract record SentItemAction(OutboxActionType Type, DateTimeOffset ChangedAt)
{
    public sealed record Waiting(OutboxActionType Type, DateTimeOffset ChangedAt) : SentItemAction(Type, ChangedAt);

    // Comment is the id that GitHub gave the comment, and null for every other type.
    public sealed record Done(OutboxActionType Type, DateTimeOffset ChangedAt, long? Comment) : SentItemAction(Type, ChangedAt);

    public sealed record Failed(OutboxActionType Type, DateTimeOffset ChangedAt, string? Error) : SentItemAction(Type, ChangedAt);
}
