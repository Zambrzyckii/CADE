namespace Cade.Application.Intake;

public sealed record RetryCommand(string Hint) : CommentCommand;
