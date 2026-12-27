using Cade.Application.Panel;
using Cade.Application.Ports.Panel;
using Cade.Domain.Tasks;

namespace Cade.Panel.Api.Decisions;

internal static class DecisionsEndpoints
{
    public static async Task<DecisionsResponseDto> DecisionsAsync(
        IPanelQueries queries, ICommandQueries commandQueries, TimeProvider time, CancellationToken ct)
    {
        var waiting = await queries.ListWaitingAsync(ct);

        TaskKey[] tasks = [.. waiting.Select(WaitingCards.TaskOf).OfType<TaskRow>().Select(task => task.Key)];
        var sent = await commandQueries.LastSentAsync(tasks, ct);
        var now = time.GetUtcNow();

        return new DecisionsResponseDto([.. waiting.Select(item => WaitingCards.For(item, sent, now))]);
    }
}
