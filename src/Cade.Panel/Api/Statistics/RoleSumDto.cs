namespace Cade.Panel.Api.Statistics;

internal sealed record RoleSumDto(string Role, int Runs, int WentWrong, long? MedianMs, decimal CostUsd);
