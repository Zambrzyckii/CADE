namespace Cade.Panel.Api;

internal sealed record AgentsResponseDto(IReadOnlyList<RunLineDto> Runs)
{
    /// <summary>Each group is one run followed by the line of its checks. The order moves a group as a whole.</summary>
    public static AgentsResponseDto For(IEnumerable<IReadOnlyList<RunLineDto>> groups) => new(
    [
        .. groups
            .OrderByDescending(lines => lines[0].Status == RunLineDto.LiveStatus)
            .ThenByDescending(lines => lines[0].StartedAt)
            .SelectMany(lines => lines),
    ]);
}
