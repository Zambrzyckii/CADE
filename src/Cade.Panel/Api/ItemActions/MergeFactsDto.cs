namespace Cade.Panel.Api.ItemActions;

internal sealed record MergeFactsDto(
    string Head, string BaseBranch, string? Checks, string? Gate, IReadOnlyList<string> ReviewReasons, bool? ReadThisCommit,
    string ChangesUrl);
