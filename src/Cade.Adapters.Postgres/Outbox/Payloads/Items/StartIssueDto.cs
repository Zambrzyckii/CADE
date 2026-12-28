using Cade.Application.Outbox.Labels;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.Items;

namespace Cade.Adapters.Postgres.Outbox.Payloads.Items;

internal sealed record StartIssueDto(string Repository, int Number)
{
    public static StartIssueDto From(StartIssuePayload payload) => new(
        Repository: payload.Item.Repository.ToString(), Number: payload.Item.Number.Value);

    public StartIssuePayload ToPayload()
    {
        var item = new RepositoryItemId(RepositoryId.Parse(Repository), new IssueNumber(Number));

        return new StartIssuePayload(item);
    }
}
