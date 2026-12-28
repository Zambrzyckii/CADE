using Cade.Adapters.Postgres.Connection;
using Cade.Adapters.Postgres.Panel;
using Cade.Adapters.Postgres.Queue;
using Cade.Application.RepositoryCopy;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.Items;
using Npgsql;

namespace Cade.Adapters.Postgres.RepositoryCopy;

internal static class CopyChecksSql
{
    private const string ItemsTable = "repository_items";

    public static async Task<IReadOnlyList<ChecksDue>> ListDueAsync(
        NpgsqlConnection connection, RepositoryId repository, DateTimeOffset now, CancellationToken ct)
    {
        var rows = await connection.QueryAsync<ChecksDueRow>(
            """
            select i.number, i.head_sha
            from repository_items i join repository_copies c on c.repo = i.repo
            where i.repo = @repo and i.kind = @pullRequest and i.state = @open and i.author_id = c.owner_id
                and i.head_sha is not null
                and (i.checks_read_at is null or i.checks_sha is distinct from i.head_sha or i.checks = @running
                    or i.changed_at > @recent or i.checks_read_at <= @recent)
            order by i.number
            """,
            new
            {
                repo = TaskSql.LowercaseRepository(repository),
                pullRequest = RepositoryItemKindNames.Name(RepositoryItemKind.PullRequest),
                open = RepositoryItemStateNames.Name(RepositoryItemState.Open),
                running = CommitChecksStatusNames.Name(CommitChecksStatus.Running),
                recent = (now - CopyIntervals.ChecksEvery).ToUniversalTime(),
            },
            transaction: null,
            ct);
        return [.. rows.Select(row => ToDue(repository, row))];
    }

    public static async Task RecordAsync(
        NpgsqlConnection connection, RepositoryItemId item, CommitId head, CommitChecksStatus? status, DateTimeOffset readAt,
        CancellationToken ct)
    {
        await connection.ExecuteAsync(
            """
            update repository_items
            set checks = @checks, checks_sha = @head, checks_read_at = @readAt
            where repo = @repo and number = @number
            """,
            new
            {
                repo = TaskSql.LowercaseRepository(item.Repository),
                number = item.Number,
                checks = status is { } read ? CommitChecksStatusNames.Name(read) : null,
                head = head.Value,
                readAt = readAt.ToUniversalTime(),
            },
            transaction: null,
            ct);
    }

    private static ChecksDue ToDue(RepositoryId repository, ChecksDueRow row)
    {
        var item = new RepositoryItemId(repository, new IssueNumber(row.Number));
        var key = $"{repository.Value}#{row.Number}";
        var head = StoredValues.Stored(table: ItemsTable, key: key, column: "head_sha", parse: () => CommitId.Parse(row.HeadSha));
        return new ChecksDue(item, head);
    }
}
