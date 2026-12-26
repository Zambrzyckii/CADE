using Cade.Application.Outbox.Dispatch;
using Cade.Application.Outbox.Issues;
using Cade.Application.Ports.Repositories;
using Cade.Domain.Secrets;

namespace Cade.Application.Outbox.Labels;

public sealed class RemoveLabelsHandler(IRepositoryHost host, IssueTargetResolver targets) : IOutboxHandler
{
    public OutboxActionType Type => OutboxActionType.RemoveLabels;

    public async Task<OutboxResult> ExecuteAsync(OutboxAction action, SecretSet secrets, CancellationToken ct)
    {
        var payload = (RemoveLabelsPayload)action.Payload;
        var number = await targets.NumberOfAsync(payload.Repository, payload.Target, secrets, ct);
        await host.RemoveLabelsAsync(payload.Repository, number, payload.Labels, secrets, ct);
        return new OutboxResult.Done();
    }
}
