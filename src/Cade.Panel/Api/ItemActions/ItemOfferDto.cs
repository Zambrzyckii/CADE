namespace Cade.Panel.Api.ItemActions;

internal sealed record ItemOfferDto(
    string Repository, int Number, string Kind, string Title, bool Finding, IReadOnlyList<string> Takes, string? Hold,
    MergeFactsDto? Merge, SentItemActionDto? Sent);
