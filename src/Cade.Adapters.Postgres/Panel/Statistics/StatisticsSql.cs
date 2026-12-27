using System.Globalization;
using Cade.Adapters.Postgres.Connection;
using Cade.Adapters.Postgres.Delivery;
using Cade.Adapters.Postgres.Outbox;
using Cade.Adapters.Postgres.Queue;
using Cade.Application.Intake.Commands;
using Cade.Application.Outbox;
using Cade.Application.Panel.Statistics;
using Cade.Application.Panel.Timelines;
using Cade.Domain.Errors;
using Cade.Domain.Repositories.PullRequests;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;
using Cade.Domain.Tasks.Lifecycle;
using Npgsql;
using static Cade.Adapters.Postgres.Panel.StoredValues;

namespace Cade.Adapters.Postgres.Panel.Statistics;

internal static class StatisticsSql
{
    internal static Task<IEnumerable<RunFactSelectRow>> RunsAsync(
        NpgsqlConnection connection, NpgsqlTransaction snapshot, DateTimeOffset since, CancellationToken ct) =>
        connection.QueryAsync<RunFactSelectRow>(
            """
            select r.id, r.kind, r.started_at, r.duration_ms, r.outcome, r.total_cost_usd,
                (r.result->'verification'->>'passed')::boolean as checks_passed, r.result->>'verifiedAt' as verified_at
            from runs r
            where r.started_at >= @since
            """,
            new { since = since.ToUniversalTime() },
            snapshot,
            ct);

    internal static Task<IEnumerable<OpenedPullRequestSelectRow>> OpenedAsync(
        NpgsqlConnection connection, NpgsqlTransaction snapshot, DateTimeOffset since, CancellationToken ct) =>
        connection.QueryAsync<OpenedPullRequestSelectRow>(
            """
            select o.task_id, (o.result->'pullRequest'->>'number')::int as number, min(o.updated_at) as opened_at, t.created_at
            from outbox_actions o join tasks t on t.id = o.task_id
            where o.type = @openPullRequest and o.status = @done and o.result->'pullRequest'->>'number' is not null
            group by o.task_id, t.created_at, o.result->'pullRequest'->>'number'
            having min(o.updated_at) >= @since
            """,
            new
            {
                openPullRequest = OutboxActionTypeNames.Name(OutboxActionType.OpenPullRequest),
                done = OutboxStatusNames.Done,
                since = since.ToUniversalTime(),
            },
            snapshot,
            ct);

    internal static Task<IEnumerable<OwnerWaitSelectRow>> AnswersAsync(
        NpgsqlConnection connection, NpgsqlTransaction snapshot, DateTimeOffset since, CancellationToken ct) =>
        connection.QueryAsync<OwnerWaitSelectRow>(
            """
            select c.comment_id, asked.run_id, asked.asked_at, c.commented_at
            from owner_commands c
            cross join lateral (
                select r.id as run_id, r.result->>'askedAt' as asked_at
                from runs r
                where r.task_id = c.task_id and r.attempt = c.attempt and r.result->>'question' is not null
                order by r.started_at desc, r.id desc
                limit 1) asked
            where c.command = @answer and c.commented_at >= @since
            """,
            new { answer = OwnerCommandKindNames.Name(OwnerCommandKind.Answer), since = since.ToUniversalTime() },
            snapshot,
            ct);

    internal static Task<IEnumerable<DecisionWaitSelectRow>> DecisionsAsync(
        NpgsqlConnection connection, NpgsqlTransaction snapshot, DateTimeOffset since, CancellationToken ct) =>
        connection.QueryAsync<DecisionWaitSelectRow>(
            """
            select d.id, d.proposed_at, d.decided_at
            from decisions d
            where d.action = any(@actions) and d.proposed_at is not null and d.decided_at >= @since
            """,
            new
            {
                actions = new[] { DecisionNames.MergeAction, DecisionNames.ApproveSplitAction },
                since = since.ToUniversalTime(),
            },
            snapshot,
            ct);

