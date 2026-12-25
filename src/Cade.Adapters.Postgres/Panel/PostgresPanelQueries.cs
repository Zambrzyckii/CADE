using System.Data;
using System.Globalization;
using Cade.Adapters.Postgres.Delivery;
using Cade.Adapters.Postgres.Queue;
using Cade.Adapters.Postgres.Runs;
using Cade.Application.Panel;
using Cade.Application.Ports;
using Cade.Domain.Errors;
using Cade.Domain.Findings;
using Cade.Domain.Jobs;
using Cade.Domain.Planning;
using Cade.Domain.Repositories;
using Cade.Domain.Reviews;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;
using Npgsql;

namespace Cade.Adapters.Postgres.Panel;

internal sealed class PostgresPanelQueries(NpgsqlDataSource db, IRunEvidenceStore evidence) : IPanelQueries
{
    private const string RunsTable = "runs";
    private const string JobsTable = "jobs";
    private const string FindingsTable = "findings";
    private const string DecisionsTable = "decisions";

    private const string TaskSelect =
        """
        select t.id, t.slug, t.repo, t.title, i.number as issue, t.kind, t.status, t.status_reason, t.merge_state,
            t.attempt, t.pull_request_number, t.state_since, t.created_at,
            coalesce(t.lease_expires_at > now(), false) as has_live_lease,
            exists (select 1 from decisions d where d.task_id = t.id and d.action = @approveSplit and d.decision is null)
                as has_open_split,
            totals.runs, totals.cost_usd, newest.id as newest_run_id, newest.kind as newest_run_kind,
            newest.passed as newest_run_passed, newest.decision as newest_run_decision
        from tasks t
        left join issues i on i.task_id = t.id
        cross join lateral (
            select count(*)::int as runs, coalesce(sum(r.total_cost_usd), 0) as cost_usd
            from runs r where r.task_id = t.id) totals
        left join lateral (
            select r.id, r.kind, r.result->'verification'->>'passed' as passed, r.result->'verdict'->>'decision' as decision
            from runs r where r.task_id = t.id
            order by r.started_at desc, r.id desc
            limit 1) newest on true
        """;

    private const string RunSelect =
        """
        select r.id, r.kind, r.task_id, r.job_id, r.attempt, r.model, r.started_at, r.duration_ms, r.outcome, r.error,
            r.total_cost_usd, r.num_turns, r.tool_calls, r.record_path, t.slug, t.title, i.number as issue,
            coalesce(t.repo, j.repo) as repo, (r.result->'verification')::text as verification,
            r.result->>'verifiedAt' as verified_at, (r.result->'verdict')::text as verdict, r.result->>'question' as question,
            r.result->>'askedAt' as asked_at, r.result->'split' is not null as has_split
        from runs r
        left join tasks t on t.id = r.task_id
        left join issues i on i.task_id = t.id
        left join jobs j on j.id = r.job_id
        """;

    private static readonly string[] ActiveNames =
        [.. TaskStates.Leased.Append(TaskState.Queued).Append(TaskState.Delivering).Select(TaskStateNames.Name)];

    /// <summary>
    /// The state of a delivered task is not among these, because such a task waits only while its pull request is open.
    /// </summary>
    private static readonly string[] WaitingNames =
    [
        TaskStateNames.Name(TaskState.AwaitingAnswer),
        TaskStateNames.Name(TaskState.AwaitingDecision),
        TaskStateNames.Name(TaskState.NeedsHuman),
    ];

    public async Task<IReadOnlyList<ActiveTaskRow>> ListActiveAsync(CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var rows = await connection.QueryAsync<ActiveSelectRow>(
            """
            select t.id, t.slug, t.repo, t.title, i.number as issue, t.kind, t.status, t.attempt, t.state_since,
                coalesce(t.lease_expires_at > now(), false) as has_live_lease
            from tasks t left join issues i on i.task_id = t.id
            where t.status = any(@states)
            order by t.state_since, t.id
            """,
            new { states = ActiveNames },
            transaction: null,
            ct);
        return [.. rows.Select(ToActiveTask)];
    }

