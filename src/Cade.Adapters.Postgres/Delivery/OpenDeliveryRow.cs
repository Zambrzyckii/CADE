namespace Cade.Adapters.Postgres.Delivery;

internal sealed class OpenDeliveryRow
{
    public long Id { get; set; }

    public string Slug { get; set; } = "";

    public string Repo { get; set; } = "";

    public int PullRequestNumber { get; set; }

    public string? PushedSha { get; set; }

    public string Status { get; set; } = "";

    public int Attempt { get; set; }

    public DateTime StateSince { get; set; }
}
