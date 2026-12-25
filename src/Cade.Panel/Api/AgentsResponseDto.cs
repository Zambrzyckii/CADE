namespace Cade.Panel.Api;

internal sealed record AgentsResponseDto(IReadOnlyList<RunLineDto> Runs)
{
    // The live runs first, then the newest first. Each group is a run with the line of its checks, which stays with it.
    public static AgentsResponseDto For(IEnumerable<IReadOnlyList<RunLineDto>> groups) => new(
    [
        .. groups
            .OrderByDescending(lines => lines[0].Status == RunLineDto.LiveStatus)
            .ThenByDescending(lines => lines[0].StartedAt)
            .SelectMany(lines => lines),
    ]);
}
