using Cade.Application.Outbox.Dispatch;
using Cade.Application.Outbox.Issues;
using Cade.Application.Ports.Repositories;
using Cade.Domain.Secrets;

namespace Cade.Application.Outbox.Labels;

public sealed class AddLabelsHandler(IRepositoryHost host, IssueTargetResolver targets) : IOutboxHandler
{
    public OutboxActionType Type => OutboxActionType.AddLabels;

    public async Task<OutboxResult> ExecuteAsync(OutboxAction action, SecretSet secrets, CancellationToken ct)
    {
        var payload = (AddLabelsPayload)action.Payload;
        var number = await targets.NumberOfAsync(payload.Repository, payload.Target, secrets, ct);
        await host.AddLabelsAsync(payload.Repository, number, payload.Labels, secrets, ct);
        return new OutboxResult.Done();
    }
}
