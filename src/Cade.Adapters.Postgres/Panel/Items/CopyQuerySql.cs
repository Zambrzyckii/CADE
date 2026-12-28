using Cade.Adapters.Postgres.Connection;
using Cade.Adapters.Postgres.Delivery;
using Cade.Adapters.Postgres.Queue;
using Cade.Application.Panel.Items;
using Cade.Domain.Errors;
using Cade.Domain.Issues;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.Items;
using Cade.Domain.Tasks;
using Npgsql;
using static Cade.Adapters.Postgres.Panel.StoredValues;

namespace Cade.Adapters.Postgres.Panel.Items;

internal static class CopyQuerySql
{
    private const string CopiesTable = "repository_copies";
    private const string ItemsTable = "repository_items";

    private const string ItemColumns =
        """
        select c.repository, i.number, i.kind, i.state, i.title, i.author_id, i.author_login,
            i.author_id = c.owner_id as by_owner, i.labels, i.changed_at, i.head_sha, i.head_branch, i.base_branch, i.draft,
            case when i.checks_sha = i.head_sha then i.checks end as checks,
            coalesce(issue.task_id, pull.task_id) as task_id,
            exists (select 1 from findings f where f.issue_id = issue.id) as is_finding,
            exists (select 1 from findings f join decisions d on d.finding_id = f.id
                where f.issue_id = issue.id and d.action = @fileFinding and d.decision is null) as has_open_finding
        """;

    private const string ItemSources =
        """
        from repository_items i
        join repository_copies c on c.repo = i.repo
        left join issues issue on issue.repo = i.repo and issue.number = i.number and i.kind = @issue
        left join lateral (
            select t.id as task_id from tasks t
            where lower(t.repo) = i.repo and t.pull_request_number = i.number
            order by t.created_at desc, t.id desc
            limit 1) pull on i.kind = @pullRequest
        """;

    private const string DetailColumns =
        "i.body, array(select l.name from repository_labels l where l.repo = i.repo order by l.name) as repository_labels";

    internal static Task<IEnumerable<CopiedRepositoryRow>> RepositoriesAsync(
        NpgsqlConnection connection, CancellationToken ct) =>
        connection.QueryAsync<CopiedRepositoryRow>(
            """
            select c.repository, c.base_branch, c.owner_id, c.owner_login, c.read_at, c.failed_at, c.failure,
                count(*) filter (where i.kind = @issue)::int as open_issues,
                count(*) filter (where i.kind = @pullRequest)::int as open_pull_requests
            from repository_copies c
            left join repository_items i on i.repo = c.repo and i.state = @open
            group by c.repo
            order by c.repo
            """,
            new
            {
                issue = RepositoryItemKindNames.Name(RepositoryItemKind.Issue),
                pullRequest = RepositoryItemKindNames.Name(RepositoryItemKind.PullRequest),
                open = RepositoryItemStateNames.Name(RepositoryItemState.Open),
            },
            transaction: null,
            ct);

    internal static Task<IEnumerable<CopiedItemRow>> ListAsync(
        NpgsqlConnection connection, RepositoryId repository, RepositoryItemKind kind, bool open, int take,
        CancellationToken ct) =>
        connection.QueryAsync<CopiedItemRow>(
            ItemColumns + " " + ItemSources
                + " where i.repo = @repo and i.kind = @kind and i.state = any(@states) order by i.number desc limit @take",
            new
            {
                repo = TaskSql.LowercaseRepository(repository),
                kind = RepositoryItemKindNames.Name(kind),
                states = StateWords(open),
                take,
                issue = RepositoryItemKindNames.Name(RepositoryItemKind.Issue),
                pullRequest = RepositoryItemKindNames.Name(RepositoryItemKind.PullRequest),
                fileFinding = DecisionNames.FileFindingAction,
            },
            transaction: null,
            ct);

