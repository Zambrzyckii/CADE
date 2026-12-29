using System.Runtime.Versioning;
using Cade.Adapters.ClaudeCode;
using Cade.Adapters.GitHub;
using Cade.Adapters.Local;
using Cade.Adapters.Postgres;
using Cade.Application;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Cade.Tests.Adapters.Postgres;

[SupportedOSPlatform("linux")]
public sealed class PostgresModuleTests : IDisposable
{
    private readonly TempDir _dir = new();

    public void Dispose() => _dir.Dispose();

    private ServiceProvider Compose(string connectionString)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Cade:Storage:DataRoot"] = _dir.Path,
                ["Cade:Storage:SecretsFile"] = Path.Combine(_dir.Path, "secrets.env"),
                ["Cade:Storage:PostgresEnvFile"] = Path.Combine(_dir.Path, "postgres.env"),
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
    public void Connection_string_that_does_not_parse_is_refused_without_echoing_it()
    {
        using var provider = Compose("Host=127.0.0.1;Port=not-a-number;Secret-Looking-Text");

        var error = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IStartupValidator>().Validate());

        Assert.Contains("is not a valid connection string", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Secret-Looking-Text", error.Message, StringComparison.Ordinal);
    }
}
