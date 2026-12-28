namespace Cade.Panel.Api.ItemActions;

internal sealed record SendActionDto(
    string? Kind, string? Text, IReadOnlyList<string>? Add, IReadOnlyList<string>? Remove, string? Head,
    string? BaseBranch, string? Form);
