using Cade.Application.Agents;
using Cade.Application.Agents.RoleSettings;

namespace Cade.Panel.Api.Settings;

internal static class SettingsDrafts
{
    public static SettingsDraft From(SaveSettingsDto? body)
    {
        if (NamedChangesOf(body) is not { } named)
        {
            return Wrong(SettingsWords.NotFromPage);
        }

        foreach (var (role, change) in named)
        {
            if (MissingKeyOf(change) is { } key)
            {
                return Wrong(SettingsWords.Missing(role, key));
            }
        }

        foreach (var (role, change) in named)
        {
            if (KeyOfNoWholeNumber(change) is { } key)
            {
                return Wrong(SettingsWords.NotWhole(role, key));
            }
        }

        return new SettingsDraft.Read([.. named.Select(pair => NewValuesOf(pair.Role, pair.Change))]);
    }

    private static List<(AgentRole Role, RoleChangeDto Change)>? NamedChangesOf(SaveSettingsDto? body)
    {
        if (body?.Roles is not { Count: > 0 } changes)
        {
            return null;
        }

        var named = new List<(AgentRole Role, RoleChangeDto Change)>();

        foreach (var change in changes)
        {
            if (change?.Role is not { } word || !AgentRoleNames.TryParse(word, out var role))
            {
                return null;
            }

            if (named.Exists(earlier => earlier.Role == role))
            {
                return null;
            }

            named.Add((role, change));
        }

        return named;
    }

    private static SettingsDraft.Refused Wrong(string error) => new(StatusCodes.Status400BadRequest, error);

    private static string? MissingKeyOf(RoleChangeDto change) => change switch
    {
        { Model: null } => nameof(AgentProfileOptions.Model),
        { Effort: null } => nameof(AgentProfileOptions.Effort),
        { MaxTurns: null } => nameof(AgentProfileOptions.MaxTurns),
        { MaxBudgetUsd: null } => nameof(AgentProfileOptions.MaxBudgetUsd),
        { TimeoutSeconds: null } => nameof(AgentProfileOptions.TimeoutSeconds),
        _ => null,
    };

    private static string? KeyOfNoWholeNumber(RoleChangeDto change)
    {
        if (!IsInt(change.MaxTurns!.Value))
        {
            return nameof(AgentProfileOptions.MaxTurns);
        }

        return IsInt(change.TimeoutSeconds!.Value) ? null : nameof(AgentProfileOptions.TimeoutSeconds);
    }

    private static bool IsInt(decimal number) =>
        decimal.IsInteger(number) && number >= int.MinValue && number <= int.MaxValue;

    private static NewRoleValues NewValuesOf(AgentRole role, RoleChangeDto change)
    {
        var values = new RoleValues(
            Model: change.Model!,
            Effort: change.Effort!,
            MaxTurns: (int)change.MaxTurns!.Value,
            MaxBudgetUsd: change.MaxBudgetUsd!.Value,
            TimeoutSeconds: (int)change.TimeoutSeconds!.Value);

        return new NewRoleValues(role, change.Basis, values);
    }
}
