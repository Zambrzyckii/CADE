namespace Cade.Adapters.Postgres.Panel.Tasks;

internal sealed class ActiveSelectRow
{
    public long Id { get; set; }

    public string Slug { get; set; } = "";

    public string Repo { get; set; } = "";

    public string Title { get; set; } = "";

    public int? Issue { get; set; }

    public string Kind { get; set; } = "";

    public string Status { get; set; } = "";

    public int Attempt { get; set; }

    public DateTime StateSince { get; set; }

    public bool HasLiveLease { get; set; }
}