    public async Task<IReadOnlyList<WaitingItem>> ListWaitingAsync(CancellationToken ct)
    {
        var read = await ReadWaitingAsync(ct);
        var items = new List<WaitingItem>();
        foreach (var row in read.Tasks)
        {
            items.Add(await ToWaitingTaskAsync(row, read, ct));
        }

        items.AddRange(read.Findings.Select(ToWaitingFinding));
        return [.. items.OrderBy(item => item.Since)];
    }

    public async Task<IReadOnlyList<RunRow>> ListRunsAsync(DateTimeOffset since, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var rows = await connection.QueryAsync<RunSelectRow>(
            RunSelect + " where r.started_at >= @since order by r.started_at desc, r.id desc",
            new { since = since.ToUniversalTime() },
            transaction: null,
            ct);
        return [.. rows.Select(ToRun)];
    }

    /// <summary>
    /// The findings statement gives a duplicate the issue of the finding it repeats, or the issue that finding itself repeats.
    /// </summary>
    public async Task<IReadOnlyList<NightRow>> ListNightsAsync(int nights, TimeSpan runLimit, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var snapshot = await BeginSnapshotAsync(connection, ct);
        var jobs = (await connection.QueryAsync<JobSelectRow>(
            """
            select id, repo, night, window_start, window_end, outcome, progress, reason, runs_started, finished_at,
                window_end + @runLimit < now() as is_window_over
            from jobs
            where night in (select distinct night from jobs order by night desc limit @nights)
            order by night desc, repo
            """,
            new { nights, runLimit },
            snapshot,
            ct)).ToList();
        var ids = jobs.Select(job => job.Id).ToArray();
        var runs = (await connection.QueryAsync<RunSelectRow>(
            RunSelect + " where r.job_id = any(@ids) order by r.started_at, r.id",
            new { ids },
            snapshot,
            ct)).ToLookup(run => run.JobId);
        var findings = (await connection.QueryAsync<NightFindingSelectRow>(
            """
            select f.id, f.job_id, f.text, f.path, f.category, f.verdict, f.verdict_reason, i.number as issue,
                coalesce(f.duplicate_of_issue, original_issue.number, original.duplicate_of_issue) as duplicate_of_issue
            from findings f
            left join issues i on i.id = f.issue_id
            left join findings original on original.id = f.duplicate_of_finding_id
            left join issues original_issue on original_issue.id = original.issue_id
            where f.job_id = any(@ids)
            order by f.created_at, f.id
            """,
            new { ids },
            snapshot,
            ct)).ToLookup(finding => finding.JobId);

        return [.. jobs.Select(job => ToNight(job, runs[job.Id], findings[job.Id]))];
    }

    public async Task<IReadOnlyList<TaskRow>> ListTasksAsync(int take, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var rows = await connection.QueryAsync<TaskSelectRow>(
            TaskSelect + " where t.id in (select id from tasks order by state_since desc, id desc limit @take)"
                + " order by t.state_since desc, t.id desc",
            new { take, approveSplit = DecisionNames.ApproveSplitAction },
            transaction: null,
            ct);
        return [.. rows.Select(ToTask)];
    }

    public async Task<TaskDetail?> FindTaskAsync(TaskKey task, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var snapshot = await BeginSnapshotAsync(connection, ct);
        var row = await connection.QuerySingleOrDefaultAsync<TaskSelectRow>(
            TaskSelect + " where t.id = @taskId",
            new { taskId = task, approveSplit = DecisionNames.ApproveSplitAction },
            snapshot,
            ct);
        if (row is null)
        {
            return null;
        }

        var spec = await connection.QuerySingleAsync<string>(
            """select spec from tasks where id = @taskId""", new { taskId = task }, snapshot, ct);
        var runs = await connection.QueryAsync<RunSelectRow>(
            RunSelect + " where r.task_id = @taskId order by r.started_at, r.id", new { taskId = task }, snapshot, ct);
        return new TaskDetail(ToTask(row), spec, [.. runs.Select(ToRun)]);
    }

