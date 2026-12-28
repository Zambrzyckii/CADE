using Cade.Application.Outbox.Issues;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.Items;

namespace Cade.Adapters.Postgres.Outbox.Payloads.Items;

internal sealed record CloseIssueSilentlyDto(string Repository, int Number)
{
    public static CloseIssueSilentlyDto From(CloseIssueSilentlyPayload payload) => new(
        Repository: payload.Item.Repository.ToString(), Number: payload.Item.Number.Value);

    public CloseIssueSilentlyPayload ToPayload()
    {
        var item = new RepositoryItemId(RepositoryId.Parse(Repository), new IssueNumber(Number));

        return new CloseIssueSilentlyPayload(item);
    }
}
