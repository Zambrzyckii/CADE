using Cade.Domain.Repositories;

namespace Cade.Adapters.Postgres.Delivery;

internal static class PullRequestStatusNames
{
    public static string ToDb(PullRequestStatus status) => status switch
    {
        PullRequestStatus.Open => "open",
        PullRequestStatus.Merged => "merged",
        PullRequestStatus.Closed => "closed",
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
    };

    public static PullRequestStatus Parse(string value)
    {
        foreach (var status in Enum.GetValues<PullRequestStatus>())
        {
            if (ToDb(status) == value)
            {
                return status;
            }
        }

        throw new InvalidOperationException($"Unknown pull request status '{value}' in the database.");
    }
}