    public async Task<RunRow?> FindRunAsync(RunId run, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var row = await connection.QuerySingleOrDefaultAsync<RunSelectRow>(
            RunSelect + " where r.id = @run", new { run = run.Value }, transaction: null, ct);
        return row is null ? null : ToRun(row);
    }

    public async Task<IReadOnlySet<RunId>> EndedAmongAsync(IReadOnlyCollection<RunId> runs, CancellationToken ct)
    {
        if (runs.Count == 0)
        {
            return new HashSet<RunId>();
        }

        await using var connection = await db.OpenAsync(ct);
        var ended = await connection.QueryAsync<string>(
            """select id from runs where id = any(@ids)""",
            new { ids = runs.Select(run => run.Value).ToArray() },
            transaction: null,
            ct);
        return ended.Select(RunEvidenceCodec.ReadRunId).ToHashSet();
    }

    private static ActiveTaskRow ToActiveTask(ActiveSelectRow row) => new(
        Key: new TaskKey(row.Id),
        Id: TaskSql.StoredSlug(row.Slug),
        Repository: TaskSql.Stored(key: row.Slug, column: "repo", parse: () => RepositoryId.Parse(row.Repo)),
        Title: row.Title,
        Issue: row.Issue is { } issue ? new IssueNumber(issue) : null,
        Kind: Word<TaskKind>(
            TaskKindNames.TryParse, table: TaskSql.TasksTable, key: row.Slug, column: "kind", value: row.Kind),
        State: TaskSql.StoredState(key: row.Slug, status: row.Status),
        Attempt: row.Attempt,
        StateSince: TaskSql.ToUtc(row.StateSince),
        HasLiveLease: row.HasLiveLease);

    private async Task<WaitingRead> ReadWaitingAsync(CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var snapshot = await BeginSnapshotAsync(connection, ct);
        var tasks = (await connection.QueryAsync<TaskSelectRow>(
            TaskSelect + " where t.status = any(@states) or (t.status = @delivered and t.merge_state = @open)"
                + " order by t.state_since, t.id",
            new
            {
                states = WaitingNames,
                delivered = TaskStateNames.Name(TaskState.Delivered),
                open = PullRequestStateNames.Name(PullRequestState.Open),
                approveSplit = DecisionNames.ApproveSplitAction,
            },
            snapshot,
            ct)).ToList();
        var ids = tasks.Select(task => task.Id).ToArray();
        var questions = await connection.QueryAsync<QuestionSelectRow>(
            """
            select distinct on (r.task_id) r.task_id, r.id, r.kind, r.result->>'question' as question,
                r.result->>'askedAt' as asked_at
            from runs r join tasks t on t.id = r.task_id and t.attempt = r.attempt
            where r.task_id = any(@ids) and r.result->>'question' is not null
            order by r.task_id, r.started_at desc, r.id desc
            """,
            new { ids },
            snapshot,
            ct);
        var merges = await connection.QueryAsync<MergeSelectRow>(
            """
            select d.task_id, d.category, d.proposal, d.proposed_at, d.proposal_run_id, (r.result->'verdict')::text as verdict
            from decisions d left join runs r on r.id = d.proposal_run_id
            where d.task_id = any(@ids) and d.action = @mergeAction and d.decision is null
            """,
            new { ids, mergeAction = DecisionNames.MergeAction },
            snapshot,
            ct);
        var splits = await connection.QueryAsync<SplitSelectRow>(
            """
            select task_id, proposal_run_id, payload::text as payload from decisions
            where task_id = any(@ids) and action = @approveSplit and decision is null
            """,
            new { ids, approveSplit = DecisionNames.ApproveSplitAction },
            snapshot,
            ct);
        var findings = await connection.QueryAsync<WaitingFindingSelectRow>(
            """
            select f.id, d.proposed_at, f.repo, f.text, f.path, f.evidence, f.category, f.verdict_reason, i.number as issue
            from decisions d
            join findings f on f.id = d.finding_id
            left join issues i on i.id = f.issue_id
            where d.action = @fileFinding and d.decision is null
            order by d.proposed_at, f.id
            """,
            new { fileFinding = DecisionNames.FileFindingAction },
            snapshot,
            ct);

        return new WaitingRead(
            Tasks: tasks,
            Questions: questions.ToDictionary(row => row.TaskId),
            Merges: merges.ToDictionary(row => row.TaskId),
            Splits: splits.ToDictionary(row => row.TaskId),
            Findings: [.. findings]);
    }

