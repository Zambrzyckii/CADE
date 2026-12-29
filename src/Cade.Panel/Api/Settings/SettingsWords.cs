using Cade.Application.Agents;
using Cade.Application.Agents.RoleSettings;

namespace Cade.Panel.Api.Settings;

internal static class SettingsWords
{
    public const int ChangesListed = 20;

    public static string Refusal(AgentRole role, BrokenValue broken) =>
        $"The {AgentRoleNames.Name(role)}'s {NounOf(broken.Key)} {broken.Rule}.";

    private static string NounOf(string key) => key switch
    {
        nameof(AgentProfileOptions.Model) => "model",
        nameof(AgentProfileOptions.Effort) => "effort",
        nameof(AgentProfileOptions.MaxTurns) => "number of turns",
        nameof(AgentProfileOptions.MaxBudgetUsd) => "budget in USD",
        nameof(AgentProfileOptions.TimeoutSeconds) => "time limit in seconds",
        _ => throw new ArgumentOutOfRangeException(nameof(key), key, "Unknown value of a role."),
    };
}
