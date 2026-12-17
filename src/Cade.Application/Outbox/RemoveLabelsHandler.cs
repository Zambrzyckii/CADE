using Cade.Application.Ports;
using Cade.Domain.Secrets;

namespace Cade.Application.Outbox;

public sealed class RemoveLabelsHandler(IRepositoryHost host, IssueTargetResolver targets) : IOutboxHandler
{
    public OutboxActionType Type => OutboxActionType.RemoveLabels;

    public async Task<OutboxResult> ExecuteAsync(OutboxAction action, SecretSet secrets, CancellationToken ct)
    {
        var payload = (RemoveLabelsPayload)action.Payload;
        WritableLabels.Require(payload.Labels);
        var number = await targets.NumberOfAsync(payload.Repository, payload.Target, secrets, ct);
        foreach (var label in payload.Labels)
        {
            await host.RemoveLabelAsync(payload.Repository, number, label, secrets, ct);
        }

        return new OutboxResult.Done();
    }
}
