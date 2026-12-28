namespace Cade.Adapters.Postgres.Panel.Items;

internal sealed class CopiedRepositoryRow
{
    public string Repository { get; set; } = "";

    public string BaseBranch { get; set; } = "";

    public long OwnerId { get; set; }

    public string OwnerLogin { get; set; } = "";

    public DateTime? ReadAt { get; set; }

    public DateTime? FailedAt { get; set; }

    public string? Failure { get; set; }

    public int OpenIssues { get; set; }

    public int OpenPullRequests { get; set; }
}
