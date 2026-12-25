namespace Cade.Panel.Api;

internal sealed record NowResponseDto(
    bool LiveEvents, bool BrokerConfigured, IReadOnlyList<ActiveTaskDto> OnTheLine, int Waiting,
    IReadOnlyList<NightLineDto> LastNights);