    internal static Task<IEnumerable<CopiedItemRow>> AmongAsync(
        NpgsqlConnection connection, IReadOnlyCollection<RepositoryItemId> items, CancellationToken ct) =>
        connection.QueryAsync<CopiedItemRow>(
            ItemColumns + " " + ItemSources
                + " where (i.repo, i.number) in (select * from unnest(@repos, @numbers)) order by i.repo, i.number desc",
            new
            {
                repos = items.Select(item => TaskSql.LowercaseRepository(item.Repository)).ToArray(),
                numbers = items.Select(item => item.Number.Value).ToArray(),
                issue = RepositoryItemKindNames.Name(RepositoryItemKind.Issue),
                pullRequest = RepositoryItemKindNames.Name(RepositoryItemKind.PullRequest),
                fileFinding = DecisionNames.FileFindingAction,
            },
            transaction: null,
            ct);

    internal static Task<CopiedItemRow?> FindAsync(NpgsqlConnection connection, RepositoryItemId item, CancellationToken ct) =>
        connection.QuerySingleOrDefaultAsync<CopiedItemRow>(
            ItemColumns + ", " + DetailColumns + " " + ItemSources + " where i.repo = @repo and i.number = @number",
            new
            {
                repo = TaskSql.LowercaseRepository(item.Repository),
                number = item.Number.Value,
                issue = RepositoryItemKindNames.Name(RepositoryItemKind.Issue),
                pullRequest = RepositoryItemKindNames.Name(RepositoryItemKind.PullRequest),
                fileFinding = DecisionNames.FileFindingAction,
            },
            transaction: null,
            ct);

    internal static CopiedRepository ToRepository(CopiedRepositoryRow row) => new(
        Repository: ToRepositoryId(row.Repository),
        BaseBranch: row.BaseBranch,
        Owner: new HostUser(row.OwnerId, row.OwnerLogin),
        ReadAt: row.ReadAt is { } read ? TaskSql.ToUtc(read) : null,
        FailedAt: row.FailedAt is { } failed ? TaskSql.ToUtc(failed) : null,
        Failure: row.Failure,
        OpenIssues: row.OpenIssues,
        OpenPullRequests: row.OpenPullRequests);

    internal static CopiedItem ToItem(CopiedItemRow row)
    {
        var key = $"{row.Repository}#{row.Number}";
        var id = new RepositoryItemId(ToRepositoryId(row.Repository), new IssueNumber(row.Number));
        var author = new HostUser(row.AuthorId, row.AuthorLogin);
        TaskKey? task = row.TaskId is { } taskId ? new TaskKey(taskId) : null;

        return new CopiedItem(
            Id: id,
            Kind: Word<RepositoryItemKind>(
                RepositoryItemKindNames.TryParse, table: ItemsTable, key: key, column: "kind", value: row.Kind),
            State: Word<RepositoryItemState>(
                RepositoryItemStateNames.TryParse, table: ItemsTable, key: key, column: "state", value: row.State),
            Title: row.Title,
            Author: author,
            ByOwner: row.ByOwner,
            Labels: row.Labels,
            ChangedAt: TaskSql.ToUtc(row.ChangedAt),
            PullRequest: row.HeadSha is { } head ? ToPullRequest(row, key, head) : null,
            Checks: row.Checks is { } checks
                ? Word<CommitChecksStatus>(
                    CommitChecksStatusNames.TryParse, table: ItemsTable, key: key, column: "checks", value: checks)
                : null,
            Task: task,
            IsFinding: row.IsFinding,
            HasOpenFinding: row.HasOpenFinding);
    }

    private static string[] StateWords(bool open) => open
        ? [RepositoryItemStateNames.Name(RepositoryItemState.Open)]
        : [RepositoryItemStateNames.Name(RepositoryItemState.Closed), RepositoryItemStateNames.Name(RepositoryItemState.Merged)];

    private static RepositoryId ToRepositoryId(string value) =>
        Stored(table: CopiesTable, key: value, column: "repository", parse: () => RepositoryId.Parse(value));

    private static PullRequestDetail ToPullRequest(CopiedItemRow row, string key, string head) => new(
        Head: Stored(table: ItemsTable, key: key, column: "head_sha", parse: () => CommitId.Parse(head)),
        HeadBranch: row.HeadBranch ?? throw Missing(key, "head_branch"),
        BaseBranch: row.BaseBranch ?? throw Missing(key, "base_branch"),
        IsDraft: row.Draft ?? throw Missing(key, "draft"));

    private static StoredDataException Missing(string key, string column) =>
        new(table: ItemsTable, key: key, reason: $"it has a head_sha and no {column}");
}
