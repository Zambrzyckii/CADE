namespace Cade.Adapters.Postgres.Panel.Commands;

internal sealed class NoteRow
{
    public long Id { get; set; }

    public string? IdempotencyKey { get; set; }

    public string? Payload { get; set; }

    public string? Command { get; set; }

    public string? Argument { get; set; }

    public DateTime ShownAt { get; set; }
}
