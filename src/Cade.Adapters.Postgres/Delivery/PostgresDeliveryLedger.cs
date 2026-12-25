using Cade.Adapters.Postgres.Outbox;
using Cade.Adapters.Postgres.Queue;
using Cade.Adapters.Postgres.Runs;
using Cade.Application.Delivery;
using Cade.Application.Intake;
using Cade.Application.Outbox;
using Cade.Application.Ports;
using Cade.Application.Queue;
using Cade.Domain.Errors;
using Cade.Domain.Planning;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;
using Npgsql;

namespace Cade.Adapters.Postgres.Delivery;

internal sealed class PostgresDeliveryLedger(NpgsqlDataSource db) : IDeliveryLedger
{
    private const string DecisionsTable = "decisions";

    private static readonly string[] UnopenedNames = [OutboxStatusNames.Failed, OutboxStatusNames.Skipped];

    public async Task<IReadOnlyList<OpenDelivery>> OpenDeliveriesAsync(CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var rows = await connection.QueryAsync<OpenDeliveryRow>(
            """
            select id, slug, repo, pull_request_number, pushed_sha, status, attempt, state_since
            from tasks
            where merge_state = @open
            order by id
            """,
            new { open = PullRequestStateNames.Name(PullRequestState.Open) },
            transaction: null,
            ct);
        return [.. rows.Select(row => new OpenDelivery(
            TaskKey: new TaskKey(row.Id),
            Task: TaskSql.StoredSlug(row.Slug),
            Repository: TaskSql.Stored(key: row.Slug, column: "repo", parse: () => RepositoryId.Parse(row.Repo)),
            PullRequestNumber: new PullRequestNumber(row.PullRequestNumber),
            PushedCommit: TaskSql.Stored(key: row.Slug, column: "pushed_sha", parse: () => RequiredCommit(row.PushedSha)),
            State: TaskSql.StoredState(key: row.Slug, status: row.Status),
            Attempt: row.Attempt,
            StateSince: TaskSql.ToUtc(row.StateSince)))];
    }

    public async Task RecordPullRequestStateAsync(
        TaskKey task, PullRequestSnapshot state, IReadOnlyList<NewOutboxAction> actions, CancellationToken ct)
    {
        if (state.State == PullRequestState.Open)
        {
            return;
        }

        await using var connection = await db.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);

        if (await SetMergeStateAsync(connection, transaction, task, state, ct) is not { } attempt)
        {
            return;
        }

        await DecideAsync(connection, transaction, task, state, ct);
        await TaskSql.InsertActionsAsync(connection, transaction, task, attempt, actions, ct);

