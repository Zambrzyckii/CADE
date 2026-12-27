namespace Cade.Application.Intake.Commands;

public abstract record CommandDraft
{
    public sealed record Ready(string Comment) : CommandDraft;

    public sealed record Refused(string Reason) : CommandDraft;
}
