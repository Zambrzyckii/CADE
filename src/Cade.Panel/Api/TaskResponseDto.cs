namespace Cade.Panel.Api;

internal sealed record TaskResponseDto(TaskLineDto Line, string Spec, IReadOnlyList<AttemptDto> Attempts);
