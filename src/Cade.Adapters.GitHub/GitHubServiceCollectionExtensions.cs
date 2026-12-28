using Cade.Adapters.GitHub.Items;
using Cade.Application;
using Cade.Application.Composition;
using Cade.Application.Ports.Repositories;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Cade.Adapters.GitHub;

public static class GitHubServiceCollectionExtensions
{
    public static IServiceCollection AddGitHubDelivery(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddValidatedOptions<GitHubOptions, GitHubOptionsValidator>(configuration, GitHubOptions.SectionName);

        services.AddSingleton<IRepositoryHost, GitHubRepositoryHost>();
        services.AddSingleton<IItemHost, GitHubItemHost>();
        return services.AddRequiredSecret(GitHubSecretKeys.Token);
    }
}
