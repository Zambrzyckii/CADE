using System.Globalization;
using Cade.Adapters.Postgres.Outbox;
using Cade.Application.Delivery;
using Cade.Application.Intake;
using Cade.Application.Outbox;
using Cade.Application.Policy;
using Cade.Application.Ports;
using Cade.Application.Queue;
using Cade.Domain.Errors;
using Cade.Domain.Repositories;
using Cade.Domain.Reviews;
using Cade.Domain.Tasks;
using Dapper;
using Npgsql;

namespace Cade.Adapters.Postgres.Queue;

internal sealed class PostgresTaskQueue(NpgsqlDataSource db) : ITaskQueue
{
    private const int RetryGrant = 3;
    private const string DecisionMergedAsIs = "merged_as_is";
    private const string DecisionMergedAfterChanges = "merged_after_changes";
    private const string DecisionClosed = "closed";
    private const string SlugConstraint = "tasks_slug_key";
    private const string TasksTable = "tasks";

    private static readonly string[] LeasedNames = [.. TaskStates.Leased.Select(TaskStateNames.Name)];

    private static readonly string[] ClosableNames =
        [.. Enum.GetValues<TaskState>().Where(state => TaskTransitions.IsAllowed(state, TaskState.Closed))
            .Select(TaskStateNames.Name)];

    public async Task<EnqueueResult> EnqueueAsync(NewTask task, CancellationToken ct)
    {
        var spec = task.Spec;
        var externalId = task.ExternalId;
        string? issueRepo = null;
        if (task.Source == TaskSource.GitHubIssue)
        {
            if (task.IssueNumber is null || !IssueTaskIds.TryRead(spec.Id, out _, out _))
            {
                throw new ArgumentException($"An issue task needs an issue number and an issue task id, got '{spec.Id}'.", nameof(task));
            }

            issueRepo = LowercaseRepository(task.Repository);
            externalId = externalId.ToLowerInvariant();
            if (externalId != string.Create(CultureInfo.InvariantCulture, $"{issueRepo}#{task.IssueNumber}"))
            {
                throw new ArgumentException(
                    $"The external id '{task.ExternalId}' of an issue task must be the repository and the issue number, '{issueRepo}#{task.IssueNumber}'.",
                    nameof(task));
            }
        }
        else if (IssueTaskIds.ReservedMessage(spec.Id) is { } reserved)
        {
            throw new InvalidInputException(reserved);
        }

        await using var connection = await db.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);

        long? id;
        try
        {
            id = await connection.QuerySingleOrDefaultAsync<long?>(new CommandDefinition(
                """
                insert into tasks (source, external_id, slug, kind, repo, base_branch, title, spec, priority, labels)
                values (@source, @externalId, @slug, @kind, @repo, @baseBranch, @title, @spec, @priority, @labels)
                on conflict (source, external_id) do nothing
                returning id
                """,
                new
                {
                    source = TaskSourceNames.Name(task.Source),
                    externalId,
                    slug = spec.Id.Value,
                    kind = TaskKindNames.Name(spec.Kind),
                    repo = task.Repository.ToString(),
                    baseBranch = task.BaseBranch.Value,
                    title = spec.Title.Value,
                    spec = spec.Body,
                    priority = task.Priority,
                    labels = task.Labels.ToArray(),
                },
                transaction,
                cancellationToken: ct));
        }
        catch (PostgresException error) when (error.SqlState == PostgresErrorCodes.UniqueViolation && error.ConstraintName == SlugConstraint)
        {
            throw new InvalidInputException($"Task {spec.Id} already exists for another issue or file.");
        }

        if (id is null)
        {
            var existing = await connection.QuerySingleAsync<StateRow>(new CommandDefinition(
                """select id, status from tasks where source = @source and external_id = @externalId""",
                new { source = TaskSourceNames.Name(task.Source), externalId },
                transaction,
                cancellationToken: ct));
            return new EnqueueResult(existing.Id, false, StoredState(key: KeyOf(existing.Id), status: existing.Status));
        }

