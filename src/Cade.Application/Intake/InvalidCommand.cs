namespace Cade.Application.Intake;

public sealed record InvalidCommand(string Reason) : CommentCommand;
