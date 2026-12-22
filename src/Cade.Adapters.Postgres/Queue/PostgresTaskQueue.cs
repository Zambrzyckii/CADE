using Cade.Adapters.Postgres.Delivery;
using Cade.Adapters.Postgres.Runs;
using Cade.Application.Intake;
using Cade.Application.Outbox;
using Cade.Application.Policy;
using Cade.Application.Ports;
using Cade.Application.Queue;
using Cade.Domain.Errors;
using Cade.Domain.Repositories;
using Cade.Domain.Reviews;
using Cade.Domain.Tasks;
using Npgsql;

namespace Cade.Adapters.Postgres.Queue;

internal sealed class PostgresTaskQueue(NpgsqlDataSource db) : ITaskQueue
{
    private const string SlugConstraint = "tasks_slug_key";

    private static readonly string[] LeasedNames = [.. TaskStates.Leased.Select(TaskStateNames.Name)];
    private static readonly string QueuedName = TaskStateNames.Name(TaskState.Queued);
    private static readonly string NeedsHumanName = TaskStateNames.Name(TaskState.NeedsHuman);

    public async Task<EnqueueResult> EnqueueAsync(NewTask task, CancellationToken ct)
    {
        var fromIssue = task.Source == TaskSource.GitHubIssue;
        if (!fromIssue && IssueTaskIds.ReservedMessage(task.Spec.Id) is { } reserved)
        {
            throw new InvalidInputException(reserved);
        }

        await using var connection = await db.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);

        if (await InsertTaskAsync(connection, transaction, task, ct) is not { } id)
        {
            return await ExistingAsync(connection, transaction, task, ct);
        }

        await LinkAsync(connection, transaction, id, task.Spec, ct);
        if (fromIssue)
        {
            await LinkIssueAsync(connection, transaction, id, task, ct);
        }

