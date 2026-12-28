using Cade.Adapters.Postgres.Connection;
using Cade.Adapters.Postgres.Queue;
using Cade.Application.RepositoryCopy;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.Items;
using Npgsql;

namespace Cade.Adapters.Postgres.RepositoryCopy;

internal static class CopyReadingSql
{
    public static async Task<CopyState?> FindStateAsync(
        NpgsqlConnection connection, RepositoryId repository, CancellationToken ct)
    {
        var row = await connection.QuerySingleOrDefaultAsync<CopyStateRow>(
            """select read_at, full_read_at from repository_copies where repo = @repo""",
            new { repo = TaskSql.LowercaseRepository(repository) },
            transaction: null,
            ct);
        return row is null ? null : new CopyState(ReadAt: ToUtc(row.ReadAt), FullReadAt: ToUtc(row.FullReadAt));
    }

    public static async Task RecordRepositoryAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, RepositoryReading reading, DateTimeOffset? fullReadAt,
        CancellationToken ct)
    {
        var watched = reading.Watched;
        await connection.ExecuteAsync(
            """
            insert into repository_copies (repo, repository, base_branch, owner_id, owner_login, read_at, full_read_at)
            values (@repo, @repository, @baseBranch, @ownerId, @ownerLogin, @readAt, @fullReadAt)
            on conflict (repo) do update set
                repository = excluded.repository, base_branch = excluded.base_branch, owner_id = excluded.owner_id,
                owner_login = excluded.owner_login, read_at = excluded.read_at,
                full_read_at = coalesce(excluded.full_read_at, repository_copies.full_read_at),
                failed_at = null, failure = null
            """,
            new
            {
                repo = TaskSql.LowercaseRepository(watched.Repository),
                repository = watched.Repository.Value,
                baseBranch = watched.BaseBranch,
                ownerId = watched.Owner.Id,
                ownerLogin = watched.Owner.Login,
                readAt = reading.StartedAt.ToUniversalTime(),
                fullReadAt = fullReadAt?.ToUniversalTime(),
            },
            transaction,
            ct);
    }

    public static async Task RecordFailureAsync(
        NpgsqlConnection connection, WatchedRepository watched, string failure, DateTimeOffset at, CancellationToken ct)
    {
        await connection.ExecuteAsync(
            """
            insert into repository_copies (repo, repository, base_branch, owner_id, owner_login, failed_at, failure)
            values (@repo, @repository, @baseBranch, @ownerId, @ownerLogin, @failedAt, @failure)
            on conflict (repo) do update set
                repository = excluded.repository, base_branch = excluded.base_branch, owner_id = excluded.owner_id,
                owner_login = excluded.owner_login, failed_at = excluded.failed_at, failure = excluded.failure
            """,
            new
            {
                repo = TaskSql.LowercaseRepository(watched.Repository),
                repository = watched.Repository.Value,
                baseBranch = watched.BaseBranch,
                ownerId = watched.Owner.Id,
                ownerLogin = watched.Owner.Login,
                failedAt = at.ToUniversalTime(),
                failure,
            },
            transaction: null,
            ct);
    }

    public static async Task RecordItemAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, RepositoryId repository, RepositoryItemSnapshot item,
        DateTimeOffset readAt, CancellationToken ct)
    {
        var values = new
        {
            repo = TaskSql.LowercaseRepository(repository),
            number = item.Number,
            kind = RepositoryItemKindNames.Name(item.Kind),
            state = RepositoryItemStateNames.Name(item.State),
            title = WithoutNul(item.Title),
            body = WithoutNul(item.Body),
            authorId = item.Author.Id,
            authorLogin = item.Author.Login,
            labels = item.Labels.ToArray(),
            createdAt = item.CreatedAt.ToUniversalTime(),
            changedAt = item.ChangedAt.ToUniversalTime(),
            closedAt = item.ClosedAt?.ToUniversalTime(),
            headSha = item.PullRequest?.Head.Value,
            headBranch = item.PullRequest?.HeadBranch,
            baseBranch = item.PullRequest?.BaseBranch,
            draft = item.PullRequest?.IsDraft,
            readAt = readAt.ToUniversalTime(),
        };

        await connection.ExecuteAsync(
            """
            insert into repository_items (repo, number, kind, state, title, body, author_id, author_login, labels, created_at,
                changed_at, closed_at, head_sha, head_branch, base_branch, draft, read_at)
            select repo, @number, @kind, @state, @title, @body, @authorId, @authorLogin, @labels, @createdAt,
                @changedAt, @closedAt, @headSha, @headBranch, @baseBranch, @draft, @readAt
            from repository_copies
            where repo = @repo
            on conflict (repo, number) do update set
                kind = excluded.kind, state = excluded.state, title = excluded.title, body = excluded.body,
                author_id = excluded.author_id, author_login = excluded.author_login, labels = excluded.labels,
                created_at = excluded.created_at, changed_at = excluded.changed_at, closed_at = excluded.closed_at,
                head_sha = coalesce(excluded.head_sha, repository_items.head_sha),
                head_branch = coalesce(excluded.head_branch, repository_items.head_branch),
                base_branch = coalesce(excluded.base_branch, repository_items.base_branch),
                draft = coalesce(excluded.draft, repository_items.draft),
                read_at = excluded.read_at
            where excluded.changed_at >= repository_items.changed_at
            """,
            values,
            transaction,
            ct);

        await connection.ExecuteAsync(
            """update repository_items set read_at = greatest(read_at, @readAt) where repo = @repo and number = @number""",
            values,
            transaction,
            ct);
    }

    public static async Task ReplaceLabelsAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, RepositoryId repository, IReadOnlyList<string> labels,
        CancellationToken ct)
    {
        var values = new { repo = TaskSql.LowercaseRepository(repository), labels = labels.ToArray() };
        await connection.ExecuteAsync("""delete from repository_labels where repo = @repo""", values, transaction, ct);

        await connection.ExecuteAsync(
            """
            insert into repository_labels (repo, name)
            select @repo, name from unnest(@labels) as name
            on conflict do nothing
            """,
            values,
            transaction,
            ct);
    }

    public static async Task RemoveUnseenAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, RepositoryId repository, DateTimeOffset startedAt,
        CancellationToken ct)
    {
        await connection.ExecuteAsync(
            """delete from repository_items where repo = @repo and read_at < @startedAt""",
            new { repo = TaskSql.LowercaseRepository(repository), startedAt = startedAt.ToUniversalTime() },
            transaction,
            ct);
    }

    public static async Task RemoveItemAsync(NpgsqlConnection connection, RepositoryItemId item, CancellationToken ct)
    {
        await connection.ExecuteAsync(
            """delete from repository_items where repo = @repo and number = @number""",
            new { repo = TaskSql.LowercaseRepository(item.Repository), number = item.Number },
            transaction: null,
            ct);
    }

    public static async Task RemoveUnwatchedAsync(
        NpgsqlConnection connection, IReadOnlyList<RepositoryId> watched, CancellationToken ct)
    {
        await connection.ExecuteAsync(
            """delete from repository_copies where repo <> all(@watched)""",
            new { watched = watched.Select(TaskSql.LowercaseRepository).ToArray() },
            transaction: null,
            ct);
    }

    private static DateTimeOffset? ToUtc(DateTime? time) => time is { } stored ? TaskSql.ToUtc(stored) : null;

    private static string WithoutNul(string text) => text.Replace("\0", "", StringComparison.Ordinal);
}
