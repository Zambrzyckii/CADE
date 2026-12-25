namespace Cade.Panel.Api;

internal sealed record AgentsResponseDto(IReadOnlyList<RunLineDto> Runs)
{
    public static AgentsResponseDto For(IEnumerable<IReadOnlyList<RunLineDto>> groups) => new(
    [
        .. groups
            .OrderByDescending(lines => lines[0].Status == RunLineDto.LiveStatus)
            .ThenByDescending(lines => lines[0].StartedAt)
            .SelectMany(lines => lines),
    ]);
}
