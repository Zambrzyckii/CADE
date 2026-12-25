using Cade.Application.Ports;

namespace Cade.Application.Tasks;

internal static class SecretRedaction
{
    public const string WithheldReason = "reason redacted because the secrets could not be loaded";

    /// <summary>
    /// When the secrets cannot be loaded, the function gives fallback for every text, so no unredacted text is stored.
    /// </summary>
    public static Func<string, string> For(ISecretStore secrets, string fallback) =>
        secrets.TryRead(out var loaded, out _) ? loaded.Redact : _ => fallback;
}
