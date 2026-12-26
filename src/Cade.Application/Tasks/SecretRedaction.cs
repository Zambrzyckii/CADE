using Cade.Application.Ports;

namespace Cade.Application.Tasks;

internal static class SecretRedaction
{
    // One line without a vertical bar, as a summary and a task reason need.
    public const string WithheldReason = "reason redacted because the secrets could not be loaded";

    // When the secrets cannot be loaded, every text becomes fallback, so no unredacted text is stored.
    public static Func<string, string> For(ISecretStore secrets, string fallback) =>
        secrets.TryRead(out var loaded, out _) ? loaded.Redact : _ => fallback;
}
