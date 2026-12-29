namespace Cade.Panel.Api.Settings;

internal sealed record SettingsResponseDto(
    bool Recorded,
    IReadOnlyList<RoleSettingsDto> Roles,
    IReadOnlyList<string> Models,
    IReadOnlyList<string> Efforts,
    IReadOnlyList<SettingsChangeDto> Changes);
