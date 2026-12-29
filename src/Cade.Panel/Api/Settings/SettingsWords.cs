using Cade.Application.Agents;
using Cade.Application.Agents.RoleSettings;

namespace Cade.Panel.Api.Settings;

internal static class SettingsWords
{
    public const int ChangesListed = 20;

    public const string NotFromPage = "This request did not come from a page of the panel.";

    public const string NotRecorded =
        "The worker has not recorded its settings yet. Start the worker once, then save again.";

    public static string Refusal(AgentRole role, BrokenValue broken) =>
        $"The {AgentRoleNames.Name(role)}'s {NounOf(broken.Key)} {broken.Rule}.";

    public static string Missing(AgentRole role, string key) => Refusal(role, new BrokenValue(Key: key, Rule: "is missing"));

    public static string NotWhole(AgentRole role, string key) =>
        Refusal(role, new BrokenValue(Key: key, Rule: $"must be a whole number of at most {int.MaxValue}"));

    public static string Outdated(AgentRole role) =>
        $"The {AgentRoleNames.Name(role)}'s settings changed after this page read them. Check them and save again.";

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