        await transaction.CommitAsync(ct);
        return new EnqueueResult(new TaskKey(id), true, TaskState.Queued);
    }

    public async Task<Claim?> ClaimAsync(string holder, TimeSpan duration, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var row = await connection.QuerySingleOrDefaultAsync<ClaimRow>(
            """
            update tasks
            set status = @running, attempt = attempt + 1, lease_owner = @owner,
                lease_expires_at = now() + @duration, status_reason = null, state_since = now(), updated_at = now()
            where id = (
                select t.id from tasks t
                where t.status = @queued and t.available_at <= now()
                  and not exists (
                      select 1 from task_dependencies d join tasks p on p.id = d.depends_on_id
                      where d.task_id = t.id and p.merge_state is distinct from @merged)
                order by t.priority desc, t.id
                for update of t skip locked
                limit 1)
            returning id, slug, repo, base_branch, spec, attempt, labels, pull_request_number, pushed_sha, merge_state,
                continuation_source,
                (select i.number from issues i where i.task_id = tasks.id) as issue,
                (select r.request from review_rounds r
                 where r.task_id = tasks.id and r.pull_request_number = tasks.pull_request_number and r.started)
                as review_request,
                (select c.argument from owner_commands c
                 where c.task_id = tasks.id and (c.command = @fix or (c.command = @retry and c.argument <> ''))
                 order by c.applied_at desc, c.comment_id desc limit 1) as owner_request,
                (retried_at is not null and merge_changed_at is not null and retried_at > merge_changed_at)
                as retried_after_finish,
                (select count(*)::int from decisions d
                 where d.task_id = tasks.id and d.action = @approveSplit and d.decision = @rejected
                   and (tasks.retried_at is null or d.decided_at > tasks.retried_at)) as split_rejections
            """,
            new
            {
                owner = holder,
                duration,
                merged = PullRequestStateNames.Name(PullRequestState.Merged),
                running = TaskStateNames.Name(TaskState.Running),
                queued = QueuedName,
                fix = OwnerCommandKindNames.Name(OwnerCommandKind.Fix),
                retry = OwnerCommandKindNames.Name(OwnerCommandKind.Retry),
                approveSplit = DecisionNames.ApproveSplitAction,
                rejected = DecisionNames.Rejected,
            },
            transaction: null,
            ct);
        if (row is null)
        {
            return null;
        }

        var id = TaskSql.StoredSlug(row.Slug);
        var spec = TaskSql.Stored(
            key: row.Slug, column: "spec", parse: () => TaskSpec.Parse(id, row.Spec, "the spec"));
        var (source, request) = RequestOf(row);
        // A row without a pull request starts fresh, also with the pushed commit of a push whose pull request never opened.
        var link = TaskSql.StoredLink(key: row.Slug, number: row.PullRequestNumber, mergeState: row.MergeState);
        var start = link is null
            ? new AttemptStart.Fresh()
            : AttemptStart.For(
                link,
                row.PushedSha is { } pushed
                    ? TaskSql.Stored(key: row.Slug, column: "pushed_sha", parse: () => CommitId.Parse(pushed))
                    : throw new StoredDataException(
                        table: TaskSql.TasksTable, key: row.Slug,
                        reason: $"its pull_request_number {link.Number} has no pushed_sha"),
                request,
                source,
                row.RetriedAfterFinish);
        var task = new QueuedTask(
            new TaskKey(row.Id), spec, TaskSql.Stored(key: row.Slug, column: "repo", parse: () => RepositoryId.Parse(row.Repo)),
            TaskSql.Stored(key: row.Slug, column: "base_branch", parse: () => BranchName.Parse(row.BaseBranch)))
        {
            Issue = row.Issue is { } issue ? new IssueNumber(issue) : null,
            Labels = row.Labels,
            Start = start,
            Source = source,
            SplitRejections = row.SplitRejections,
        };
        return new Claim(task, new Lease(task.Key, row.Attempt, holder));
    }

    public async Task RenewAsync(Lease lease, TimeSpan duration, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var updated = await connection.ExecuteAsync(
            """
            update tasks set lease_expires_at = now() + @duration, updated_at = now()
            where id = @taskId and attempt = @attempt and lease_owner = @owner and status = any(@leased)
            """,
            new { taskId = lease.TaskKey, attempt = lease.Attempt, owner = lease.Holder, duration, leased = LeasedNames },
            transaction: null,
            ct);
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
        await TaskSql.InsertActionsAsync(connection, transaction, lease.TaskKey, lease.Attempt, actions, ct);

        await transaction.CommitAsync(ct);
    }

    public async Task DeliverAsync(
        Lease lease, MergeProposal? proposal, IReadOnlyList<NewOutboxAction> actions, CancellationToken ct)
    {
        TaskTransitions.Ensure(TaskState.Gated, TaskState.Delivering);
        await using var connection = await db.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);

        await MoveAsync(connection, transaction, lease, TaskState.Gated, TaskState.Delivering, null, ct);
        if (proposal is not null)
        {
            await InsertProposalAsync(connection, transaction, lease.TaskKey, proposal, ct);
        }

        await TaskSql.InsertActionsAsync(connection, transaction, lease.TaskKey, lease.Attempt, actions, ct);

        await transaction.CommitAsync(ct);
    }

    public async Task ProposeSplitAsync(
        Lease lease, SplitDecision split, string reason, IReadOnlyList<NewOutboxAction> actions, CancellationToken ct)
    {
        TaskTransitions.Ensure(TaskState.Running, TaskState.AwaitingDecision);
        await using var connection = await db.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);

        await MoveAsync(connection, transaction, lease, TaskState.Running, TaskState.AwaitingDecision, reason, ct);
        await InsertSplitAsync(connection, transaction, lease.TaskKey, split, ct);
        await TaskSql.InsertActionsAsync(connection, transaction, lease.TaskKey, lease.Attempt, actions, ct);

        await transaction.CommitAsync(ct);
    }

    public async Task<TaskState> RequeueAsync(
        Lease lease, TaskState from, string reason, TimeSpan delay, bool spendsAttempt, CancellationToken ct)
    {
        TaskTransitions.Ensure(from, TaskState.Queued);
        TaskTransitions.Ensure(from, TaskState.NeedsHuman);
        await using var connection = await db.OpenAsync(ct);
        var status = await connection.QuerySingleOrDefaultAsync<string>(
            """
            update tasks
            set status = case when attempt >= max_attempt + @grant then @needsHuman else @queued end,
                status_reason = case when attempt >= max_attempt + @grant then @reason || ', no attempts left' else @reason end,
                available_at = case when attempt >= max_attempt + @grant then available_at else now() + @delay end,
                max_attempt = max_attempt + @grant,
                lease_owner = null, lease_expires_at = null, state_since = now(), updated_at = now()
            where id = @taskId and attempt = @attempt and lease_owner = @owner and status = @from
            returning status
            """,
            new
            {
                taskId = lease.TaskKey,
                attempt = lease.Attempt,
                owner = lease.Holder,
                from = TaskStateNames.Name(from),
                reason,
                delay,
                grant = spendsAttempt ? 0 : 1,
                needsHuman = NeedsHumanName,
                queued = QueuedName,
            },
            transaction: null,
            ct);
        return status is null
            ? throw new LeaseLostException(lease)
            : TaskSql.StoredState(key: TaskSql.KeyOf(lease.TaskKey.Value), status: status);
    }

    public async Task<IReadOnlyList<ReapedTask>> ReapAsync(CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var rows = await connection.QueryAsync<ReapedRow>(
            """
            update tasks
            set status = case when attempt >= max_attempt then @needsHuman else @queued end,
                status_reason = case when attempt >= max_attempt then 'lease expired, no attempts left' else 'lease expired' end,
                available_at = case when attempt >= max_attempt then available_at else now() end,
                lease_owner = null, lease_expires_at = null, state_since = now(), updated_at = now()
            where lease_expires_at < now() and status = any(@leased)
            returning id, status
            """,
            new { leased = LeasedNames, needsHuman = NeedsHumanName, queued = QueuedName },
            transaction: null,
            ct);
        return [.. rows.Select(row => new ReapedTask(
            new TaskKey(row.Id), TaskSql.StoredState(key: TaskSql.KeyOf(row.Id), status: row.Status)))];
    }

    public async Task<TransitionResult> RetryAsync(TaskId task, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var requeued = await connection.QuerySingleOrDefaultAsync<string>(
            """
            update tasks
            set status = @queued, status_reason = null, available_at = now(), max_attempt = attempt + @grant,
                state_since = now(), retried_at = now(), updated_at = now()
            where slug = @slug and status = @needsHuman
            returning status
            """,
            new { slug = task.Value, grant = TaskSql.RetryGrant, queued = QueuedName, needsHuman = NeedsHumanName },
            transaction: null,
            ct);
        if (requeued is not null)
        {
            return new TransitionResult.Applied(
                From: TaskState.NeedsHuman, To: TaskSql.StoredState(key: task.Value, status: requeued));
        }

        return await StateOfAsync(task, ct) is { } current
            ? new TransitionResult.NotApplicable(current)
            : new TransitionResult.Missing();
    }

    // The stored source outlives the pull request it was written for. Without a started round of the current one the
    // continuation is the owner's.
    private static (ContinuationSource Source, string? Request) RequestOf(ClaimRow row)
    {
        if (!ContinuationSourceNames.TryParse(row.ContinuationSource, out var stored))
        {
            throw TaskSql.Unknown(
                table: TaskSql.TasksTable, key: row.Slug, column: "continuation_source", value: row.ContinuationSource);
        }

        return stored == ContinuationSource.ExternalReview && row.ReviewRequest is { } review
            ? (ContinuationSource.ExternalReview, review)
            : (ContinuationSource.Owner, row.OwnerRequest);
    }

    private static async Task<long?> InsertTaskAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, NewTask task, CancellationToken ct)
    {
        var spec = task.Spec;
        var externalId = task.ExternalId;
        try
        {
            return await connection.QuerySingleOrDefaultAsync<long?>(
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
                ct);
        }
        catch (PostgresException error)
            when (error.SqlState == PostgresErrorCodes.UniqueViolation && error.ConstraintName == SlugConstraint)
        {
            throw new InvalidInputException($"Task {spec.Id} already exists for another issue or file.");
        }
    }

    private static async Task<EnqueueResult> ExistingAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, NewTask task, CancellationToken ct)
    {
        var externalId = task.ExternalId;
        var existing = await connection.QuerySingleAsync<StateRow>(
            """select id, status from tasks where source = @source and external_id = @externalId""",
            new { source = TaskSourceNames.Name(task.Source), externalId },
            transaction,
            ct);
        return new EnqueueResult(
            new TaskKey(existing.Id), false, TaskSql.StoredState(key: TaskSql.KeyOf(existing.Id), status: existing.Status));
    }

    private static async Task LinkAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, long id, TaskSpec spec, CancellationToken ct)
    {
        var slugs = spec.DependsOn.Select(d => d.Value).Concat(spec.Parent is null ? [] : [spec.Parent.Value]).ToArray();
        var known = (await connection.QueryAsync<LinkedRow>(
            """select id, slug, kind from tasks where slug = any(@slugs)""", new { slugs }, transaction, ct))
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
            await connection.ExecuteAsync(
                """update tasks set parent_id = @parentId where id = @id""",
                new { parentId = known[linked.Value].Id, id },
                transaction,
                ct);
        }

        foreach (var dependency in spec.DependsOn)
        {
            await connection.ExecuteAsync(
                """insert into task_dependencies (task_id, depends_on_id) values (@id, @dependsOnId)""",
                new { id, dependsOnId = known[dependency.Value].Id },
                transaction,
                ct);
        }
    }

    private static TaskKind StoredKind(string key, string kind) =>
        TaskKindNames.TryParse(kind, out var parsed)
            ? parsed
            : throw TaskSql.Unknown(table: TaskSql.TasksTable, key: key, column: "kind", value: kind);

    private static async Task LinkIssueAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, long id, NewTask task, CancellationToken ct)
    {
        var issueRepo = TaskSql.LowercaseRepository(task.Repository);
        var linked = await connection.ExecuteAsync(
            """
            insert into issues (repo, number, task_id) values (@repo, @number, @taskId)
            on conflict (repo, number) do update set task_id = excluded.task_id where issues.task_id is null
            """,
            new { repo = issueRepo, number = task.IssueNumber, taskId = id },
            transaction,
            ct);
        if (linked == 0)
        {
            throw new InvalidInputException($"Issue {issueRepo}#{task.IssueNumber} already belongs to another task.");
        }
    }

    private static async Task MoveAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, Lease lease, TaskState from, TaskState to, string? reason,
        CancellationToken ct)
    {
        var updated = await connection.ExecuteAsync(
            """
            update tasks
            set status = @to, status_reason = @reason, state_since = now(), updated_at = now(),
                lease_owner = case when @keepLease then lease_owner end,
                lease_expires_at = case when @keepLease then lease_expires_at end
            where id = @taskId and attempt = @attempt and lease_owner = @owner and status = @from
            """,
            new
            {
                taskId = lease.TaskKey,
                attempt = lease.Attempt,
                owner = lease.Holder,
                from = TaskStateNames.Name(from),
                to = TaskStateNames.Name(to),
                reason,
                keepLease = to.IsLeased,
            },
            transaction,
            ct);
        if (updated == 0)
        {
            throw new LeaseLostException(lease);
        }
    }

    // The unique index decisions_open keeps one open merge decision per task.
    // The insert uses it as its conflict target.
    // An attempt that proposes nothing passes no proposal, so the first proposal stands through a continuation the owner
    // asked for.
    // Any other attempt rewrites the open row, because the owner decides on the commit that this attempt delivers.
    // The proposal time is the time the review run recorded its verdict, read here and not taken from the delivery.
    private static async Task InsertProposalAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, TaskKey task, MergeProposal proposal, CancellationToken ct)
    {
        var recorded = await connection.QuerySingleAsync<bool>(
            """
            with run as (
                select id, result from runs where id = @run and result->>'recordedAt' is not null
            ),
            written as (
                insert into decisions (task_id, action, category, proposal, proposal_run_id, proposed_at, reviewed_sha)
                select @taskId, @mergeAction, @category, @recommendation, run.id, (run.result->>'recordedAt')::timestamptz,
                    run.result->>'commit'
                from run
                on conflict (task_id, action) where decision is null do update
                set category = excluded.category, proposal = excluded.proposal, proposal_run_id = excluded.proposal_run_id,
                    proposed_at = excluded.proposed_at, reviewed_sha = excluded.reviewed_sha
            )
            select exists (select 1 from run)
            """,
            new
            {
                taskId = task,
                category = proposal.Category,
                recommendation = MergeRecommendationNames.Name(proposal.Recommendation),
                run = proposal.ReviewRun.Value,
                mergeAction = DecisionNames.MergeAction,
            },
            transaction,
            ct);
        if (!recorded)
        {
            throw new InvalidOperationException($"Review run {proposal.ReviewRun.Value} has no recorded verdict.");
        }
    }

    // The proposal time is the time the plan run recorded its split. A run that recorded only refused problems has no split
    // to approve.
    private static async Task InsertSplitAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, TaskKey task, SplitDecision split, CancellationToken ct)
    {
        var recorded = await connection.QuerySingleAsync<bool>(
            """
            with run as (
                select id, result from runs
                where id = @run and result->'split' is not null and result->>'recordedAt' is not null
            ),
            written as (
                insert into decisions (task_id, action, category, proposal, proposal_run_id, proposed_at, payload)
                select @taskId, @approveSplit, @category, @proposal, run.id, (run.result->>'recordedAt')::timestamptz,
                    @payload::jsonb
                from run
                on conflict (task_id, action) where decision is null do update
                set category = excluded.category, proposal = excluded.proposal, proposal_run_id = excluded.proposal_run_id,
                    proposed_at = excluded.proposed_at, payload = excluded.payload
            )
            select exists (select 1 from run)
            """,
            new
            {
                taskId = task,
                approveSplit = DecisionNames.ApproveSplitAction,
                category = SplitDecision.Category,
                proposal = DecisionNames.SplitProposal,
                run = split.PlanRun.Value,
                payload = RunEvidenceCodec.Serialize(split.Proposal),
            },
            transaction,
            ct);
        if (!recorded)
        {
            throw new InvalidOperationException($"Plan run {split.PlanRun.Value} has no recorded split.");
        }
    }

    private async Task<TaskState?> StateOfAsync(TaskId task, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var status = await connection.QuerySingleOrDefaultAsync<string>(
            """select status from tasks where slug = @slug""", new { slug = task.Value }, transaction: null, ct);
        return status is null ? null : TaskSql.StoredState(key: task.Value, status: status);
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

        public string ContinuationSource { get; set; } = "";

        public int? Issue { get; set; }

        public string? ReviewRequest { get; set; }

        public string? OwnerRequest { get; set; }

        public bool RetriedAfterFinish { get; set; }

        public int SplitRejections { get; set; }
    }

    private sealed class ReapedRow
    {
        public long Id { get; set; }

        public string Status { get; set; } = "";
    }
}
