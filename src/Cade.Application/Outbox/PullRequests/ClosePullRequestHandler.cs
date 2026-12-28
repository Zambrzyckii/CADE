using Cade.Application.Outbox.Dispatch;
using Cade.Application.Outbox.Items;
using Cade.Application.Ports.Repositories;
using Cade.Application.Ports.Tasks;
using Cade.Domain.Repositories.Items;
using Cade.Domain.Repositories.PullRequests;
using Cade.Domain.Secrets;

namespace Cade.Application.Outbox.PullRequests;

public sealed class ClosePullRequestHandler(IItemHost items, IDeliveryLedger deliveries) : IOutboxHandler
{
    public OutboxActionType Type => OutboxActionType.ClosePullRequest;

    public async Task<OutboxResult> ExecuteAsync(OutboxAction action, SecretSet secrets, CancellationToken ct)
    {
        var target = ((ClosePullRequestPayload)action.Payload).Item;
        var item = await items.FindItemAsync(target, secrets, ct)
            ?? throw new OutboxRefusedException(ItemRefusals.Gone);
        if (item.Kind != RepositoryItemKind.PullRequest)
        {
            throw new OutboxRefusedException(ItemRefusals.NotAPullRequest);
        }

        if (item.State == RepositoryItemState.Merged)
        {
            throw new OutboxRefusedException(ItemRefusals.AlreadyMerged);
        }

        if (item.State == RepositoryItemState.Closed)
        {
            return new OutboxResult.Done();
        }

        var number = new PullRequestNumber(target.Number.Value);
        var state = await deliveries.FindTaskStateAsync(target.Repository, number, ct);
        if (PullRequestHolds.HeldByCade(state))
        {
            throw new OutboxRefusedException(ItemRefusals.CadeWorks);
        }

        await items.ClosePullRequestAsync(target, secrets, ct);

        return new OutboxResult.Done();
    }
}
