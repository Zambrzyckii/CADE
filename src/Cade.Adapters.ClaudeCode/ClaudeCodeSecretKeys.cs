using Cade.Domain.Secrets;

namespace Cade.Adapters.ClaudeCode;

public static class ClaudeCodeSecretKeys
{
    public static readonly SecretKey OAuthToken = SecretKey.Parse("CLAUDE_CODE_OAUTH_TOKEN");
}
