using Cade.Application.Sandbox;

namespace Cade.Application.Verification;

public sealed record SidecarDefinition(
    string Name,
    ImageReference Image,
    IReadOnlyDictionary<string, string> Environment,
    IReadOnlyList<string> Ready,
    IReadOnlyList<string> Tmpfs,
    ResourceLimits Limits,
    string ConnectionVariable,
    string ConnectionValue)
{
    public const string PasswordPlaceholder = "{password}";
}
