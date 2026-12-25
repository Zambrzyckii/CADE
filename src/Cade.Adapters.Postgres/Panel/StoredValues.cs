using System.Globalization;
using Cade.Adapters.Postgres.Queue;
using Cade.Domain.Errors;

namespace Cade.Adapters.Postgres.Panel;

internal static class StoredValues
{
    internal const string RunsTable = "runs";
    internal const string JobsTable = "jobs";
    internal const string FindingsTable = "findings";
    internal const string DecisionsTable = "decisions";

    internal static T Word<T>(WordLookup<T> lookup, string table, string key, string column, string value) =>
        lookup(value, out var word) ? word : throw TaskSql.Unknown(table: table, key: key, column: column, value: value);

    internal static T Stored<T>(string table, string key, string column, Func<T> parse)
    {
        try
        {
            return parse();
        }
        catch (InvalidInputException exception)
        {
            throw new StoredDataException(
                table: table, key: key, reason: $"its {column} is invalid: {exception.Message.TrimEnd('.')}",
                innerException: exception);
        }
    }

    /// <summary>
    /// Converts to UTC, because the evidence store writes the times of runs.result with the offset of its database session.
    /// </summary>
    internal static DateTimeOffset? StoredTime(string run, string member, string? text) =>
        text is null ? null
        : DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var time)
            ? time.ToUniversalTime()
        : throw TaskSql.Unknown(table: RunsTable, key: run, column: $"result.{member}", value: text);
}
