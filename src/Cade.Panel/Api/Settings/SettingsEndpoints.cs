using Cade.Application.Agents;
using Cade.Application.Agents.RoleSettings;
using Cade.Application.Ports.Runs;

namespace Cade.Panel.Api.Settings;

internal static class SettingsEndpoints
{
    public static async Task<SettingsResponseDto> SettingsAsync(IRoleSettingsStore store, CancellationToken ct)
    {
        var defaults = await store.ListDefaultsAsync(ct);
        var newest = await store.ListNewestAsync(ct);
        var changes = await store.ListChangesAsync(SettingsWords.ChangesListed, ct);

        var recorded = AgentRoles.All.All(defaults.ContainsKey);

        return new SettingsResponseDto(
            Recorded: recorded,
            Roles: recorded ? RolesOf(defaults, newest) : [],
            Models: RoleValueChecks.OfferedModels,
            Efforts: RoleValueChecks.EffortLevels,
            Changes: [.. changes.Select(SettingsChangeDto.For)]);
    }

    private static IReadOnlyList<RoleSettingsDto> RolesOf(
        IReadOnlyDictionary<AgentRole, RoleValues> defaults, IReadOnlyList<StoredRoleValues> newest)
    {
        var rows = newest.ToDictionary(row => row.Role);

        return [.. AgentRoles.All.Select(role => RoleSettingsDto.For(role, defaults[role], rows.GetValueOrDefault(role)))];
    }
}
