using Cade.Adapters.Postgres.Outbox;
using Cade.Adapters.Postgres.Queue;
using Cade.Adapters.Postgres.Runs;
using Cade.Application.Composition;
using Cade.Application.Ports;
using Cade.Application.Secrets;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Cade.Adapters.Postgres;

public static class PostgresServiceCollectionExtensions
{
    public static IServiceCollection AddPostgres(this IServiceCollection services, IConfiguration configuration)
    {
        if (!services.Any(descriptor => descriptor.ServiceType == typeof(IRunRecordStore)))
        {
            throw new InvalidOperationException("AddPostgres needs AddFileStorage first.");
        }

        services.AddOptions<PostgresOptions>()
            .Bind(configuration.GetSection(PostgresOptions.SectionName))
            .Validate(options => !string.IsNullOrWhiteSpace(options.ConnectionString), $"{PostgresOptions.SectionName}:ConnectionString must not be empty.")
            .Validate(options => Parse(options.ConnectionString) is not null, $"{PostgresOptions.SectionName}:ConnectionString is not a valid connection string.")
            .Validate(options => Parse(options.ConnectionString)?.Password is null, $"{PostgresOptions.SectionName}:ConnectionString must not hold a password, it comes from postgres.env.")
            .ValidateOnStart();

        services.AddKeyedSingleton(SecretStores.Database, new RequiredSecret(PostgresSecretKeys.Password));
        services.AddSingleton(provider => PostgresDataSourceFactory.Create(
            provider.GetRequiredService<IOptions<PostgresOptions>>().Value,
            provider.GetRequiredKeyedService<ISecretStore>(SecretStores.Database).Read()));
        services.AddSingleton<ISchemaMigrator, PostgresSchemaMigrator>();
        services.AddSingleton<ITaskQueue, PostgresTaskQueue>();
        services.AddSingleton<IOutboxStore, PostgresOutboxStore>();
        services.AddSingleton<IRepositoryLock, PostgresRepositoryLock>();
        services.AddSingleton<IRunEvidenceStore, PostgresRunEvidenceStore>();
        services.Decorate<IRunRecordStore>((provider, inner) => new PostgresRunRecordStore(inner, provider.GetRequiredService<NpgsqlDataSource>()));
        return services;
    }

    private static NpgsqlConnectionStringBuilder? Parse(string connectionString)
    {
        try
        {
            return new NpgsqlConnectionStringBuilder(connectionString);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }
}