    private async Task<WaitingItem> ToWaitingTaskAsync(TaskSelectRow row, WaitingRead read, CancellationToken ct)
    {
        var task = ToTask(row);
        var since = TaskSql.ToUtc(row.StateSince);
        return task.State switch
        {
            TaskState.AwaitingAnswer => new WaitingItem.Question(
                since, task, read.Questions.TryGetValue(row.Id, out var question) ? ToQuestion(question) : null),
            TaskState.NeedsHuman => await ToFailureAsync(since, task, ct),
            TaskState.Delivered => new WaitingItem.Merge(
                since, task, read.Merges.TryGetValue(row.Id, out var merge) ? ToMergeDecision(merge) : null),
            TaskState.AwaitingDecision => read.Splits.TryGetValue(row.Id, out var split)
                ? new WaitingItem.Split(since, task, ToChildren(task, split))
                : new WaitingItem.HeldChange(since, task),
            _ => throw new InvalidOperationException($"A task in the state {task.State.Name} does not wait for the owner."),
        };
    }

    private static WaitingItem.Finding ToWaitingFinding(WaitingFindingSelectRow row)
    {
        var key = new FindingKey(row.Id);
        return new WaitingItem.Finding(
            Since: row.ProposedAt is { } proposed
                ? TaskSql.ToUtc(proposed)
                : throw new StoredDataException(
                    table: DecisionsTable, key: key.ToString(), reason: "its open filing has no proposed_at"),
            Key: key,
            Repository: Stored(
                table: FindingsTable, key: key.ToString(), column: "repo", parse: () => RepositoryId.Parse(row.Repo)),
            Text: row.Text,
            Path: row.Path,
            Evidence: row.Evidence,
            Category: row.Category,
            TriageReason: row.VerdictReason,
            Issue: row.Issue is { } issue ? new IssueNumber(issue) : null);
    }

    private static RunRow ToRun(RunSelectRow row) => new(
        Id: RunEvidenceCodec.ReadRunId(row.Id),
        Kind: Word<RunKind>(RunKindNames.TryParse, table: RunsTable, key: row.Id, column: "kind", value: row.Kind),
        Task: row.TaskId is { } task ? new TaskKey(task) : null,
        TaskId: row.Slug is { } slug ? TaskSql.StoredSlug(slug) : null,
        TaskTitle: row.Title,
        Issue: row.Issue is { } issue ? new IssueNumber(issue) : null,
        Repository: RepositoryOf(row),
        Attempt: row.Attempt,
        Job: row.JobId is { } job ? new JobKey(job) : null,
        Model: row.Model,
        StartedAt: TaskSql.ToUtc(row.StartedAt),
        Duration: TimeSpan.FromMilliseconds(row.DurationMs),
        Outcome: Word<RunOutcome>(
            RunOutcomeNames.TryParse, table: RunsTable, key: row.Id, column: "outcome", value: row.Outcome),
        Error: row.Error,
        CostUsd: row.TotalCostUsd,
        Turns: row.NumTurns,
        ToolCalls: row.ToolCalls,
        RecordPath: row.RecordPath,
        Verification: row.Verification is { } report ? RunEvidenceCodec.ReadVerification(run: row.Id, json: report) : null,
        VerifiedAt: StoredTime(run: row.Id, member: "verifiedAt", text: row.VerifiedAt),
        Verdict: row.Verdict is { } verdict ? RunEvidenceCodec.ReadVerdict(run: row.Id, json: verdict) : null,
        Question: row.Question,
        AskedAt: StoredTime(run: row.Id, member: "askedAt", text: row.AskedAt),
        HasSplit: row.HasSplit);

