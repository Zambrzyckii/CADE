namespace Cade.Panel.Api.Statistics;

internal sealed record StageSumDto(string State, int Times, long MedianMs, long TotalMs);
