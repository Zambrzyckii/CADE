using System.Collections;
using Cade.Adapters.Local.Harness;
using Cade.Adapters.Local.PackageLocks;
using Cade.Adapters.Local.Runs;
using Cade.Adapters.Local.Secrets;
using Cade.Adapters.Local.Storage;
using Cade.Adapters.Local.WorkspaceGit;
using Cade.Adapters.Local.Workspaces;
using Cade.Application.Ports;
using Cade.Application.Secrets;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Cade.Adapters.Local;

public static class LocalServiceCollectionExtensions
{
    public static IServiceCollection AddFileStorage(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<StorageOptions>().Bind(configuration.GetSection(StorageOptions.SectionName));

        var environment = Environment.GetEnvironmentVariables()
            .Cast<DictionaryEntry>()
            .ToDictionary(entry => (string)entry.Key, entry => (string?)entry.Value);
        services.AddSingleton(provider =>
            StorageLayout.Resolve(provider.GetRequiredService<IOptions<StorageOptions>>().Value, environment));
        services.AddSingleton(provider => new RunDirectoryLayout(provider.GetRequiredService<StorageLayout>().Runs));
        services.AddSingleton<ISecretStore>(provider => new SecretsFileStore(
            provider.GetRequiredService<StorageLayout>().SecretsFile, provider.GetServices<RequiredSecret>()));
        services.AddKeyedSingleton<ISecretStore>(SecretStores.Postgres, (provider, _) => new SecretsFileStore(
            provider.GetRequiredService<StorageLayout>().PostgresEnvFile, provider.GetKeyedServices<RequiredSecret>(SecretStores.Postgres)));
        services.AddSingleton<IRunOutputStore, FileRunOutputStore>();
        services.AddSingleton<IRunRecordStore, FileRunRecordStore>();
        services.AddSingleton<IHandoffStore, FileHandoffStore>();
        return services;
    }

    public static IServiceCollection AddGitWorkspaces(this IServiceCollection services)
    {
        if (!services.Any(descriptor => descriptor.ServiceType == typeof(StorageLayout)))
        {
            throw new InvalidOperationException("AddGitWorkspaces needs AddFileStorage first.");
        }

        services.AddSingleton<IWorkspaceStore, GitWorkspaceStore>();
        services.AddSingleton<IWorkspaceGit, LibGit2WorkspaceGit>();
        services.AddSingleton<IPackageLockReader, NpmPackageLockReader>();
        return services;
    }

    public static IServiceCollection AddGitHarness(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<HarnessOptions>()
            .Bind(configuration.GetSection(HarnessOptions.SectionName))
            .Validate(options => !string.IsNullOrWhiteSpace(options.Path), $"{HarnessOptions.SectionName}:Path must not be empty.")
            .ValidateOnStart();

        services.AddSingleton(provider =>
        {
            var root = provider.GetRequiredService<IOptions<HarnessOptions>>().Value.ResolvePath(Directory.GetCurrentDirectory());
            return new HarnessLayout(root, new ProjectRouter(root));
        });
        services.AddSingleton<IHarness, GitHarness>();
        services.AddSingleton<IAutonomyPolicy, HarnessAutonomyPolicy>();
        services.AddSingleton<ICommitAuthorSource, GitConfigCommitAuthor>();
        return services;
    }
}
