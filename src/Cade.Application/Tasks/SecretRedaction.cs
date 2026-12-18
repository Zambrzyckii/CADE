using Cade.Application.Ports;

namespace Cade.Application.Tasks;

internal static class SecretRedaction
{
    public const string WithheldReason = "reason redacted because the secrets could not be loaded";

    // Loads the secrets once with TryRead. When they cannot be loaded, every text is replaced by the fallback, so no
    // unredacted text reaches the database.
    public static Func<string, string> For(ISecretStore secrets, string fallback) =>
        secrets.TryRead(out var loaded, out _) ? loaded.Redact : _ => fallback;
}
