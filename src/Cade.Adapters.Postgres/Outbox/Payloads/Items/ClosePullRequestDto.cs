using Cade.Application.Outbox.PullRequests;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.Items;

namespace Cade.Adapters.Postgres.Outbox.Payloads.Items;

internal sealed record ClosePullRequestDto(string Repository, int Number)
{
    public static ClosePullRequestDto From(ClosePullRequestPayload payload) => new(
        Repository: payload.Item.Repository.ToString(), Number: payload.Item.Number.Value);

    public ClosePullRequestPayload ToPayload()
    {
        var item = new RepositoryItemId(RepositoryId.Parse(Repository), new IssueNumber(Number));

        return new ClosePullRequestPayload(item);
    }
}
