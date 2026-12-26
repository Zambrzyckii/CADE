using Cade.Domain.Secrets;
using Microsoft.Extensions.Options;
using Octokit;

namespace Cade.Adapters.GitHub;

internal sealed class GitHubClients(IOptions<GitHubOptions> options)
{
    private const int PageSize = 100;

    public static readonly ApiOptions Paging = new() { PageSize = PageSize };

    public GitHubClient For(SecretSet secrets) =>
        new(new ProductHeaderValue("cade"), new Uri(options.Value.ApiBaseUrl))
        {
            Credentials = new Credentials(secrets.Get(GitHubSecretKeys.Token).Value)
        };
}
