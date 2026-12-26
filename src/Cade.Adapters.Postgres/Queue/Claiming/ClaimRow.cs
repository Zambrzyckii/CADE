namespace Cade.Adapters.Postgres.Queue.Claiming;

internal sealed class ClaimRow
{
    public long Id { get; set; }

    public string Slug { get; set; } = "";

    public string Repo { get; set; } = "";

    public string BaseBranch { get; set; } = "";

    public string Spec { get; set; } = "";

    public int Attempt { get; set; }

    public string[] Labels { get; set; } = [];

    public int? PullRequestNumber { get; set; }

    public string? PushedSha { get; set; }

    public string? MergeState { get; set; }

    public string ContinuationSource { get; set; } = "";

    public int? Issue { get; set; }

    public string? ReviewRequest { get; set; }

    public string? OwnerRequest { get; set; }

    public bool RetriedAfterFinish { get; set; }

    public int SplitRejections { get; set; }
}
