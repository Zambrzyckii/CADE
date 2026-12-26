namespace Cade.Adapters.Postgres.Panel.Waiting;

internal sealed class QuestionSelectRow
{
    public long TaskId { get; set; }

    public string Id { get; set; } = "";

    public string Kind { get; set; } = "";

    public string Question { get; set; } = "";

    public string? AskedAt { get; set; }
}
