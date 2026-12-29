using Cade.Application.Agents.RoleSettings;

namespace Cade.Panel.Api.Settings;

internal abstract record SettingsDraft
{
    public sealed record Refused(int Status, string Error) : SettingsDraft;

    public sealed record Read(IReadOnlyList<NewRoleValues> Changes) : SettingsDraft;
}
