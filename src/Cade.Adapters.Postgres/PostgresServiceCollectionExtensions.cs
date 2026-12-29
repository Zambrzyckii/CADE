using Cade.Adapters.Postgres.Connection;
using Cade.Adapters.Postgres.Delivery;
using Cade.Adapters.Postgres.Findings;
using Cade.Adapters.Postgres.Intake;
using Cade.Adapters.Postgres.Night;
using Cade.Adapters.Postgres.Outbox;
using Cade.Adapters.Postgres.Panel;
using Cade.Adapters.Postgres.Panel.Commands;
using Cade.Adapters.Postgres.Panel.Items;
using Cade.Adapters.Postgres.Panel.Statistics;
using Cade.Adapters.Postgres.Panel.Timelines;
using Cade.Adapters.Postgres.Queue;
using Cade.Adapters.Postgres.RepositoryCopy;
using Cade.Adapters.Postgres.RoleSettings;
using Cade.Adapters.Postgres.Runs;
using Cade.Adapters.Postgres.Schema;
using Cade.Adapters.Postgres.Telemetry;
using Cade.Adapters.Postgres.Workspaces;
using Cade.Application;
using Cade.Application.Composition;
using Cade.Application.Ports;
using Cade.Application.Ports.Night;
using Cade.Application.Ports.Panel;
using Cade.Application.Ports.Repositories;
using Cade.Application.Ports.Runs;
using Cade.Application.Ports.Tasks;
using Cade.Application.Secrets;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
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

        services.AddValidatedOptions<PostgresOptions, PostgresOptionsValidator>(configuration, PostgresOptions.SectionName);

        services.AddRequiredSecret(PostgresSecretKeys.Password, SecretStores.Postgres);
        services.AddSingleton(provider => PostgresDataSourceFactory.Create(
            provider.GetRequiredService<IOptions<PostgresOptions>>().Value,
            provider.GetRequiredKeyedService<ISecretStore>(SecretStores.Postgres).Read()));
        services.AddSingleton<ISchemaMigrator, PostgresSchemaMigrator>();
        services.AddSingleton<ITaskQueue, PostgresTaskQueue>();
        services.AddSingleton<IDeliveryLedger, PostgresDeliveryLedger>();
        services.AddSingleton<IIssueLedger, PostgresIssueLedger>();
        services.AddSingleton<IOutboxStore, PostgresOutboxStore>();
        services.AddSingleton<IRepositoryLock, PostgresRepositoryLock>();
        services.AddSingleton<IRepositoryCopyStore, PostgresRepositoryCopyStore>();
        services.AddSingleton<IRunEvidenceStore, PostgresRunEvidenceStore>();
        services.Replace(ServiceDescriptor.Singleton<IRoleSettingsStore, PostgresRoleSettingsStore>());
        services.AddSingleton<IFindingStore, PostgresFindingStore>();
        services.AddSingleton<IJobLedger, PostgresJobLedger>();
        services.AddSingleton<IPanelQueries, PostgresPanelQueries>();
        services.AddSingleton<ISpanStore, PostgresSpanStore>();
        services.AddSingleton<ISpanQueries, PostgresSpanQueries>();
        services.AddSingleton<IStatisticsQueries, PostgresStatisticsQueries>();
        services.AddSingleton<ICommandQueries, PostgresCommandQueries>();
        services.AddSingleton<IRepositoryCopyQueries, PostgresRepositoryCopyQueries>();
        services.Decorate<IRunRecordStore>((provider, inner) =>
            new PostgresRunRecordStore(inner, provider.GetRequiredService<NpgsqlDataSource>()));
        return services;
    }
}
