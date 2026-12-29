namespace Cade.Panel.Api.Settings;

internal sealed record SaveSettingsDto(IReadOnlyList<RoleChangeDto>? Roles);
