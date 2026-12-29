using Cade.Application.Agents;
using Cade.Application.Agents.RoleSettings;

namespace Cade.Panel.Api.Settings;

internal sealed record RoleSettingsDto(
    string Role,
    string Model,
    string Effort,
    int MaxTurns,
    decimal MaxBudgetUsd,
    int TimeoutSeconds,
    long? Basis,
    DateTimeOffset? ChangedAt,
    string FileModel,
    string? Refusal)
{
    public static RoleSettingsDto For(AgentRole role, RoleValues file, StoredRoleValues? newest)
    {
        var inForce = ValuesInForce.Between(file, newest);
        var values = inForce.Values;
        var refusal = inForce is ValuesInForce.RowRefused refused ? SettingsWords.Refusal(role, refused.Broken[0]) : null;

        return new RoleSettingsDto(
            Role: AgentRoleNames.Name(role),
            Model: values.Model,
            Effort: values.Effort,
            MaxTurns: values.MaxTurns,
            MaxBudgetUsd: values.MaxBudgetUsd,
            TimeoutSeconds: values.TimeoutSeconds,
            Basis: newest?.Id,
            ChangedAt: newest?.ChangedAt,
            FileModel: file.Model,
            Refusal: refusal);
    }
}
