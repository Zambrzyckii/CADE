namespace Cade.Adapters.Postgres.Panel.Items;

internal sealed class CopiedItemRow
{
    public string Repository { get; set; } = "";

    public int Number { get; set; }

    public string Kind { get; set; } = "";

    public string State { get; set; } = "";

    public string Title { get; set; } = "";

    public long AuthorId { get; set; }

    public string AuthorLogin { get; set; } = "";

    public bool ByOwner { get; set; }

    public string[] Labels { get; set; } = [];

    public DateTime ChangedAt { get; set; }

    public string? HeadSha { get; set; }

    public string? HeadBranch { get; set; }

    public string? BaseBranch { get; set; }

    public bool? Draft { get; set; }

    public string? Checks { get; set; }

    public long? TaskId { get; set; }

    public bool IsFinding { get; set; }

    public bool HasOpenFinding { get; set; }

    public string Body { get; set; } = "";

    public string[] RepositoryLabels { get; set; } = [];
}