    private static NightRow ToNight(
        JobSelectRow row, IEnumerable<RunSelectRow> runs, IEnumerable<NightFindingSelectRow> findings)
    {
        var job = new JobKey(row.Id);
        RunRow[] rows = [.. runs.Select(ToRun)];
        return new NightRow(
            Job: job,
            Repository: JobRepository(job, row.Repo),
            Night: row.Night,
            WindowStart: TaskSql.ToUtc(row.WindowStart),
            WindowEnd: TaskSql.ToUtc(row.WindowEnd),
            Outcome: row.Outcome is { } outcome
                ? Word<JobOutcome>(
                    JobOutcomeNames.TryParse, table: JobsTable, key: job.ToString(), column: "outcome", value: outcome)
                : null,
            Progress: Word<JobProgress>(
                JobProgressNames.TryParse, table: JobsTable, key: job.ToString(), column: "progress", value: row.Progress),
            Reason: row.Reason,
            RunsStarted: row.RunsStarted,
            CostUsd: rows.Sum(run => run.CostUsd ?? 0),
            FinishedAt: row.FinishedAt is { } finished ? TaskSql.ToUtc(finished) : null,
            IsWindowOver: row.IsWindowOver,
            Runs: rows,
            Findings: [.. findings.Select(ToNightFinding)]);
    }

    private static TaskRow ToTask(TaskSelectRow row)
    {
        var link = TaskSql.StoredLink(key: row.Slug, number: row.PullRequestNumber, mergeState: row.MergeState);
        return new TaskRow(
            Key: new TaskKey(row.Id),
            Id: TaskSql.StoredSlug(row.Slug),
            Repository: TaskSql.Stored(key: row.Slug, column: "repo", parse: () => RepositoryId.Parse(row.Repo)),
            Title: row.Title,
            Issue: row.Issue is { } issue ? new IssueNumber(issue) : null,
            Kind: Word<TaskKind>(
                TaskKindNames.TryParse, table: TaskSql.TasksTable, key: row.Slug, column: "kind", value: row.Kind),
            State: TaskSql.StoredState(key: row.Slug, status: row.Status),
            StateReason: row.StatusReason,
            MergeState: link?.State,
            Attempt: row.Attempt,
            PullRequest: link?.Number,
            Runs: row.Runs,
            CostUsd: row.CostUsd,
            CreatedAt: TaskSql.ToUtc(row.CreatedAt),
            StateSince: TaskSql.ToUtc(row.StateSince),
            HasLiveLease: row.HasLiveLease,
            HasOpenSplit: row.HasOpenSplit,
            NewestRunKind: row.NewestRunKind is { } kind
                ? Word<RunKind>(
                    RunKindNames.TryParse, table: RunsTable, key: row.NewestRunId!, column: "kind", value: kind)
                : null,
            NewestRunFailedChecks: row.NewestRunPassed is { } passed
                && !Word<bool>(
                    bool.TryParse, table: RunsTable, key: row.NewestRunId!, column: "result.verification.passed",
                    value: passed),
            NewestRunApproval: row.NewestRunDecision is { } decision
                ? Word<ReviewApproval>(
                    ReviewApprovalNames.TryParse, table: RunsTable, key: row.NewestRunId!,
                    column: "result.verdict.decision", value: decision)
                : null);
    }

    private static AskedQuestion ToQuestion(QuestionSelectRow row) => new(
        AskedBy: Word<RunKind>(RunKindNames.TryParse, table: RunsTable, key: row.Id, column: "kind", value: row.Kind),
        Text: row.Question,
        AskedAt: StoredTime(run: row.Id, member: "askedAt", text: row.AskedAt)
            ?? throw new StoredDataException(table: RunsTable, key: row.Id, reason: "its question has no askedAt"));

    private async Task<WaitingItem> ToFailureAsync(DateTimeOffset since, TaskRow task, CancellationToken ct)
    {
        var attempt = await evidence.ReadAttemptAsync(task.Key, task.Attempt, ct);
        return new WaitingItem.Failure(
            since, task, attempt.Verification?.Failures ?? [], attempt.Verdict?.Reasons ?? []);
    }

