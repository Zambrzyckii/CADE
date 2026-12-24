namespace Cade.Panel.Api;

internal sealed record NowResponseDto(
    bool LiveEvents, IReadOnlyList<ActiveTaskDto> OnTheLine, int Waiting, IReadOnlyList<NightLineDto> LastNights);
