using Cade.Adapters.Postgres.Connection;
using Microsoft.Extensions.Options;

namespace Cade.Tests.Adapters.Postgres.Connection;

public sealed class PostgresOptionsTests
{
    [Theory]
    [InlineData("", "Cade:Postgres:ConnectionString must not be empty.")]
    [InlineData(
        "Host=127.0.0.1;Port=not-a-number;Secret-Looking-Text",
        "Cade:Postgres:ConnectionString is not a valid connection string.")]
    [InlineData(
        "Password=test-db-secret;Host=127.0.0.1",
        "Cade:Postgres:ConnectionString must not hold a password, it comes from postgres.env.")]
    public void Each_broken_rule_is_reported(string connectionString, string message)
    {
        var result = new PostgresOptionsValidator().Validate(
            Options.DefaultName, new PostgresOptions { ConnectionString = connectionString });

        Assert.Equal([message], result.Failures);
    }
}
