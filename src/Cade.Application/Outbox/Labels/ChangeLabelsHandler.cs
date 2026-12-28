using Cade.Application.Outbox.Dispatch;
using Cade.Application.Outbox.Items;
using Cade.Application.Ports.Repositories;
using Cade.Domain.Repositories.Items;
using Cade.Domain.Secrets;

namespace Cade.Application.Outbox.Labels;

public sealed class ChangeLabelsHandler(IItemHost items) : IOutboxHandler
{
    public OutboxActionType Type => OutboxActionType.ChangeLabels;

    public async Task<OutboxResult> ExecuteAsync(OutboxAction action, SecretSet secrets, CancellationToken ct)
    {
        var payload = (ChangeLabelsPayload)action.Payload;
        var target = payload.Item;
        var item = await items.FindItemAsync(target, secrets, ct)
            ?? throw new OutboxRefusedException(ItemRefusals.Gone);
        if (item.State != RepositoryItemState.Open)
        {
            throw new OutboxRefusedException(ItemRefusals.NotOpen);
        }

        var known = await items.ListLabelsAsync(target.Repository, secrets, ct);
        var named = SpelledAsIn(known, payload.Add);
        var unwanted = SpelledAsIn(known, payload.Remove);

        var missing = named.Where(label => !Carries(item, label)).ToList();
        if (missing.Count > 0)
        {
            await items.AddOwnerLabelsAsync(target, missing, secrets, ct);
        }

        var present = unwanted.Where(label => Carries(item, label)).ToList();
        if (present.Count > 0)
        {
            await items.RemoveOwnerLabelsAsync(target, present, secrets, ct);
        }

        return new OutboxResult.Done();
    }

    private static List<OwnerLabel> SpelledAsIn(IReadOnlyList<string> known, IReadOnlyList<OwnerLabel> labels) =>
        [.. labels.Select(label => SpellingOf(known, label))];

    private static OwnerLabel SpellingOf(IReadOnlyList<string> known, OwnerLabel label)
    {
        var spelling = known.FirstOrDefault(name => string.Equals(name, label.Value, StringComparison.OrdinalIgnoreCase))
            ?? throw new OutboxRefusedException(ItemRefusals.UnknownLabel(label.Value));

        return OwnerLabel.Parse(spelling);
    }

    private static bool Carries(RepositoryItemSnapshot item, OwnerLabel label) =>
        item.Labels.Contains(label.Value, StringComparer.OrdinalIgnoreCase);
}
