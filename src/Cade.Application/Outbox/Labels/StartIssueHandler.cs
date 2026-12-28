using Cade.Application.Intake.Labels;
using Cade.Application.Outbox.Dispatch;
using Cade.Application.Outbox.Items;
using Cade.Application.Ports.Repositories;
using Cade.Domain.Repositories.Items;
using Cade.Domain.Secrets;

namespace Cade.Application.Outbox.Labels;

public sealed class StartIssueHandler(IItemHost items, IRepositoryHost host) : IOutboxHandler
{
    public OutboxActionType Type => OutboxActionType.StartIssue;

    public async Task<OutboxResult> ExecuteAsync(OutboxAction action, SecretSet secrets, CancellationToken ct)
    {
        var target = ((StartIssuePayload)action.Payload).Item;
        var item = await items.FindItemAsync(target, secrets, ct)
            ?? throw new OutboxRefusedException(ItemRefusals.Gone);
        if (item.Kind == RepositoryItemKind.PullRequest)
        {
            throw new OutboxRefusedException(ItemRefusals.NotAnIssue);
        }

        if (item.State != RepositoryItemState.Open)
        {
            throw new OutboxRefusedException(ItemRefusals.NotOpen);
        }

        if (item.Labels.Contains(AgentLabels.Start, StringComparer.OrdinalIgnoreCase))
        {
            return new OutboxResult.Done();
        }

        var account = await host.IdentityAsync(secrets, ct);
        if (item.Author.Id != account.Id)
        {
            throw new OutboxRefusedException(ItemRefusals.OtherAccount);
        }

        await items.AddStartLabelAsync(target, secrets, ct);

        return new OutboxResult.Done();
    }
}
