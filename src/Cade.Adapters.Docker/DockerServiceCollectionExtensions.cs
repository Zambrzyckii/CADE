using Cade.Application.Ports;
using Docker.DotNet;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Cade.Adapters.Docker;

public static class DockerServiceCollectionExtensions
{
    public static IServiceCollection AddDockerSandbox(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<DockerSandboxOptions>()
            .Bind(configuration.GetSection(DockerSandboxOptions.SectionName))
            .Validate(options => !string.IsNullOrWhiteSpace(options.Network), $"{DockerSandboxOptions.SectionName}:Network must not be empty.")
            .Validate(options => IsHttpUrl(options.ProxyUrl), $"{DockerSandboxOptions.SectionName}:ProxyUrl must be an absolute http URL.")
            .Validate(options => !string.IsNullOrWhiteSpace(options.ProxyContainer), $"{DockerSandboxOptions.SectionName}:ProxyContainer must not be empty.")
            .ValidateOnStart();

        services.AddSingleton<IDockerClient>(_ => new DockerClientBuilder().Build());
        services.AddSingleton<ISandboxRuntime, DockerSandboxRuntime>();
        return services;
    }

    private static bool IsHttpUrl(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttp;
}
