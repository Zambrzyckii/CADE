using Cade.Application.Outbox.Dispatch;
using Cade.Application.Outbox.Items;
using Cade.Application.Ports.Repositories;
using Cade.Domain.Repositories.Items;
using Cade.Domain.Secrets;

namespace Cade.Application.Outbox.Issues;

public sealed class CloseIssueSilentlyHandler(IItemHost items, IRepositoryHost host) : IOutboxHandler
{
    public OutboxActionType Type => OutboxActionType.CloseIssueSilently;

    public async Task<OutboxResult> ExecuteAsync(OutboxAction action, SecretSet secrets, CancellationToken ct)
    {
        var target = ((CloseIssueSilentlyPayload)action.Payload).Item;
        var item = await items.FindItemAsync(target, secrets, ct)
            ?? throw new OutboxRefusedException(ItemRefusals.Gone);
        if (item.Kind == RepositoryItemKind.PullRequest)
        {
            throw new OutboxRefusedException(ItemRefusals.NotAnIssue);
        }

        if (item.State == RepositoryItemState.Open)
        {
            await host.CloseIssueAsync(target.Repository, target.Number, secrets, ct);
        }

        return new OutboxResult.Done();
    }
}
