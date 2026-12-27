using Cade.Adapters.Postgres.Connection;
using Cade.Application.Outbox;
using Cade.Application.Panel.Commands;
using Cade.Application.Ports.Panel;
using Cade.Domain.Tasks;
using Npgsql;

namespace Cade.Adapters.Postgres.Panel.Commands;

internal sealed class PostgresCommandQueries(NpgsqlDataSource db) : ICommandQueries
{
    public async Task<IReadOnlyDictionary<TaskKey, SentCommand>> LastSentAsync(
        IReadOnlyCollection<TaskKey> tasks, CancellationToken ct)
    {
        if (tasks.Count == 0)
        {
            return new Dictionary<TaskKey, SentCommand>();
        }

        var ids = tasks.Select(task => task.Value).ToArray();
        await using var connection = await db.OpenAsync(ct);
        var rows = await CommandQuerySql.LastSentAsync(connection, ids, ct);

        return rows.ToDictionary(row => new TaskKey(row.TaskId), CommandQuerySql.ToSentCommand);
    }

    public async Task<string?> FindCommandTextAsync(TaskKey task, int attempt, OutboxPurpose purpose, CancellationToken ct)
    {
        var key = OutboxKeys.For(task, attempt, OutboxActionType.PostCommand, purpose);
        await using var connection = await db.OpenAsync(ct);
        var payload = await CommandQuerySql.PayloadAsync(connection, key, ct);

        return payload is null ? null : CommandQuerySql.ToCommandText(key, payload);
    }

    public async Task<IReadOnlyList<TaskNote>> ListNotesAsync(TaskKey task, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var rows = await CommandQuerySql.NotesAsync(connection, task, ct);

        return [.. rows.Select(CommandQuerySql.ToNote)];
    }
}
