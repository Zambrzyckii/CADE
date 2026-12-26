using Cade.Application.Composition;
using Cade.Application.Ports.Runs;
using Docker.DotNet;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Cade.Adapters.Docker;

public static class DockerServiceCollectionExtensions
{
    public static IServiceCollection AddDockerSandbox(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddValidatedOptions<DockerSandboxOptions, DockerSandboxOptionsValidator>(
            configuration, DockerSandboxOptions.SectionName);

        services.AddSingleton<IDockerClient>(_ => new DockerClientBuilder().Build());
        services.AddSingleton<ISandboxRuntime, DockerSandboxRuntime>();
        return services;
    }
}
