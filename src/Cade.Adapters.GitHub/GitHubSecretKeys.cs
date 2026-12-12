using Cade.Domain.Secrets;

namespace Cade.Adapters.GitHub;

public static class GitHubSecretKeys
{
    public static readonly SecretKey Token = SecretKey.Parse("CADE_GITHUB_TOKEN");
}
