using Cade.Application.Outbox.Labels;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.Items;

namespace Cade.Adapters.Postgres.Outbox.Payloads.Items;

internal sealed record ChangeLabelsDto(string Repository, int Number, string[] Add, string[] Remove)
{
    public static ChangeLabelsDto From(ChangeLabelsPayload payload) => new(
        Repository: payload.Item.Repository.ToString(),
        Number: payload.Item.Number.Value,
        Add: [.. payload.Add.Select(label => label.Value)],
        Remove: [.. payload.Remove.Select(label => label.Value)]);

    public ChangeLabelsPayload ToPayload()
    {
        var item = new RepositoryItemId(RepositoryId.Parse(Repository), new IssueNumber(Number));

        return new ChangeLabelsPayload(
            Item: item, Add: [.. Add.Select(OwnerLabel.Parse)], Remove: [.. Remove.Select(OwnerLabel.Parse)]);
    }
}
