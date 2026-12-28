using Cade.Application.Panel;
using Cade.Application.Panel.Items;
using Cade.Application.Ports.Panel;
using Cade.Domain.Repositories.Items;
using Cade.Domain.Tasks;
using Cade.Panel.Api.ItemActions;

namespace Cade.Panel.Api.Decisions;

internal static class DecisionsEndpoints
{
    public static async Task<DecisionsResponseDto> DecisionsAsync(
        IPanelQueries queries, ICommandQueries commandQueries, IRepositoryCopyQueries copyQueries, TimeProvider time,
        CancellationToken ct)
    {
        var waiting = await queries.ListWaitingAsync(ct);

        TaskKey[] tasks = [.. waiting.Select(WaitingCards.TaskOf).OfType<TaskRow>().Select(task => task.Key)];
        var sent = await commandQueries.LastSentAsync(tasks, ct);

        RepositoryItemId[] wanted = [.. waiting.Select(WaitingCards.ItemOf).OfType<RepositoryItemId>()];
        var items = await copyQueries.ListItemsAmongAsync(wanted, ct);
        var actions = await copyQueries.LastSentAsync([.. items.Select(item => item.Id)], ct);
        var copied = items.ToDictionary(item => PlaceOf(item.Id));
        var now = time.GetUtcNow();

        var cards = waiting.Select(item => WaitingCards.For(item, sent, OfferOf(item, copied, actions, now), now));
        return new DecisionsResponseDto([.. cards]);
    }

    private static ItemOfferDto? OfferOf(
        WaitingItem waiting, Dictionary<(string, int), CopiedItem> copied,
        IReadOnlyDictionary<RepositoryItemId, SentItemAction> actions, DateTimeOffset now)
    {
        if (WaitingCards.ItemOf(waiting) is not { } id || !copied.TryGetValue(PlaceOf(id), out var item))
        {
            return null;
        }

        var decision = waiting is WaitingItem.Merge merge ? merge.Decision : null;
        return ItemOffer.Of(item, WaitingCards.TaskOf(waiting), decision, actions.GetValueOrDefault(item.Id), now);
    }

    private static (string, int) PlaceOf(RepositoryItemId item) =>
        (item.Repository.Value.ToLowerInvariant(), item.Number.Value);
}
