using System.Runtime.Versioning;
using Cade.Adapters.ClaudeCode;
using Cade.Adapters.GitHub;
using Cade.Adapters.Local;
using Cade.Adapters.Postgres;
using Cade.Adapters.Postgres.Connection;
using Cade.Adapters.Postgres.Runs;
using Cade.Application;
using Cade.Application.Ports;
using Cade.Application.Ports.Runs;
using Cade.Application.Secrets;
using Cade.Domain.Errors;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Cade.Tests.Adapters.Postgres;

[SupportedOSPlatform("linux")]
public sealed class PostgresModuleTests : IDisposable
{
    private const string ValidConnectionString = "Host=127.0.0.1;Port=55432;Database=cade;Username=cade";
    private const string RunSecrets = "CLAUDE_CODE_OAUTH_TOKEN=test-claude-token\nCADE_GITHUB_TOKEN=test-github-token\n";

    private readonly TempDir _dir = new();

    public void Dispose() => _dir.Dispose();

    private string WritePrivate(string name, string content)
    {
        var path = Path.Combine(_dir.Path, name);
        File.WriteAllText(path, content);
        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        return path;
    }

    private ServiceProvider Compose(string connectionString, string? secretsFile = null, string? postgresEnvFile = null)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Cade:Storage:DataRoot"] = _dir.Path,
                ["Cade:Storage:SecretsFile"] = secretsFile ?? Path.Combine(_dir.Path, "secrets.env"),
                ["Cade:Storage:PostgresEnvFile"] = postgresEnvFile ?? Path.Combine(_dir.Path, "postgres.env"),
                ["Cade:Postgres:ConnectionString"] = connectionString,
            })
            .Build();
        return new ServiceCollection()
            .AddLogging()
            .AddRequiredSecret(ClaudeCodeSecretKeys.OAuthToken)
            .AddRequiredSecret(GitHubSecretKeys.Token)
            .AddFileStorage(configuration)
            .AddPostgres(configuration)
            .BuildServiceProvider();
    }

    [Fact]
    public void Connection_string_with_a_password_is_refused()
    {
        using var provider = Compose("Password=test-db-secret;Host=127.0.0.1");

        var error = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IStartupValidator>().Validate());

        Assert.Contains("must not hold a password", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("test-db-secret", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Empty_connection_string_is_refused()
    {
        using var provider = Compose("");

        var error = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IStartupValidator>().Validate());

        Assert.Contains("Cade:Postgres:ConnectionString must not be empty", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Connection_string_that_does_not_parse_is_refused_without_echoing_it()
    {
        using var provider = Compose("Host=127.0.0.1;Port=not-a-number;Secret-Looking-Text");

        var error = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IStartupValidator>().Validate());

        Assert.Contains("is not a valid connection string", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Secret-Looking-Text", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Valid_connection_string_passes_validation()
    {
        using var provider = Compose(ValidConnectionString);

        provider.GetRequiredService<IStartupValidator>().Validate();
    }

    [Fact]
    public void Database_store_requires_the_password_key()
    {
        var postgresEnv = WritePrivate("postgres.env", "OTHER=1\n");
        using var provider = Compose(ValidConnectionString, postgresEnvFile: postgresEnv);
        var store = provider.GetRequiredKeyedService<ISecretStore>(SecretStores.Postgres);

        var error = Assert.Throws<InvalidInputException>(() => store.Read());

        Assert.Contains("POSTGRES_PASSWORD", error.Message, StringComparison.Ordinal);
        Assert.Contains(postgresEnv, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Database_store_and_run_store_read_different_files()
    {
        var secrets = WritePrivate("secrets.env", RunSecrets);
        var postgresEnv = WritePrivate("postgres.env", "POSTGRES_PASSWORD=test-db-password\n");
        using var provider = Compose(ValidConnectionString, secrets, postgresEnv);

        var runSecrets = provider.GetRequiredService<ISecretStore>().Read();
        var databaseSecrets = provider.GetRequiredKeyedService<ISecretStore>(SecretStores.Postgres).Read();

        Assert.DoesNotContain(runSecrets.All, secret => secret.Key == PostgresSecretKeys.Password);
        Assert.DoesNotContain(databaseSecrets.All, secret => secret.Key == ClaudeCodeSecretKeys.OAuthToken);
        Assert.Equal("test-db-password", databaseSecrets.Get(PostgresSecretKeys.Password).Value);
    }

    [Fact]
    public void Run_record_store_is_decorated()
    {
        var postgresEnv = WritePrivate("postgres.env", "POSTGRES_PASSWORD=test-db-password\n");
        using var provider = Compose(ValidConnectionString, postgresEnvFile: postgresEnv);

        Assert.IsType<PostgresRunRecordStore>(provider.GetRequiredService<IRunRecordStore>());
    }

    [Fact]
    public void Postgres_without_file_storage_throws()
    {
        var configuration = new ConfigurationBuilder().Build();

        var error = Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddPostgres(configuration));

        Assert.Equal("AddPostgres needs AddFileStorage first.", error.Message);
    }
}