    private static OpenMergeDecision ToMergeDecision(MergeSelectRow row) => new(
        Category: row.Category,
        Proposal: row.Proposal is { } proposal
            ? Word<MergeRecommendation>(
                MergeRecommendationNames.TryParse, table: DecisionsTable, key: TaskSql.KeyOf(row.TaskId), column: "proposal",
                value: proposal)
            : null,
        ProposedAt: row.ProposedAt is { } proposed ? TaskSql.ToUtc(proposed) : null,
        ReviewReasons: row is { ProposalRunId: { } run, Verdict: { } verdict }
            ? RunEvidenceCodec.ReadVerdict(run: run, json: verdict).Reasons
            : []);

    /// <summary>A broken payload is named by the plan run, because the payload is the split that run recorded.</summary>
    private static IReadOnlyList<SplitChild> ToChildren(TaskRow task, SplitSelectRow row)
    {
        var run = row.ProposalRunId ?? throw new StoredDataException(
            table: DecisionsTable, key: task.Id.Value, reason: "its open split names no plan run");
        return RunEvidenceCodec.ReadSplit(
            run: run,
            json: row.Payload ?? throw new StoredDataException(
                table: DecisionsTable, key: task.Id.Value, reason: "its open split has no payload")).Children;
    }

    /// <summary>
    /// The repository of a task keeps the letter case it was enqueued with.
    /// The repository of a job is stored in lowercase.
    /// </summary>
    private static RepositoryId? RepositoryOf(RunSelectRow row) => row switch
    {
        { Slug: { } slug, Repo: { } repository } =>
            TaskSql.Stored(key: slug, column: "repo", parse: () => RepositoryId.Parse(repository)),
        { JobId: { } job, Repo: { } repository } => JobRepository(new JobKey(job), repository),
        _ => null,
    };

    private static RepositoryId JobRepository(JobKey job, string repository) =>
        Stored(table: JobsTable, key: job.ToString(), column: "repo", parse: () => RepositoryId.Parse(repository));

    private static NightFinding ToNightFinding(NightFindingSelectRow row)
    {
        var key = new FindingKey(row.Id);
        return new NightFinding(
            Key: key,
            Text: row.Text,
            Path: row.Path,
            Category: row.Category,
            Verdict: row.Verdict is { } verdict
                ? Word<FindingVerdict>(
                    FindingVerdictNames.TryParse, table: FindingsTable, key: key.ToString(), column: "verdict", value: verdict)
                : null,
            VerdictReason: row.VerdictReason,
            Issue: row.Issue is { } issue ? new IssueNumber(issue) : null,
            DuplicateOfIssue: row.DuplicateOfIssue is { } original ? new IssueNumber(original) : null);
    }

