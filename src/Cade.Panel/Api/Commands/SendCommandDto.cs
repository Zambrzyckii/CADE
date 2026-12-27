namespace Cade.Panel.Api.Commands;

internal sealed record SendCommandDto(int? Attempt, string? Kind, string? Text, string? Form);
