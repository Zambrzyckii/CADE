namespace Cade.Application.Intake;

public sealed record OwnerCommand(
    long TaskId, int Attempt, long CommentId, OwnerCommandKind Kind, string Text, DateTimeOffset CommentedAt);
