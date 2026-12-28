using Cade.Panel.Api.Commands;

namespace Cade.Panel.Api.Tasks;

internal sealed record TaskResponseDto(
    TaskLineDto Line, string Spec, IReadOnlyList<AttemptDto> Attempts, CommandOfferDto? Commands,
    IReadOnlyList<NoteDto> Notes, string? PullRequestText);