        await LinkAsync(connection, transaction, id.Value, spec, ct);
        if (issueRepo is not null)
        {
            var linked = await connection.ExecuteAsync(new CommandDefinition(
                """
                insert into issues (repo, number, task_id) values (@repo, @number, @taskId)
                on conflict (repo, number) do update set task_id = excluded.task_id where issues.task_id is null
                """,
                new { repo = issueRepo, number = task.IssueNumber, taskId = id.Value },
                transaction,
                cancellationToken: ct));
            if (linked == 0)
            {
                throw new InvalidInputException($"Issue {issueRepo}#{task.IssueNumber} already belongs to another task.");
            }
        }

        await transaction.CommitAsync(ct);
        return new EnqueueResult(id.Value, true, TaskState.Queued);
    }

    public async Task<Claim?> ClaimAsync(string holder, TimeSpan duration, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var row = await connection.QuerySingleOrDefaultAsync<ClaimRow>(new CommandDefinition(
            """
            update tasks
            set status = 'running', attempt = attempt + 1, lease_owner = @owner,
                lease_expires_at = now() + @duration, status_reason = null, state_since = now(), updated_at = now()
            where id = (
                select t.id from tasks t
                where t.status = 'queued' and t.available_at <= now()
                  and not exists (
                      select 1 from task_dependencies d join tasks p on p.id = d.depends_on_id
                      where d.task_id = t.id and p.merge_state is distinct from @merged)
                order by t.priority desc, t.id
                for update of t skip locked
                limit 1)
            returning id, slug, repo, base_branch, spec, attempt, labels, pull_request_number, pushed_sha, merge_state,
                (select i.number from issues i where i.task_id = tasks.id) as issue,
                (select c.argument from owner_commands c
                 where c.task_id = tasks.id and (c.command = 'fix' or (c.command = 'retry' and c.argument <> ''))
                 order by c.applied_at desc, c.comment_id desc limit 1) as request,
                (retried_at is not null and merge_changed_at is not null and retried_at > merge_changed_at) as retried_after_finish
            """,
            new { owner = holder, duration, merged = PullRequestStateNames.Name(PullRequestState.Merged) },
            cancellationToken: ct));
        if (row is null)
        {
            return null;
        }

        var id = StoredSlug(row.Slug);
        var spec = Stored(
            key: row.Slug, column: "spec", parse: () => TaskSpec.Parse(id, row.Spec, $"Task {row.Slug} in the database"));
        var continued = row is { PullRequestNumber: { } number, PushedSha: { } pushed, MergeState: { } mergeState }
            ? new ContinuedPullRequest(
                number,
                Stored(key: row.Slug, column: "pushed_sha", parse: () => CommitId.Parse(pushed)),
                row.Request ?? "",
                StoredMergeState(key: row.Slug, mergeState: mergeState),
                row.RetriedAfterFinish)
            : null;
        var task = new QueuedTask(
            row.Id, spec, Stored(key: row.Slug, column: "repo", parse: () => RepositoryId.Parse(row.Repo)),
            Stored(key: row.Slug, column: "base_branch", parse: () => BranchName.Parse(row.BaseBranch)))
        {
            Issue = row.Issue,
            Labels = row.Labels,
            PullRequest = continued,
        };
        return new Claim(task, new Lease(row.Id, row.Attempt, holder));
    }

    public async Task RenewAsync(Lease lease, TimeSpan duration, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var updated = await connection.ExecuteAsync(new CommandDefinition(
            """
            update tasks set lease_expires_at = now() + @duration, updated_at = now()
            where id = @taskId and attempt = @attempt and lease_owner = @owner and status = any(@leased)
            """,
            new { taskId = lease.TaskId, attempt = lease.Attempt, owner = lease.Holder, duration, leased = LeasedNames },
            cancellationToken: ct));
        if (updated == 0)
        {
            throw new LeaseLostException(lease);
        }
    }

    public async Task TransitionAsync(
        Lease lease, TaskState from, TaskState to, string? reason, IReadOnlyList<NewOutboxAction> actions, CancellationToken ct)
    {
        TaskTransitions.Ensure(from, to);
        await using var connection = await db.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);

        await MoveAsync(connection, transaction, lease, from, to, reason, ct);
        await InsertActionsAsync(connection, transaction, lease.TaskId, lease.Attempt, actions, ct);

        await transaction.CommitAsync(ct);
    }

    public async Task DeliverAsync(Lease lease, MergeProposal? proposal, IReadOnlyList<NewOutboxAction> actions, CancellationToken ct)
    {
        TaskTransitions.Ensure(TaskState.Gated, TaskState.Delivering);
        await using var connection = await db.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);

        await MoveAsync(connection, transaction, lease, TaskState.Gated, TaskState.Delivering, null, ct);
        if (proposal is not null)
        {
            await InsertProposalAsync(connection, transaction, lease.TaskId, proposal, ct);
        }

        await InsertActionsAsync(connection, transaction, lease.TaskId, lease.Attempt, actions, ct);

        await transaction.CommitAsync(ct);
    }

    public async Task<TaskState> RequeueAsync(Lease lease, TaskState from, string reason, TimeSpan delay, CancellationToken ct)
    {
        TaskTransitions.Ensure(from, TaskState.Queued);
        TaskTransitions.Ensure(from, TaskState.NeedsHuman);
        await using var connection = await db.OpenAsync(ct);
        var status = await connection.QuerySingleOrDefaultAsync<string>(new CommandDefinition(
            """
            update tasks
            set status = case when attempt >= max_attempt then 'needs_human' else 'queued' end,
                status_reason = case when attempt >= max_attempt then @reason || ', no attempts left' else @reason end,
                available_at = case when attempt >= max_attempt then available_at else now() + @delay end,
                lease_owner = null, lease_expires_at = null, state_since = now(), updated_at = now()
            where id = @taskId and attempt = @attempt and lease_owner = @owner and status = @from
            returning status
            """,
            new
            {
                taskId = lease.TaskId,
                attempt = lease.Attempt,
                owner = lease.Holder,
                from = TaskStateNames.Name(from),
                reason,
                delay,
            },
            cancellationToken: ct));
        return status is null ? throw new LeaseLostException(lease) : StoredState(key: KeyOf(lease.TaskId), status: status);
    }

    public async Task<TaskState> RequeueStoppedAsync(Lease lease, TaskState from, string reason, CancellationToken ct)
    {
        TaskTransitions.Ensure(from, TaskState.Queued);
        await using var connection = await db.OpenAsync(ct);
        var status = await connection.QuerySingleOrDefaultAsync<string>(new CommandDefinition(
            """
            update tasks
            set status = 'queued', status_reason = @reason, available_at = now(), max_attempt = max_attempt + 1,
                lease_owner = null, lease_expires_at = null, state_since = now(), updated_at = now()
            where id = @taskId and attempt = @attempt and lease_owner = @owner and status = @from
            returning status
            """,
            new
            {
                taskId = lease.TaskId,
                attempt = lease.Attempt,
                owner = lease.Holder,
                from = TaskStateNames.Name(from),
                reason,
            },
            cancellationToken: ct));
        return status is null ? throw new LeaseLostException(lease) : StoredState(key: KeyOf(lease.TaskId), status: status);
    }

    public async Task<IReadOnlyList<ReapedTask>> ReapAsync(CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var rows = await connection.QueryAsync<ReapedRow>(new CommandDefinition(
            """
            update tasks
            set status = case when attempt >= max_attempt then 'needs_human' else 'queued' end,
                status_reason = case when attempt >= max_attempt then 'lease expired, no attempts left' else 'lease expired' end,
                available_at = case when attempt >= max_attempt then available_at else now() end,
                lease_owner = null, lease_expires_at = null, state_since = now(), updated_at = now()
            where lease_expires_at < now() and status = any(@leased)
            returning id, status
            """,
            new { leased = LeasedNames },
            cancellationToken: ct));
        return [.. rows.Select(row => new ReapedTask(row.Id, StoredState(key: KeyOf(row.Id), status: row.Status)))];
    }

    public async Task<RetryResult> RetryAsync(TaskId task, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var requeued = await connection.QuerySingleOrDefaultAsync<string>(new CommandDefinition(
            """
            update tasks
            set status = 'queued', status_reason = null, available_at = now(), max_attempt = attempt + @grant,
                state_since = now(), retried_at = now(), updated_at = now()
            where slug = @slug and status = 'needs_human'
            returning status
            """,
            new { slug = task.Value, grant = RetryGrant },
            cancellationToken: ct));
        return requeued is null
            ? new RetryResult(false, await StateOfAsync(task, ct))
            : new RetryResult(true, StoredState(key: task.Value, status: requeued));
    }

    public async Task<TaskState?> StateOfAsync(TaskId task, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var status = await connection.QuerySingleOrDefaultAsync<string>(new CommandDefinition(
            """select status from tasks where slug = @slug""", new { slug = task.Value }, cancellationToken: ct));
        return status is null ? null : StoredState(key: task.Value, status: status);
    }

    public async Task<IReadOnlyList<OpenDelivery>> OpenDeliveriesAsync(CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var rows = await connection.QueryAsync<OpenDeliveryRow>(new CommandDefinition(
            """
            select id, slug, repo, pull_request_number, pushed_sha, status, attempt, state_since
            from tasks
            where merge_state = @open
            order by id
            """,
            new { open = PullRequestStateNames.Name(PullRequestState.Open) },
            cancellationToken: ct));
        return [.. rows.Select(row => new OpenDelivery(
            TaskId: row.Id,
            Task: StoredSlug(row.Slug),
            Repository: Stored(key: row.Slug, column: "repo", parse: () => RepositoryId.Parse(row.Repo)),
            PullRequestNumber: row.PullRequestNumber,
            PushedCommit: Stored(key: row.Slug, column: "pushed_sha", parse: () => CommitId.Parse(row.PushedSha)),
            State: StoredState(key: row.Slug, status: row.Status),
            Attempt: row.Attempt,
            StateSince: ToUtc(row.StateSince)))];
    }

    public async Task<IReadOnlyList<TaskId>> RecordPullRequestStateAsync(
        long taskId, PullRequestSnapshot state, IReadOnlyList<NewOutboxAction> actions, CancellationToken ct)
    {
        if (state.State == PullRequestState.Open)
        {
            return [];
        }

        await using var connection = await db.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);

        var finished = await connection.QuerySingleOrDefaultAsync<FinishedRow>(new CommandDefinition(
            """
            update tasks
            set merge_state = @state, merged_sha = @mergedSha, merge_changed_at = coalesce(@changedAt, now()), updated_at = now()
            where id = @taskId and merge_state = @open
            returning slug, pushed_sha, attempt
            """,
            new
            {
                taskId,
                state = PullRequestStateNames.Name(state.State),
                open = PullRequestStateNames.Name(PullRequestState.Open),
                mergedSha = state.State == PullRequestState.Merged ? state.HeadCommit.Value : null,
                changedAt = state.ChangedAt?.ToUniversalTime(),
            },
            transaction,
            cancellationToken: ct));
        if (finished is null)
        {
            return [];
        }

        var decision = state.State == PullRequestState.Closed ? DecisionClosed
            : finished.PushedSha == state.HeadCommit.Value ? DecisionMergedAsIs
            : DecisionMergedAfterChanges;
        await connection.ExecuteAsync(new CommandDefinition(
            """
            update decisions d
            set decided_at = now(),
                decision = case
                    when @decision = @mergedAsIs and exists (
                        select 1 from owner_commands c
                        where c.task_id = d.task_id and c.command = 'fix' and c.applied_at > coalesce(d.proposed_at, '-infinity')
                          and c.commented_at < coalesce(@changedAt, now()))
                    then @mergedAfterChanges
                    else @decision
                end
            where d.task_id = @taskId and d.action = 'merge' and d.decision is null
            """,
            new
            {
                taskId,
                decision,
                mergedAsIs = DecisionMergedAsIs,
                mergedAfterChanges = DecisionMergedAfterChanges,
                changedAt = state.ChangedAt?.ToUniversalTime(),
            },
            transaction,
            cancellationToken: ct));
        await InsertActionsAsync(connection, transaction, taskId, finished.Attempt, actions, ct);

        IReadOnlyList<TaskId> moved = [];
        if (state.State == PullRequestState.Closed)
        {
            TaskTransitions.Ensure(TaskState.Queued, TaskState.NeedsHuman);
            var slugs = await connection.QueryAsync<string>(new CommandDefinition(
                """
                update tasks
                set status = 'needs_human', status_reason = 'dependency ' || @slug || ' was closed without merge',
                    state_since = now(), updated_at = now()
                where status = 'queued' and id in (select task_id from task_dependencies where depends_on_id = @taskId)
                returning slug
                """,
                new { taskId, slug = finished.Slug },
                transaction,
                cancellationToken: ct));
            moved = [.. slugs.Select(StoredSlug)];
        }

        await transaction.CommitAsync(ct);
        return moved;
    }

    public async Task<IReadOnlyList<BlockedTask>> ParkBlockedTasksAsync(CancellationToken ct)
    {
        TaskTransitions.Ensure(TaskState.Queued, TaskState.NeedsHuman);
        await using var connection = await db.OpenAsync(ct);
        var rows = await connection.QueryAsync<BlockedRow>(new CommandDefinition(
            """
            update tasks t
            set status = 'needs_human', status_reason = 'dependency ' || b.slug || ' was closed without merge',
                state_since = now(), updated_at = now()
            from (
                select distinct on (d.task_id) d.task_id, p.slug
                from task_dependencies d join tasks p on p.id = d.depends_on_id
                where p.merge_state = @closed
                order by d.task_id, p.id) b
            where t.id = b.task_id and t.status = 'queued'
            returning t.slug as task_slug, b.slug as dependency_slug
            """,
            new { closed = PullRequestStateNames.Name(PullRequestState.Closed) },
            cancellationToken: ct));
        return [.. rows.Select(row => new BlockedTask(StoredSlug(row.TaskSlug), StoredSlug(row.DependencySlug)))];
    }

    public async Task<IReadOnlyList<IssueTask>> IssueTasksAsync(RepositoryId repository, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var rows = (await connection.QueryAsync<IssueTaskRow>(new CommandDefinition(
            """
            select t.id as task_id, t.slug, i.id as issue_row, i.number as issue, t.status, t.attempt, t.state_since,
                   t.status_reason, t.pull_request_number, t.merge_state
            from issues i join tasks t on t.id = i.task_id
            where i.repo = @repo
            order by i.number
            """,
            new { repo = LowercaseRepository(repository) },
            cancellationToken: ct))).ToList();

        var keys = rows.ToDictionary(row => row.TaskId, row => FailureReportKey(row.TaskId, row.Attempt, ToUtc(row.StateSince)));
        var reported = (await connection.QueryAsync<string>(new CommandDefinition(
            """select idempotency_key from outbox_actions where idempotency_key = any(@keys)""",
            new { keys = keys.Values.ToArray() },
            cancellationToken: ct))).ToHashSet();

        return [.. rows.Select(row => new IssueTask(
            row.TaskId,
            StoredSlug(row.Slug),
            row.IssueRow,
            row.Issue,
            StoredState(key: row.Slug, status: row.Status),
            row.Attempt,
            ToUtc(row.StateSince),
            row.StatusReason,
            row.PullRequestNumber,
            row.MergeState is null ? null : StoredMergeState(key: row.Slug, mergeState: row.MergeState),
            reported.Contains(keys[row.TaskId])))];
    }

    public async Task<long> RecordIssueAsync(RepositoryId repository, int number, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        return await connection.QuerySingleAsync<long>(new CommandDefinition(
            """
            insert into issues (repo, number) values (@repo, @number)
            on conflict (repo, number) do update set repo = issues.repo
            returning id
            """,
            new { repo = LowercaseRepository(repository), number },
            cancellationToken: ct));
    }

    public async Task<bool> CloseAsync(long taskId, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var closed = await connection.ExecuteAsync(new CommandDefinition(
            """
            update tasks
            set status = 'closed', status_reason = 'issue closed', state_since = now(), updated_at = now()
            where id = @taskId and status = any(@closable)
            """,
            new { taskId, closable = ClosableNames },
            cancellationToken: ct));
        return closed > 0;
    }

    public async Task<CommandOutcome> ApplyCommandAsync(
        OwnerCommand command, string appendix, IReadOnlyList<NewOutboxAction> actions, CancellationToken ct)
    {
        if (actions.Any(action => action.Purpose is null))
        {
            throw new ArgumentException("An outbox action written with a command needs a purpose.", nameof(actions));
        }

        await using var connection = await db.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);

        var recorded = await connection.ExecuteAsync(new CommandDefinition(
            """
            insert into owner_commands (comment_id, task_id, attempt, command, argument, commented_at)
            values (@commentId, @taskId, @attempt, @command, @argument, @commentedAt)
            on conflict (comment_id) do nothing
            """,
            new
            {
                commentId = command.CommentId,
                taskId = command.TaskId,
                attempt = command.Attempt,
                command = OwnerCommandKindNames.Name(command.Kind),
                argument = command.Text,
                commentedAt = command.CommentedAt.ToUniversalTime(),
            },
            transaction,
            cancellationToken: ct));

        var task = await connection.QuerySingleAsync<CommandTargetRow>(new CommandDefinition(
            """select status, attempt, merge_state from tasks where id = @taskId for no key update""",
            new { taskId = command.TaskId },
            transaction,
            cancellationToken: ct));
        var state = StoredState(key: KeyOf(command.TaskId), status: task.Status);
        if (recorded == 0)
        {
            return new CommandOutcome(CommandStatus.AlreadyApplied, state);
        }

        if (task.Attempt != command.Attempt || !Fits(command.Kind, state, task.MergeState))
        {
            await transaction.RollbackAsync(ct);
            return new CommandOutcome(CommandStatus.NotApplicable, state);
        }

        TaskTransitions.Ensure(state, TaskState.Queued);
        await connection.ExecuteAsync(new CommandDefinition(
            """
            update tasks
            set spec = spec || @appendix, status = 'queued', state_since = now(), status_reason = null,
                available_at = now(), max_attempt = attempt + @grant, updated_at = now(),
                retried_at = case when @retry then @commentedAt else retried_at end
            where id = @taskId
            """,
            new
            {
                taskId = command.TaskId,
                appendix,
                grant = RetryGrant,
                retry = command.Kind == OwnerCommandKind.Retry,
                commentedAt = command.CommentedAt.ToUniversalTime(),
            },
            transaction,
            cancellationToken: ct));
        await InsertActionsAsync(connection, transaction, command.TaskId, command.Attempt, actions, ct);

        await transaction.CommitAsync(ct);
        return new CommandOutcome(CommandStatus.Applied, TaskState.Queued);
    }

    public async Task<PullRequestState?> MergeStateOfAsync(long taskId, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var state = await connection.QuerySingleOrDefaultAsync<string>(new CommandDefinition(
            """select merge_state from tasks where id = @taskId""", new { taskId }, cancellationToken: ct));
        return state is null ? null : StoredMergeState(key: KeyOf(taskId), mergeState: state);
    }

    private static string LowercaseRepository(RepositoryId repository) => repository.ToString().ToLowerInvariant();

    // A row with only its id in hand is named by that id, any other by its slug.
    private static string KeyOf(long taskId) => taskId.ToString(CultureInfo.InvariantCulture);

    private static TaskState StoredState(string key, string status) =>
        TaskStateNames.TryParse(status, out var state)
            ? state
            : throw Unknown(key: key, column: "status", value: status);

    private static PullRequestState StoredMergeState(string key, string mergeState) =>
        PullRequestStateNames.TryParse(mergeState, out var state)
            ? state
            : throw Unknown(key: key, column: "merge_state", value: mergeState);

    private static TaskKind StoredKind(string key, string kind) =>
        TaskKindNames.TryParse(kind, out var parsed)
            ? parsed
            : throw Unknown(key: key, column: "kind", value: kind);

    private static TaskId StoredSlug(string slug) => Stored(key: slug, column: "slug", parse: () => TaskId.Parse(slug));

    // A stored value that its value object refuses throws StoredDataException naming the column, with the refusal inside.
    private static T Stored<T>(string key, string column, Func<T> parse)
    {
        try
        {
            return parse();
        }
        catch (InvalidInputException exception)
        {
            throw new StoredDataException(
                table: TasksTable, key: key, reason: $"its {column} is invalid: {exception.Message.TrimEnd('.')}",
                innerException: exception);
        }
    }

    private static StoredDataException Unknown(string key, string column, string value) =>
        new(table: TasksTable, key: key, reason: $"its {column} '{value}' is unknown");

    private static DateTimeOffset ToUtc(DateTime stateSince) => new(DateTime.SpecifyKind(stateSince, DateTimeKind.Utc));

    private static string FailureReportKey(long taskId, int attempt, DateTimeOffset stateSince) =>
        OutboxKeys.For(taskId, attempt, OutboxActionType.PostComment, FailureComment.PurposeFor(stateSince));

    private static bool Fits(OwnerCommandKind kind, TaskState state, string? mergeState) => kind switch
    {
        OwnerCommandKind.Answer => state == TaskState.AwaitingAnswer,
        OwnerCommandKind.Retry => state == TaskState.NeedsHuman,
        OwnerCommandKind.Fix => state == TaskState.Delivered && mergeState == PullRequestStateNames.Name(PullRequestState.Open),
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    private static async Task MoveAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, Lease lease, TaskState from, TaskState to, string? reason,
        CancellationToken ct)
    {
        var updated = await connection.ExecuteAsync(new CommandDefinition(
            """
            update tasks
            set status = @to, status_reason = @reason, state_since = now(), updated_at = now(),
                lease_owner = case when @keepLease then lease_owner end,
                lease_expires_at = case when @keepLease then lease_expires_at end
            where id = @taskId and attempt = @attempt and lease_owner = @owner and status = @from
            """,
            new
            {
                taskId = lease.TaskId,
                attempt = lease.Attempt,
                owner = lease.Holder,
                from = TaskStateNames.Name(from),
                to = TaskStateNames.Name(to),
                reason,
                keepLease = to.IsLeased,
            },
            transaction,
            cancellationToken: ct));
        if (updated == 0)
        {
            throw new LeaseLostException(lease);
        }
    }

    // A task keeps one merge decision without a decision.
    // While the pull request is open the first proposal stands, because the owner's decision
    // will compare it with that pull request. When the task has an open decision and no open pull request, an earlier
    // delivery failed before the pull request existed, so the row is rewritten with this attempt's proposal. The proposal
    // time is the time the review run recorded its verdict, read here and not taken from the delivery.
    private static async Task InsertProposalAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, long taskId, MergeProposal proposal, CancellationToken ct)
    {
        var state = await connection.QuerySingleAsync<ProposalState>(new CommandDefinition(
            """
            select exists (select 1 from decisions where task_id = @taskId and action = 'merge' and decision is null)
                       as HasOpenDecision,
                   coalesce((select merge_state = @open from tasks where id = @taskId), false) as PullRequestOpen
            """,
            new { taskId, open = PullRequestStateNames.Name(PullRequestState.Open) },
            transaction,
            cancellationToken: ct));
        if (state is { HasOpenDecision: true, PullRequestOpen: true })
        {
            return;
        }

        var parameters = new
        {
            taskId,
            category = proposal.Category,
            recommendation = MergeRecommendationNames.Name(proposal.Recommendation),
            run = proposal.ReviewRun.Value,
        };
        var written = await connection.ExecuteAsync(new CommandDefinition(
            state.HasOpenDecision
                ? """
                  update decisions d
                  set category = @category, proposal = @recommendation, proposal_run_id = run.id,
                      proposed_at = (run.result->>'recordedAt')::timestamptz
                  from runs run
                  where d.task_id = @taskId and d.action = 'merge' and d.decision is null
                    and run.id = @run and run.result->>'recordedAt' is not null
                  """
                : """
                  insert into decisions (task_id, action, category, proposal, proposal_run_id, proposed_at)
                  select @taskId, 'merge', @category, @recommendation, run.id, (run.result->>'recordedAt')::timestamptz
                  from runs run
                  where run.id = @run and run.result->>'recordedAt' is not null
                  """,
            parameters,
            transaction,
            cancellationToken: ct));
        if (written == 0)
        {
            throw new InvalidOperationException($"Review run {proposal.ReviewRun.Value} has no recorded verdict.");
        }
    }

    private static async Task InsertActionsAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, long taskId, int attempt,
        IReadOnlyList<NewOutboxAction> actions, CancellationToken ct)
    {
        foreach (var action in actions)
        {
            await connection.ExecuteAsync(new CommandDefinition(
                """
                insert into outbox_actions (task_id, attempt, seq, type, idempotency_key, payload)
                select @taskId, @attempt, coalesce(max(seq), 0) + 1, @type, @key, @payload::jsonb
                from outbox_actions where task_id = @taskId
                on conflict (idempotency_key) do nothing
                """,
                new
                {
                    taskId,
                    attempt,
                    type = OutboxActionTypeNames.Name(action.Type),
                    key = OutboxKeys.For(taskId, attempt, action.Type, action.Purpose),
                    payload = OutboxPayloadCodec.Serialize(action.Payload),
                },
                transaction,
                cancellationToken: ct));
        }
    }

    private static async Task LinkAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, long id, TaskSpec spec, CancellationToken ct)
    {
        var slugs = spec.DependsOn.Select(d => d.Value).Concat(spec.Parent is null ? [] : [spec.Parent.Value]).ToArray();
        var known = (await connection.QueryAsync<LinkedRow>(new CommandDefinition(
            """select id, slug, kind from tasks where slug = any(@slugs)""", new { slugs }, transaction, cancellationToken: ct)))
            .ToDictionary(row => row.Slug);

        foreach (var dependency in spec.DependsOn.Where(d => !known.ContainsKey(d.Value)))
        {
            throw new InvalidInputException($"Task {spec.Id} depends on unknown task {dependency}.");
        }

        if (spec.Parent is { } parent && !known.ContainsKey(parent.Value))
        {
            throw new InvalidInputException($"Task {spec.Id} has unknown parent {parent}.");
        }

        var dependsOnSpec = spec.DependsOn.Any(d => StoredKind(key: d.Value, kind: known[d.Value].Kind) == TaskKind.Spec);
        if (spec.Kind == TaskKind.Feature && !dependsOnSpec)
        {
            throw new InvalidInputException($"Task {spec.Id} is a feature and must depend on a spec task.");
        }

        if (spec.Parent is { } linked)
        {
            await connection.ExecuteAsync(new CommandDefinition(
                """update tasks set parent_id = @parentId where id = @id""",
                new { parentId = known[linked.Value].Id, id },
                transaction,
                cancellationToken: ct));
        }

        foreach (var dependency in spec.DependsOn)
        {
            await connection.ExecuteAsync(new CommandDefinition(
                """insert into task_dependencies (task_id, depends_on_id) values (@id, @dependsOnId)""",
                new { id, dependsOnId = known[dependency.Value].Id },
                transaction,
                cancellationToken: ct));
        }
    }

    private sealed class StateRow
    {
        public long Id { get; set; }

        public string Status { get; set; } = "";
    }

    private sealed class LinkedRow
    {
        public long Id { get; set; }

        public string Slug { get; set; } = "";

        public string Kind { get; set; } = "";
    }

    private sealed class ClaimRow
    {
        public long Id { get; set; }

        public string Slug { get; set; } = "";

        public string Repo { get; set; } = "";

        public string BaseBranch { get; set; } = "";

        public string Spec { get; set; } = "";

        public int Attempt { get; set; }

        public string[] Labels { get; set; } = [];

        public int? PullRequestNumber { get; set; }

        public string? PushedSha { get; set; }

        public string? MergeState { get; set; }

        public int? Issue { get; set; }

        public string? Request { get; set; }

        public bool RetriedAfterFinish { get; set; }
    }

    private sealed class IssueTaskRow
    {
        public long TaskId { get; set; }

        public string Slug { get; set; } = "";

        public long IssueRow { get; set; }

        public int Issue { get; set; }

        public string Status { get; set; } = "";

        public int Attempt { get; set; }

        public DateTime StateSince { get; set; }

        public string? StatusReason { get; set; }

        public int? PullRequestNumber { get; set; }

        public string? MergeState { get; set; }
    }

    private sealed class CommandTargetRow
    {
        public string Status { get; set; } = "";

        public int Attempt { get; set; }

        public string? MergeState { get; set; }
    }

    private sealed class OpenDeliveryRow
    {
        public long Id { get; set; }

        public string Slug { get; set; } = "";

        public string Repo { get; set; } = "";

        public int PullRequestNumber { get; set; }

        public string PushedSha { get; set; } = "";

        public string Status { get; set; } = "";

        public int Attempt { get; set; }

        public DateTime StateSince { get; set; }
    }

    private sealed class ProposalState
    {
        public bool HasOpenDecision { get; set; }

        public bool PullRequestOpen { get; set; }
    }

    private sealed class FinishedRow
    {
        public string Slug { get; set; } = "";

        public string? PushedSha { get; set; }

        public int Attempt { get; set; }
    }

    private sealed class BlockedRow
    {
        public string TaskSlug { get; set; } = "";

        public string DependencySlug { get; set; } = "";
    }

    private sealed class ReapedRow
    {
        public long Id { get; set; }

        public string Status { get; set; } = "";
    }
}
