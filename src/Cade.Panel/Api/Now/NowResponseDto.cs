using Cade.Panel.Api.Nights;

namespace Cade.Panel.Api.Now;

internal sealed record NowResponseDto(
    bool LiveEvents, bool BrokerConfigured, IReadOnlyList<ActiveTaskDto> OnTheLine, int Waiting,
    IReadOnlyList<NightLineDto> LastNights);
