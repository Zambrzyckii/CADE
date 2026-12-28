namespace Cade.Domain.Repositories.Items;

public static class RepositoryItemKindNames
{
    private static readonly EnumNames<RepositoryItemKind> Table = new(new Dictionary<RepositoryItemKind, string>
    {
        [RepositoryItemKind.Issue] = "issue",
        [RepositoryItemKind.PullRequest] = "pull_request",
    });

    public static string Name(RepositoryItemKind kind) => Table.Name(kind);

    public static RepositoryItemKind Parse(string name) => Table.Parse(name);

    public static bool TryParse(string name, out RepositoryItemKind kind) => Table.TryParse(name, out kind);
}
