namespace Cade.Adapters.Postgres.Delivery.ExternalReview;

internal sealed class ReviewWindowRow
{
    public long Id { get; set; }

    public string Slug { get; set; } = "";

    public int Attempt { get; set; }

    public string Repo { get; set; } = "";

    public int PullRequestNumber { get; set; }

    public DateTime StateSince { get; set; }

    public bool ListensToOwner { get; set; }
}
