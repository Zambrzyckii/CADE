using System.Collections;
using Cade.Adapters.Local.Secrets;
using Cade.Adapters.Local.Storage;
using Cade.Adapters.Postgres.Connection;
using Cade.Adapters.Postgres.Schema;
using Cade.Application.Secrets;
using Cade.Domain.Secrets;
using Dapper;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace Cade.Tests.Support.Database;

public sealed class PostgresTestDatabase : IAsyncDisposable
{
    public const string ServerConnectionString = "Host=127.0.0.1;Port=55432;Database=cade;Username=cade";

    private readonly SecretSet _secrets;
    private bool _disposed;

    private PostgresTestDatabase(string databaseName, NpgsqlDataSource dataSource, SecretSet secrets)
    {
        DatabaseName = databaseName;
        DataSource = dataSource;
        _secrets = secrets;
    }

    // The file with the password of the server, whether it exists or not.
    public static string PasswordFile => FindPasswordFile();

    public NpgsqlDataSource DataSource { get; }

    public string DatabaseName { get; }

    public string ConnectionString =>
        new NpgsqlConnectionStringBuilder(ServerConnectionString) { Database = DatabaseName }.ConnectionString;

    public static async Task<PostgresTestDatabase> CreateAsync(bool migrate = true)
    {
        var secrets = LoadPassword();
        var name = "cade_test_" + Guid.NewGuid().ToString("N");
        await RunOnServerAsync(secrets, $"create database {name}");

        var connectionString = new NpgsqlConnectionStringBuilder(ServerConnectionString) { Database = name }.ConnectionString;
        var dataSource = PostgresDataSourceFactory.Create(new PostgresOptions { ConnectionString = connectionString }, secrets);
        var database = new PostgresTestDatabase(name, dataSource, secrets);
        if (migrate)
        {
            try
            {
                await new PostgresSchemaMigrator(dataSource, NullLogger<PostgresSchemaMigrator>.Instance).MigrateAsync(
                    CancellationToken.None);
            }
            catch
            {
                await database.DisposeAsync();
                throw;
            }
        }

        return database;
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        await DataSource.DisposeAsync();
        await RunOnServerAsync(_secrets, $"drop database {DatabaseName} with (force)");
    }

    private static string FindPasswordFile()
    {
        var environment = Environment.GetEnvironmentVariables()
            .Cast<DictionaryEntry>()
            .ToDictionary(entry => (string)entry.Key, entry => (string?)entry.Value);
        return StorageLayout.Resolve(new StorageOptions(), environment).PostgresEnvFile;
    }

    private static SecretSet LoadPassword()
    {
        if (!File.Exists(PasswordFile))
        {
            throw new InvalidOperationException(
                $"The database password file '{PasswordFile}' does not exist. Create it as described in docs/operations/setup.md, section \"Database\".");
        }

        return new SecretsFileStore(PasswordFile, [new RequiredSecret(PostgresSecretKeys.Password)]).Read();
    }

    private static async Task RunOnServerAsync(SecretSet secrets, string sql)
    {
        await using var server = PostgresDataSourceFactory.Create(
            new PostgresOptions { ConnectionString = ServerConnectionString }, secrets);
        try
        {
            await using var connection = await server.OpenConnectionAsync();
            await connection.ExecuteAsync(sql);
        }
        catch (NpgsqlException error) when (error is not PostgresException)
        {
            throw new InvalidOperationException(
                "cade-postgres did not accept the connection. Start it with: docker compose -f deploy/compose.yaml up -d --wait",
                error);
        }
    }
}
