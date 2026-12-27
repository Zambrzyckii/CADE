namespace Cade.Panel.Api.Statistics;

internal sealed record StatisticsResponseDto(
    string Period, IReadOnlyList<SlotDto> Slots, TotalsDto Totals, TotalsDto Before, IReadOnlyList<RoleSumDto> Roles,
    IReadOnlyList<StageSumDto> Stages, IReadOnlyList<DecidedPullRequestDto> PullRequests);
