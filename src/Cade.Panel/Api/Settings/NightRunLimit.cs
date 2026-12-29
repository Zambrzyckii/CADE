using Cade.Application.Agents;
using Cade.Application.Agents.RoleSettings;
using Cade.Application.Ports.Runs;
using Cade.Panel.Hosting;
using Microsoft.Extensions.Options;

namespace Cade.Panel.Api.Settings;

internal static class NightRunLimit
{
    public static TimeSpan Longest(int floorSeconds, RoleValues? sweep, RoleValues? triage)
    {
        var ofRoles = Math.Max(sweep?.TimeoutSeconds ?? 0, triage?.TimeoutSeconds ?? 0);

        return TimeSpan.FromSeconds(Math.Max(floorSeconds, ofRoles));
    }

    public static async Task<TimeSpan> ReadAsync(IOptions<PanelOptions> options, IRoleSettingsStore store, CancellationToken ct)
    {
        var defaults = await store.ListDefaultsAsync(ct);
        var newest = await store.ListNewestAsync(ct);

        var sweep = InForce(AgentRole.Sweep, defaults, newest);
        var triage = InForce(AgentRole.Triage, defaults, newest);

        return Longest(floorSeconds: options.Value.NightRunLimitSeconds, sweep: sweep, triage: triage);
    }

    private static RoleValues? InForce(
        AgentRole role, IReadOnlyDictionary<AgentRole, RoleValues> defaults, IReadOnlyList<StoredRoleValues> newest)
    {
        if (!defaults.TryGetValue(role, out var file))
        {
            return null;
        }

        return ValuesInForce.Between(file, newest.FirstOrDefault(row => row.Role == role)).Values;
    }
}
