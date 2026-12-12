using Cade.Application;
using Cade.Application.Ports;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Cade.Adapters.GitHub;

public static class GitHubServiceCollectionExtensions
{
    public static IServiceCollection AddGitHubDelivery(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<GitHubOptions>()
            .Bind(configuration.GetSection(GitHubOptions.SectionName))
            .Validate(options => options.CloneUrlTemplate.Contains("{0}", StringComparison.Ordinal), $"{GitHubOptions.SectionName}:CloneUrlTemplate must contain {{0}}.")
            .Validate(options => IsHttpsUrl(options.ApiBaseUrl), $"{GitHubOptions.SectionName}:ApiBaseUrl must be an absolute https URL.")
            .ValidateOnStart();

        services.AddSingleton<IRepositoryHost, GitHubRepositoryHost>();
        return services.AddRequiredSecret(GitHubSecretKeys.Token);
    }

    private static bool IsHttpsUrl(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps;
}
