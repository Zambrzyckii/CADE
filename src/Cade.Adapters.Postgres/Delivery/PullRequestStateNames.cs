using Cade.Domain.Repositories;

namespace Cade.Adapters.Postgres.Delivery;

internal static class PullRequestStateNames
{
    public static string ToDb(PullRequestState status) => status switch
    {
        PullRequestState.Open => "open",
        PullRequestState.Merged => "merged",
        PullRequestState.Closed => "closed",
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
    };

    public static PullRequestState Parse(string value)
    {
        foreach (var status in Enum.GetValues<PullRequestState>())
        {
            if (ToDb(status) == value)
            {
                return status;
            }
        }

        throw new InvalidOperationException($"Unknown pull request status '{value}' in the database.");
    }
}
