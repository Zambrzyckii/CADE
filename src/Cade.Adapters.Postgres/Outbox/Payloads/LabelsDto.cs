using Cade.Application.Outbox;
using Cade.Application.Outbox.Labels;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Adapters.Postgres.Outbox.Payloads;

internal sealed record LabelsDto(string Repository, TargetDto Target, string[] Labels)
{
    public static LabelsDto From(AddLabelsPayload payload) =>
        new(payload.Repository.ToString(), TargetDto.From(payload.Target), [.. payload.Labels.Select(label => label.Value)]);

    public static LabelsDto From(RemoveLabelsPayload payload) =>
        new(payload.Repository.ToString(), TargetDto.From(payload.Target), [.. payload.Labels.Select(label => label.Value)]);

    public AddLabelsPayload ToAddLabels(string key) =>
        new(RepositoryId.Parse(Repository), Target.ToIssueTarget(key), [.. Labels.Select(WritableLabel.Parse)]);

    public RemoveLabelsPayload ToRemoveLabels(string key) =>
        new(RepositoryId.Parse(Repository), Target.ToIssueTarget(key), [.. Labels.Select(WritableLabel.Parse)]);
}
