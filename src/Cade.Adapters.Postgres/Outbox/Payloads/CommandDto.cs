using Cade.Application.Intake.Commands;
using Cade.Application.Outbox.Commands;
using Cade.Domain.Errors;
using Cade.Domain.Repositories;
using static Cade.Adapters.Postgres.Outbox.Payloads.OutboxPayloadCodec;

namespace Cade.Adapters.Postgres.Outbox.Payloads;

internal sealed record CommandDto(string Repository, int Number, string Kind, string Text)
{
    public static CommandDto From(PostCommandPayload payload) => new(
        Repository: payload.Repository.ToString(),
        Number: payload.Number.Value,
        Kind: OwnerCommandKindNames.Name(payload.Kind),
        Text: payload.Text);

    public PostCommandPayload ToPayload(string key) => new(
        Repository: RepositoryId.Parse(Repository),
        Number: new IssueNumber(Number),
        Kind: OwnerCommandKindNames.TryParse(Kind, out var kind)
            ? kind
            : throw new StoredDataException(table: Table, key: key, reason: $"its payload kind '{Kind}' is unknown"),
        Text: Text);
}
