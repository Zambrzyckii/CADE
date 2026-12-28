using Cade.Panel.Api.Commands;
using Cade.Panel.Api.ItemActions;
using Cade.Panel.Api.Tasks;

namespace Cade.Panel.Api.Decisions;

internal sealed record CardDto(
    string Kind, DateTimeOffset Since, TaskRefDto? Task, string Repository, string? Link, string Who, string? Reason,
    string? Text, string? Path, IReadOnlyList<string> FailedRungs, IReadOnlyList<string> ReviewReasons,
    IReadOnlyList<SplitChildDto> Children, int? PullRequest, CommandOfferDto? Commands,
    ItemOfferDto? Item);
