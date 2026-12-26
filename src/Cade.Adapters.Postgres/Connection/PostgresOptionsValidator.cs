using Microsoft.Extensions.Options;
using Npgsql;

namespace Cade.Adapters.Postgres.Connection;

internal sealed class PostgresOptionsValidator : IValidateOptions<PostgresOptions>
{
    private const string ConnectionStringKey = $"{PostgresOptions.SectionName}:{nameof(PostgresOptions.ConnectionString)}";

    public ValidateOptionsResult Validate(string? name, PostgresOptions options)
    {
        var failures = new List<string>();
        if (string.IsNullOrWhiteSpace(options.ConnectionString))
        {
            failures.Add($"{ConnectionStringKey} must not be empty.");
        }

        var parsed = Parse(options.ConnectionString);
        if (parsed is null)
        {
            failures.Add($"{ConnectionStringKey} is not a valid connection string.");
        }

        if (parsed?.Password is not null)
        {
            failures.Add($"{ConnectionStringKey} must not hold a password, it comes from postgres.env.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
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
