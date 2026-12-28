namespace Cade.Panel.Api.ItemActions;

internal sealed record SentItemActionDto(string Kind, string State, DateTimeOffset Since, string? Error, string? Url);
