namespace Cade.Domain.Repositories.Items;

public static class RepositoryItemStateNames
{
    private static readonly EnumNames<RepositoryItemState> Table = new(new Dictionary<RepositoryItemState, string>
    {
        [RepositoryItemState.Open] = "open",
        [RepositoryItemState.Closed] = "closed",
        [RepositoryItemState.Merged] = "merged",
    });

    public static string Name(RepositoryItemState state) => Table.Name(state);

    public static RepositoryItemState Parse(string name) => Table.Parse(name);

    public static bool TryParse(string name, out RepositoryItemState state) => Table.TryParse(name, out state);
}
