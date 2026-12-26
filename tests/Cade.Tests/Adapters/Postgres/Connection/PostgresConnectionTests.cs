using System.Runtime.Versioning;
using Cade.Adapters.Local.Secrets;
using Cade.Adapters.Postgres.Connection;
using Cade.Application.Secrets;
using Dapper;
using Npgsql;

namespace Cade.Tests.Adapters.Postgres.Connection;

[Trait("Category", "Postgres")]
[SupportedOSPlatform("linux")]
public sealed class PostgresConnectionTests : IAsyncLifetime
{
    private readonly TempDir _dir = new();
    private PostgresTestDatabase _database = null!;

    public async ValueTask InitializeAsync() => _database = await PostgresTestDatabase.CreateAsync();

    public async ValueTask DisposeAsync()
    {
        if (_database is not null)
        {
            await _database.DisposeAsync();
        }

        _dir.Dispose();
    }

    [Fact]
    public async Task Data_source_connects_with_the_password_file()
    {
        await using var connection = await _database.DataSource.OpenConnectionAsync(TestContext.Current.CancellationToken);

        var result = await connection.ExecuteScalarAsync<int>("select 1");

        Assert.Equal(1, result);
    }

    [Fact]
    public async Task Wrong_password_error_does_not_contain_the_password()
    {
        var path = Path.Combine(_dir.Path, "postgres.env");
        File.WriteAllText(path, "POSTGRES_PASSWORD=wrong-test-password\n");
        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        var secrets = new SecretsFileStore(path, [new RequiredSecret(PostgresSecretKeys.Password)]).Read();
        var options = new PostgresOptions { ConnectionString = PostgresTestDatabase.ServerConnectionString };
        await using var dataSource = PostgresDataSourceFactory.Create(options, secrets);

        var error = await Assert.ThrowsAsync<PostgresException>(
            async () => await dataSource.OpenConnectionAsync(TestContext.Current.CancellationToken));

        Assert.Equal("28P01", error.SqlState);
        Assert.DoesNotContain("wrong-test-password", error.Message, StringComparison.Ordinal);
    }
}
