namespace Cade.Panel.Api.Commands;

internal sealed record SentCommandDto(string Kind, string State, DateTimeOffset Since, string? Error, string? Url);
