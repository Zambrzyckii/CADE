namespace Cade.Panel.Api.Settings;

internal sealed record RoleChangeDto(
    string? Role, long? Basis, string? Model, string? Effort, decimal? MaxTurns, decimal? MaxBudgetUsd,
    decimal? TimeoutSeconds);
