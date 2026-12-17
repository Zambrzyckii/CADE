using Cade.Domain.Secrets;

namespace Cade.Application.Delivery;

public static class SecretScanPolicy
{
    public const string AnthropicKeyPrefix = SecretPatterns.AnthropicKeyPrefix;
    public const string AnthropicKeyLabel = "Anthropic key prefix";

    public static IReadOnlyList<SecretNeedle> NeedlesFor(SecretSet secrets) =>
        [
            .. secrets.All.Select(secret => new SecretNeedle(secret.Key.Value, secret.Value)),
            new SecretNeedle(AnthropicKeyLabel, AnthropicKeyPrefix),
        ];
}
