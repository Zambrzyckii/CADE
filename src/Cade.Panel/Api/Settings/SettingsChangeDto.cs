using Cade.Application.Agents;
using Cade.Application.Agents.RoleSettings;

namespace Cade.Panel.Api.Settings;

internal sealed record SettingsChangeDto(
    long Id,
    string Role,
    string Model,
    string Effort,
    int MaxTurns,
    decimal MaxBudgetUsd,
    int TimeoutSeconds,
    DateTimeOffset ChangedAt)
{
    public static SettingsChangeDto For(StoredRoleValues row) => new(
        Id: row.Id,
        Role: AgentRoleNames.Name(row.Role),
        Model: row.Values.Model,
        Effort: row.Values.Effort,
        MaxTurns: row.Values.MaxTurns,
        MaxBudgetUsd: row.Values.MaxBudgetUsd,
        TimeoutSeconds: row.Values.TimeoutSeconds,
        ChangedAt: row.ChangedAt);
}