    /// <summary>
    /// One snapshot serves all statements of a read, so no change between two of them shows.
    /// Disposing it ends the read.
    /// </summary>
    private static ValueTask<NpgsqlTransaction> BeginSnapshotAsync(NpgsqlConnection connection, CancellationToken ct) =>
        connection.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);

    private static T Word<T>(WordLookup<T> lookup, string table, string key, string column, string value) =>
        lookup(value, out var word) ? word : throw TaskSql.Unknown(table: table, key: key, column: column, value: value);

    private static T Stored<T>(string table, string key, string column, Func<T> parse)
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
    private static DateTimeOffset? StoredTime(string run, string member, string? text) =>
        text is null ? null
        : DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var time)
            ? time.ToUniversalTime()
        : throw TaskSql.Unknown(table: RunsTable, key: run, column: $"result.{member}", value: text);

    private delegate bool WordLookup<T>(string word, out T value);

    private sealed record WaitingRead(
        IReadOnlyList<TaskSelectRow> Tasks,
        Dictionary<long, QuestionSelectRow> Questions,
        Dictionary<long, MergeSelectRow> Merges,
        Dictionary<long, SplitSelectRow> Splits,
        IReadOnlyList<WaitingFindingSelectRow> Findings);

    private sealed class ActiveSelectRow
    {
        public long Id { get; set; }

        public string Slug { get; set; } = "";

        public string Repo { get; set; } = "";

        public string Title { get; set; } = "";

        public int? Issue { get; set; }

        public string Kind { get; set; } = "";

        public string Status { get; set; } = "";

        public int Attempt { get; set; }

        public DateTime StateSince { get; set; }

        public bool HasLiveLease { get; set; }
    }

    private sealed class TaskSelectRow
    {
        public long Id { get; set; }

        public string Slug { get; set; } = "";

        public string Repo { get; set; } = "";

        public string Title { get; set; } = "";

        public int? Issue { get; set; }

        public string Kind { get; set; } = "";

        public string Status { get; set; } = "";

        public string? StatusReason { get; set; }

        public string? MergeState { get; set; }

        public int Attempt { get; set; }

        public int? PullRequestNumber { get; set; }

        public DateTime StateSince { get; set; }

        public DateTime CreatedAt { get; set; }

        public bool HasLiveLease { get; set; }

        public bool HasOpenSplit { get; set; }

        public int Runs { get; set; }

        public decimal CostUsd { get; set; }

        public string? NewestRunId { get; set; }

        public string? NewestRunKind { get; set; }

        public string? NewestRunPassed { get; set; }

        public string? NewestRunDecision { get; set; }
    }

    private sealed class RunSelectRow
    {
        public string Id { get; set; } = "";

        public string Kind { get; set; } = "";

        public long? TaskId { get; set; }

        public long? JobId { get; set; }

        public int? Attempt { get; set; }

        public string Model { get; set; } = "";

        public DateTime StartedAt { get; set; }

        public long DurationMs { get; set; }

        public string Outcome { get; set; } = "";

        public string? Error { get; set; }

        public decimal? TotalCostUsd { get; set; }

        public int? NumTurns { get; set; }

        public int ToolCalls { get; set; }

        public string RecordPath { get; set; } = "";

        public string? Slug { get; set; }

        public string? Title { get; set; }

        public int? Issue { get; set; }

        public string? Repo { get; set; }

        public string? Verification { get; set; }

        public string? VerifiedAt { get; set; }

        public string? Verdict { get; set; }

        public string? Question { get; set; }

        public string? AskedAt { get; set; }

        public bool HasSplit { get; set; }
    }

    private sealed class QuestionSelectRow
    {
        public long TaskId { get; set; }

        public string Id { get; set; } = "";

        public string Kind { get; set; } = "";

        public string Question { get; set; } = "";

        public string? AskedAt { get; set; }
    }

    private sealed class MergeSelectRow
    {
        public long TaskId { get; set; }

        public string Category { get; set; } = "";

        public string? Proposal { get; set; }

        public DateTime? ProposedAt { get; set; }

        public string? ProposalRunId { get; set; }

        public string? Verdict { get; set; }
    }

    private sealed class SplitSelectRow
    {
        public long TaskId { get; set; }

        public string? ProposalRunId { get; set; }

        public string? Payload { get; set; }
    }

    private sealed class WaitingFindingSelectRow
    {
        public long Id { get; set; }

        public DateTime? ProposedAt { get; set; }

        public string Repo { get; set; } = "";

        public string Text { get; set; } = "";

        public string? Path { get; set; }

        public string? Evidence { get; set; }

        public string? Category { get; set; }

        public string? VerdictReason { get; set; }

        public int? Issue { get; set; }
    }

    private sealed class JobSelectRow
    {
        public long Id { get; set; }

        public string Repo { get; set; } = "";

        public DateOnly Night { get; set; }

        public DateTime WindowStart { get; set; }

        public DateTime WindowEnd { get; set; }

        public string? Outcome { get; set; }

        public string Progress { get; set; } = "";

        public string? Reason { get; set; }

        public int RunsStarted { get; set; }

        public DateTime? FinishedAt { get; set; }

        public bool IsWindowOver { get; set; }
    }

    private sealed class NightFindingSelectRow
    {
        public long Id { get; set; }

        public long JobId { get; set; }

        public string Text { get; set; } = "";

        public string? Path { get; set; }

        public string? Category { get; set; }

        public string? Verdict { get; set; }

        public string? VerdictReason { get; set; }

        public int? Issue { get; set; }

        public int? DuplicateOfIssue { get; set; }
    }
}
