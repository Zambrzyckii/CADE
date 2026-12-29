using Cade.Application.Ports.Runs;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cade.Application.Agents.RoleSettings;

public sealed class RoleProfiles(
    IOptionsMonitor<AgentProfileOptions> options, IRoleSettingsStore store, ILogger<RoleProfiles> logger)
{
    public async Task<RoleValues> CurrentAsync(AgentRole role, CancellationToken ct)
    {
        var file = FileValuesOf(role);
        var row = await store.FindNewestAsync(role, ct);
        var inForce = ValuesInForce.Between(file, row);

        if (inForce is ValuesInForce.RowRefused refused)
        {
            var first = refused.Broken[0];
            Log.StoredRowRefused(logger, refused.Row.Id, AgentRoleNames.Name(role), first.Key, first.Rule);
        }

        return inForce.Values;
    }

    public Task RecordDefaultsAsync(CancellationToken ct) =>
        store.RecordDefaultsAsync(AgentRoles.All.ToDictionary(role => role, FileValuesOf), ct);

    private RoleValues FileValuesOf(AgentRole role) => RoleValues.From(options.Get(AgentRoles.SectionOf(role)));
}
