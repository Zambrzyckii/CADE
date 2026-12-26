namespace Cade.Domain.Repositories.PullRequests;

public static class PullRequestStateNames
{
    private static readonly EnumNames<PullRequestState> Table = new(new Dictionary<PullRequestState, string>
    {
        [PullRequestState.Open] = "open",
        [PullRequestState.Merged] = "merged",
        [PullRequestState.Closed] = "closed",
    });

    public static string Name(PullRequestState state) => Table.Name(state);

    public static PullRequestState Parse(string name) => Table.Parse(name);

    public static bool TryParse(string name, out PullRequestState state) => Table.TryParse(name, out state);
}
