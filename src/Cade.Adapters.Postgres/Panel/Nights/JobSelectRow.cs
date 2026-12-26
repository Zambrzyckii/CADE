namespace Cade.Adapters.Postgres.Panel.Nights;

internal sealed class JobSelectRow
{
    public long Id { get; set; }

    public string Repo { get; set; } = "";

    public DateOnly Night { get; set; }

    public DateTime WindowStart { get; set; }

    public DateTime WindowEnd { get; set; }

    public string? Outcome { get; set; }

    public string Progress { get; set; } = "";

    public string? Reason { get; set; }

    public int RunsStarted { get; set; }

    public DateTime? FinishedAt { get; set; }

    public bool IsWindowOver { get; set; }
}