    internal static Task<IEnumerable<DecidedPullRequestSelectRow>> DecidedAsync(
        NpgsqlConnection connection, NpgsqlTransaction snapshot, CancellationToken ct) =>
        connection.QueryAsync<DecidedPullRequestSelectRow>(
            """
            select d.id, opened.number, d.decision, d.decided_at
            from decisions d
            cross join lateral (
                select (o.result->'pullRequest'->>'number')::int as number
                from outbox_actions o
                where o.task_id = d.task_id and o.type = @openPullRequest and o.status = @done
                    and o.result->'pullRequest'->>'number' is not null and o.updated_at <= d.decided_at
                order by o.updated_at desc, o.id desc
                limit 1) opened
            where d.action = @merge and d.decision is not null
            order by d.decided_at desc, d.id desc
            limit 20
            """,
            new
            {
                openPullRequest = OutboxActionTypeNames.Name(OutboxActionType.OpenPullRequest),
                done = OutboxStatusNames.Done,
                merge = DecisionNames.MergeAction,
            },
            snapshot,
            ct);

    internal static Task<IEnumerable<StageFactSelectRow>> StagesAsync(
        NpgsqlConnection connection, NpgsqlTransaction snapshot, DateTimeOffset since, CancellationToken ct) =>
        connection.QueryAsync<StageFactSelectRow>(
            """
            select s.trace_id, s.span_id, s.name, s.started_at, s.duration_ms
            from spans s
            where s.started_at >= @since and s.attributes->>'cade.task.state' is not null
            """,
            new { since = since.ToUniversalTime() },
            snapshot,
            ct);

    internal static RunFact ToRun(RunFactSelectRow row) => new(
        Kind: Word<RunKind>(RunKindNames.TryParse, table: RunsTable, key: row.Id, column: "kind", value: row.Kind),
        StartedAt: TaskSql.ToUtc(row.StartedAt),
        Duration: TimeSpan.FromMilliseconds(row.DurationMs),
        Outcome: Word<RunOutcome>(
            RunOutcomeNames.TryParse, table: RunsTable, key: row.Id, column: "outcome", value: row.Outcome),
        CostUsd: row.TotalCostUsd,
        Check: CheckOf(row));

    internal static OpenedPullRequest ToOpened(OpenedPullRequestSelectRow row)
    {
        var task = new TaskKey(row.TaskId);
        var number = new PullRequestNumber(row.Number);
        return new OpenedPullRequest(
            Task: task, Number: number, OpenedAt: TaskSql.ToUtc(row.OpenedAt), TaskCreatedAt: TaskSql.ToUtc(row.CreatedAt));
    }

    internal static OwnerWait? ToAnswer(OwnerWaitSelectRow row)
    {
        var askedAt = StoredTime(run: row.RunId, member: "askedAt", text: row.AskedAt);
        var commentedAt = TaskSql.ToUtc(row.CommentedAt);
        return askedAt is { } asked && asked <= commentedAt ? new OwnerWait(From: asked, Until: commentedAt) : null;
    }

    internal static OwnerWait ToDecisionWait(DecisionWaitSelectRow row) =>
        new(From: TaskSql.ToUtc(row.ProposedAt), Until: TaskSql.ToUtc(row.DecidedAt));

    internal static DecidedPullRequest ToDecided(DecidedPullRequestSelectRow row)
    {
        var decision = Word<MergeDecision>(
            MergeDecisionNames.TryParse, table: DecisionsTable, key: row.Id.ToString(CultureInfo.InvariantCulture),
            column: "decision", value: row.Decision);
        return new DecidedPullRequest(new PullRequestNumber(row.Number), decision, TaskSql.ToUtc(row.DecidedAt));
    }

    internal static StageFact? ToStage(StageFactSelectRow row)
    {
        if (!SpanKinds.TryOf(row.Name, out var kind, out var word) || kind != SpanKind.Stage)
        {
            return null;
        }

        return TaskStateNames.TryParse(word, out var state)
            ? new StageFact(state, TaskSql.ToUtc(row.StartedAt), TimeSpan.FromMilliseconds(row.DurationMs))
            : null;
    }

    private static CheckFact? CheckOf(RunFactSelectRow row)
    {
        if (row.ChecksPassed is not { } passed)
        {
            return null;
        }

        var verifiedAt = StoredTime(run: row.Id, member: "verifiedAt", text: row.VerifiedAt)
            ?? throw new StoredDataException(table: RunsTable, key: row.Id, reason: "its verification has no verifiedAt");
        return new CheckFact(passed, verifiedAt);
    }
}