        await transaction.CommitAsync(ct);
    }

    /// <summary>
    /// The last statement finds an unopened child by the key of its action.
    /// Its payload is no help, because an action can have failed for a payload that does not read.
    /// </summary>
    public async Task<IReadOnlyList<EpicStatus>> EpicsAsync(CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var epics = (await connection.QueryAsync<EpicRow>(
            """
            select t.id, t.slug, t.repo, t.attempt, i.number as issue, d.proposal_run_id, d.payload::text as payload
            from tasks t
            join issues i on i.task_id = t.id
            join decisions d on d.task_id = t.id and d.action = @approveSplit and d.decision = @approved
            where t.kind = @epic and t.status = @closedState
              and not exists (select 1 from outbox_actions a where a.task_id = t.id and a.type = @closeIssue)
            order by t.id
            """,
            new
            {
                approveSplit = DecisionNames.ApproveSplitAction,
                approved = DecisionNames.Approved,
                epic = TaskKindNames.Name(TaskKind.Epic),
                closedState = TaskStateNames.Name(TaskState.Closed),
                closeIssue = OutboxActionTypeNames.Name(OutboxActionType.CloseIssue),
            },
            transaction: null,
            ct)).ToList();
        if (epics.Count == 0)
        {
            return [];
        }

        var ids = epics.Select(epic => epic.Id).ToArray();
        var children = (await connection.QueryAsync<ChildRow>(
            """
            select t.parent_id, t.slug, i.number as issue, t.status, t.merge_state
            from tasks t join issues i on i.task_id = t.id
            where t.parent_id = any(@epics) and t.kind <> @epic
            order by t.id
            """,
            new { epics = ids, epic = TaskKindNames.Name(TaskKind.Epic) },
            transaction: null,
            ct)).ToLookup(row => row.ParentId);

        var unopenedKeys = (await connection.QueryAsync<string>(
            """
            select idempotency_key from outbox_actions
            where task_id = any(@epics) and type = @createIssue and status = any(@unopened)
            """,
            new
            {
                epics = ids,
                createIssue = OutboxActionTypeNames.Name(OutboxActionType.CreateIssue),
                unopened = UnopenedNames,
            },
            transaction: null,
            ct)).ToHashSet();

        return [.. epics.Select(row => ToEpic(row, unopenedKeys, children[row.Id]))];
    }

    public async Task<IReadOnlyList<ReviewWindow>> ClosedReviewWindowsAsync(DateTimeOffset closedBefore, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var rows = await connection.QueryAsync<ReviewWindowRow>(
            """
            select t.id, t.slug, t.repo, t.pull_request_number, t.state_since,
                exists (select 1 from issues i where i.task_id = t.id) as listens_to_owner
            from tasks t
            where t.status = @delivered and t.merge_state = @open and t.state_since < @closedBefore
              and not exists (
                  select 1 from review_rounds r
                  where r.task_id = t.id and r.pull_request_number = t.pull_request_number)
            order by t.id
            """,
            new
            {
                delivered = TaskStateNames.Name(TaskState.Delivered),
                open = PullRequestStateNames.Name(PullRequestState.Open),
                closedBefore = closedBefore.ToUniversalTime(),
            },
            transaction: null,
            ct);
        return [.. rows.Select(row => new ReviewWindow(
            TaskKey: new TaskKey(row.Id),
            Task: TaskSql.StoredSlug(row.Slug),
            Repository: TaskSql.Stored(key: row.Slug, column: "repo", parse: () => RepositoryId.Parse(row.Repo)),
            PullRequestNumber: new PullRequestNumber(row.PullRequestNumber),
            StateSince: TaskSql.ToUtc(row.StateSince),
            ListensToOwner: row.ListensToOwner))];
    }

    public async Task<ReviewRoundResult> RecordReviewRoundAsync(
        ReviewRound round, string appendix, IReadOnlyList<NewOutboxAction> actions, CancellationToken ct)
    {
        TaskTransitions.Ensure(TaskState.Delivered, TaskState.Queued);
        await using var connection = await db.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);

        if (!await InsertRoundAsync(connection, transaction, round, ct))
        {
            return ReviewRoundResult.Recorded;
        }

        var result = ReviewRoundResult.Recorded;
        if (round.Started)
        {
            if (await QueueRoundAsync(connection, transaction, round, appendix, ct) is { } attempt)
            {
                await TaskSql.InsertActionsAsync(connection, transaction, round.TaskKey, attempt, actions, ct);
                result = ReviewRoundResult.Started;
            }
            else
            {
                await MarkNotStartedAsync(connection, transaction, round, ct);
                result = ReviewRoundResult.TaskMovedOn;
            }
        }

        await transaction.CommitAsync(ct);
        return result;
    }

    public async Task<IReadOnlyList<BlockedTask>> ParkBlockedTasksAsync(CancellationToken ct)
    {
        TaskTransitions.Ensure(TaskState.Queued, TaskState.NeedsHuman);
        await using var connection = await db.OpenAsync(ct);
        var rows = await connection.QueryAsync<BlockedRow>(
            """
            update tasks t
            set status = @needsHuman, status_reason = 'dependency ' || b.slug || ' was closed without merge',
                state_since = now(), updated_at = now()
            from (
                select distinct on (d.task_id) d.task_id, p.slug
                from task_dependencies d join tasks p on p.id = d.depends_on_id
                where p.merge_state = @closed or (p.status = @closedState and p.merge_state is null)
                order by d.task_id, p.id) b
            where t.id = b.task_id and t.status = @queued
            returning t.slug as task_slug, b.slug as dependency_slug
            """,
            new
            {
                closed = PullRequestStateNames.Name(PullRequestState.Closed),
                closedState = TaskStateNames.Name(TaskState.Closed),
                needsHuman = TaskStateNames.Name(TaskState.NeedsHuman),
                queued = TaskStateNames.Name(TaskState.Queued),
            },
            transaction: null,
            ct);
        return [.. rows.Select(row => new BlockedTask(
            Id: TaskSql.StoredSlug(row.TaskSlug), Dependency: TaskSql.StoredSlug(row.DependencySlug)))];
    }

    public async Task<PullRequestState?> MergeStateOfAsync(TaskKey task, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var state = await connection.QuerySingleOrDefaultAsync<string>(
            """select merge_state from tasks where id = @taskId""", new { taskId = task }, transaction: null, ct);
        return state is null ? null : TaskSql.StoredMergeState(key: TaskSql.KeyOf(task.Value), mergeState: state);
    }

    /// <summary>
    /// The statement lowers tasks.repo for the comparison, because the column keeps the letter case the task was enqueued with.
    /// </summary>
    public async Task<MergeDecisionCounts> RecentMergeDecisionsAsync(RepositoryId repository, int take, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var row = await connection.QuerySingleAsync<MergeDecisionCountsRow>(
            """
            select count(*)::int as total, (count(*) filter (where decision = @mergedAsIs))::int as merged_as_is
            from (
                select d.decision
                from decisions d join tasks t on t.id = d.task_id
                where lower(t.repo) = @repo and d.action = @mergeAction and d.decision is not null
                order by d.decided_at desc, d.id desc
                limit @take) recent
            """,
            new
            {
                repo = TaskSql.LowercaseRepository(repository),
                mergeAction = DecisionNames.MergeAction,
                mergedAsIs = DecisionNames.MergedAsIs,
                take,
            },
            transaction: null,
            ct);
        return new MergeDecisionCounts(Total: row.Total, MergedAsIs: row.MergedAsIs);
    }

    /// <summary>
    /// An open row can lack pushed_sha, because no check constraint ties it to merge_state.
    /// The refusal is an InvalidInputException, the only type that TaskSql.Stored turns into the error naming the column.
    /// </summary>
    private static CommitId RequiredCommit(string? sha) =>
        sha is null ? throw new InvalidInputException("Commit id is missing.") : CommitId.Parse(sha);

    private static EpicStatus ToEpic(EpicRow row, HashSet<string> unopenedKeys, IEnumerable<ChildRow> children)
    {
        var epic = new TaskKey(row.Id);
        var split = ApprovedSplit(row);
        return new EpicStatus(
            Epic: epic,
            Attempt: row.Attempt,
            Repository: TaskSql.Stored(key: row.Slug, column: "repo", parse: () => RepositoryId.Parse(row.Repo)),
            Issue: new IssueNumber(row.Issue),
            ExpectedChildren: split.Children.Count,
            UnopenedChildren:
            [
                .. split.Children
                    .Where((_, index) => unopenedKeys.Contains(
                        SplitIssues.KeyOf(epic: epic, attempt: row.Attempt, position: index + 1)))
                    .Select(child => child.Body.Title),
            ],
            Children: [.. children.Select(ToChild)]);
    }

    /// <summary>A broken payload is named by the plan run, because the payload is the split that run recorded.</summary>
    private static SplitProposal ApprovedSplit(EpicRow epic) =>
        epic is { ProposalRunId: { } run, Payload: { } payload }
            ? RunEvidenceCodec.ReadSplit(run: run, json: payload)
            : throw new StoredDataException(
                table: DecisionsTable, key: epic.Slug, reason: "its approved split names no plan run or has no payload");

    private static ChildStatus ToChild(ChildRow row) => new(
        Id: TaskSql.StoredSlug(row.Slug),
        Issue: new IssueNumber(row.Issue),
        State: TaskSql.StoredState(key: row.Slug, status: row.Status),
        MergeState: row.MergeState is { } mergeState
            ? TaskSql.StoredMergeState(key: row.Slug, mergeState: mergeState)
            : null);

    /// <summary>
    /// The conflict target is the unique pair of task and pull request number.
    /// It keeps one round per pull request, whoever writes it first.
    /// </summary>
    private static async Task<bool> InsertRoundAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, ReviewRound round, CancellationToken ct)
    {
        var inserted = await connection.ExecuteAsync(
            """
            insert into review_rounds
                (task_id, pull_request_number, window_closed_at, started, reviewer_ids, texts, request)
            values (@taskId, @number, @windowClosedAt, @started, @reviewerIds, @texts::jsonb, @request)
            on conflict (task_id, pull_request_number) do nothing
            """,
            new
            {
                taskId = round.TaskKey,
                number = round.PullRequestNumber,
                windowClosedAt = round.WindowClosedAt.ToUniversalTime(),
                started = round.Started,
                reviewerIds = round.ReviewerIds.ToArray(),
                texts = ReviewTextCodec.Serialize(round.Texts),
                request = round.Request,
            },
            transaction,
            ct);
        return inserted > 0;
    }

    /// <summary>
    /// Checks the state and moves the task in one statement, so an owner command that holds the row first wins.
    /// </summary>
    private static async Task<int?> QueueRoundAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, ReviewRound round, string appendix, CancellationToken ct)
    {
        return await connection.QuerySingleOrDefaultAsync<int?>(
            """
            update tasks
            set spec = spec || @appendix, status = @queued, state_since = now(), status_reason = null,
                available_at = now(), max_attempt = attempt + @grant, continuation_source = @externalReview,
                updated_at = now()
            where id = @taskId and status = @delivered and merge_state = @open and pull_request_number = @number
            returning attempt
            """,
            new
            {
                taskId = round.TaskKey,
                number = round.PullRequestNumber,
                appendix,
                grant = TaskSql.RetryGrant,
                externalReview = ContinuationSourceNames.Name(ContinuationSource.ExternalReview),
                queued = TaskStateNames.Name(TaskState.Queued),
                delivered = TaskStateNames.Name(TaskState.Delivered),
                open = PullRequestStateNames.Name(PullRequestState.Open),
            },
            transaction,
            ct);
    }

    private static async Task MarkNotStartedAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, ReviewRound round, CancellationToken ct)
    {
        await connection.ExecuteAsync(
            """
            update review_rounds set started = false where task_id = @taskId and pull_request_number = @number
            """,
            new { taskId = round.TaskKey, number = round.PullRequestNumber },
            transaction,
            ct);
    }

    private static async Task<int?> SetMergeStateAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, TaskKey task, PullRequestSnapshot state, CancellationToken ct)
    {
        return await connection.QuerySingleOrDefaultAsync<int?>(
            """
            update tasks
            set merge_state = @state, merged_sha = @mergedSha, merge_changed_at = coalesce(@changedAt, now()), updated_at = now()
            where id = @taskId and merge_state = @open
            returning attempt
            """,
            new
            {
                taskId = task,
                state = PullRequestStateNames.Name(state.State),
                open = PullRequestStateNames.Name(PullRequestState.Open),
                mergedSha = state.State == PullRequestState.Merged ? state.HeadCommit.Value : null,
                changedAt = state.ChangedAt?.ToUniversalTime(),
            },
            transaction,
            ct);
    }

    /// <summary>
    /// The decision is one SQL case, because it compares the reviewed_sha of each open decision with the head in the database.
    /// Deciding in C# would need a read of those decisions first.
    /// </summary>
    private static async Task DecideAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, TaskKey task, PullRequestSnapshot state, CancellationToken ct)
    {
        await connection.ExecuteAsync(
            """
            update decisions d
            set decided_at = now(),
                decision = case
                    when @pullRequestClosed then @closed
                    when d.reviewed_sha = @head
                         and not exists (select 1 from owner_commands c where c.task_id = d.task_id and c.command = @fix)
                        then @mergedAsIs
                    else @mergedAfterChanges
                end
            where d.task_id = @taskId and d.action = @mergeAction and d.decision is null
            """,
            new
            {
                taskId = task,
                pullRequestClosed = state.State == PullRequestState.Closed,
                head = state.HeadCommit.Value,
                fix = OwnerCommandKindNames.Name(OwnerCommandKind.Fix),
                closed = DecisionNames.Closed,
                mergedAsIs = DecisionNames.MergedAsIs,
                mergedAfterChanges = DecisionNames.MergedAfterChanges,
                mergeAction = DecisionNames.MergeAction,
            },
            transaction,
            ct);
    }

    private sealed class OpenDeliveryRow
    {
        public long Id { get; set; }

        public string Slug { get; set; } = "";

        public string Repo { get; set; } = "";

        public int PullRequestNumber { get; set; }

        public string? PushedSha { get; set; }

        public string Status { get; set; } = "";

        public int Attempt { get; set; }

        public DateTime StateSince { get; set; }
    }

    private sealed class ReviewWindowRow
    {
        public long Id { get; set; }

        public string Slug { get; set; } = "";

        public string Repo { get; set; } = "";

        public int PullRequestNumber { get; set; }

        public DateTime StateSince { get; set; }

        public bool ListensToOwner { get; set; }
    }

    private sealed class EpicRow
    {
        public long Id { get; set; }

        public string Slug { get; set; } = "";

        public string Repo { get; set; } = "";

        public int Attempt { get; set; }

        public int Issue { get; set; }

        public string? ProposalRunId { get; set; }

        public string? Payload { get; set; }
    }

    private sealed class ChildRow
    {
        public long ParentId { get; set; }

        public string Slug { get; set; } = "";

        public int Issue { get; set; }

        public string Status { get; set; } = "";

        public string? MergeState { get; set; }
    }

    private sealed class MergeDecisionCountsRow
    {
        public int Total { get; set; }

        public int MergedAsIs { get; set; }
    }

    private sealed class BlockedRow
    {
        public string TaskSlug { get; set; } = "";

        public string DependencySlug { get; set; } = "";
    }
}
