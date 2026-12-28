using Cade.Adapters.Postgres.Connection;
using Cade.Adapters.Postgres.Delivery;
using Cade.Adapters.Postgres.Panel.Tasks;
using Cade.Domain.Repositories.PullRequests;
using Cade.Domain.Tasks.Lifecycle;
using Npgsql;

namespace Cade.Adapters.Postgres.Panel.Waiting;

internal static class WaitingSql
{
    private static readonly string[] WaitingNames =
    [
        TaskStateNames.Name(TaskState.AwaitingAnswer),
        TaskStateNames.Name(TaskState.AwaitingDecision),
        TaskStateNames.Name(TaskState.NeedsHuman),
    ];

    internal static async Task<WaitingRead> ReadAsync(
        NpgsqlConnection connection, NpgsqlTransaction snapshot, CancellationToken ct)
    {
        var tasks = (await connection.QueryAsync<TaskSelectRow>(
            TaskRowSql.TaskSelect + " where t.status = any(@states) or (t.status = @delivered and t.merge_state = @open)"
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
        var merges = await MergesAsync(connection, snapshot, ids, ct);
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

    internal static Task<IEnumerable<MergeSelectRow>> MergesAsync(
        NpgsqlConnection connection, NpgsqlTransaction? transaction, long[] tasks, CancellationToken ct) =>
        connection.QueryAsync<MergeSelectRow>(
            """
            select d.task_id, d.category, d.proposal, d.proposed_at, d.proposal_run_id, (r.result->'verdict')::text as verdict,
                d.reviewed_sha
            from decisions d left join runs r on r.id = d.proposal_run_id
            where d.task_id = any(@tasks) and d.action = @mergeAction and d.decision is null
            """,
            new { tasks, mergeAction = DecisionNames.MergeAction },
            transaction,
            ct);
}
