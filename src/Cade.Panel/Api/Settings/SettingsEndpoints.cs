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

        var recorded = IsRecorded(defaults);

        return new SettingsResponseDto(
            Recorded: recorded,
            Roles: recorded ? RolesOf(defaults, newest) : [],
            Models: RoleValueChecks.OfferedModels,
            Efforts: RoleValueChecks.EffortLevels,
            Changes: [.. changes.Select(SettingsChangeDto.For)]);
    }

    public static async Task<IResult> SaveAsync(SaveSettingsDto? body, IRoleSettingsStore store, CancellationToken ct)
    {
        var draft = SettingsDrafts.From(body);
        if (draft is SettingsDraft.Refused refused)
        {
            return Refused(refused.Status, refused.Error);
        }

        var changes = ((SettingsDraft.Read)draft).Changes;
        var defaults = await store.ListDefaultsAsync(ct);
        if (!IsRecorded(defaults))
        {
            return Refused(StatusCodes.Status409Conflict, SettingsWords.NotRecorded);
        }

        if (RefusalOfRule(changes, defaults) is { } refusal)
        {
            return Refused(StatusCodes.Status400BadRequest, refusal);
        }

        var newest = await store.ListNewestAsync(ct);
        var toStore = ChangesToStore(changes, defaults, newest);
        if (toStore.Count == 0)
        {
            return Results.NoContent();
        }

        var written = await store.RecordAsync(toStore, ct);

        return written switch
        {
            SettingsWriteResult.Written => Results.NoContent(),
            SettingsWriteResult.Outdated outdated => RefusedAsOutdated(outdated.Role),
            _ => throw new InvalidOperationException($"A save cannot end as {written}."),
        };
    }

    private static bool IsRecorded(IReadOnlyDictionary<AgentRole, RoleValues> defaults) =>
        AgentRoles.All.All(defaults.ContainsKey);

    private static IReadOnlyList<RoleSettingsDto> RolesOf(
        IReadOnlyDictionary<AgentRole, RoleValues> defaults, IReadOnlyList<StoredRoleValues> newest)
    {
        var rows = newest.ToDictionary(row => row.Role);

        return [.. AgentRoles.All.Select(role => RoleSettingsDto.For(role, defaults[role], rows.GetValueOrDefault(role)))];
    }

    private static IResult Refused(int status, string error) => Results.Json(new { error }, statusCode: status);

    private static string? RefusalOfRule(
        IReadOnlyList<NewRoleValues> changes, IReadOnlyDictionary<AgentRole, RoleValues> defaults)
    {
        foreach (var change in changes)
        {
            var broken = RoleValueChecks.BrokenByRow(change.Values, defaults[change.Role].Model);
            if (broken.Count > 0)
            {
                return SettingsWords.Refusal(change.Role, broken[0]);
            }
        }

        return null;
    }

    private static List<NewRoleValues> ChangesToStore(
        IReadOnlyList<NewRoleValues> changes, IReadOnlyDictionary<AgentRole, RoleValues> defaults,
        IReadOnlyList<StoredRoleValues> newest)
    {
        var rows = newest.ToDictionary(row => row.Role);
        var toStore = new List<NewRoleValues>();

        foreach (var change in changes)
        {
            var inForce = ValuesInForce.Between(defaults[change.Role], rows.GetValueOrDefault(change.Role));
            if (inForce is ValuesInForce.RowRefused || inForce.Values != change.Values)
            {
                toStore.Add(change);
            }
        }

        return toStore;
    }

    private static IResult RefusedAsOutdated(AgentRole role) =>
        Refused(StatusCodes.Status409Conflict, SettingsWords.Outdated(role));
}
