using Cade.Application.Ports.Panel;

namespace Cade.Panel.Api.Decisions;

internal static class DecisionsEndpoints
{
    public static async Task<DecisionsResponseDto> DecisionsAsync(IPanelQueries queries, CancellationToken ct)
    {
        var waiting = await queries.ListWaitingAsync(ct);
        return new DecisionsResponseDto([.. waiting.Select(WaitingCards.For)]);
    }
}
