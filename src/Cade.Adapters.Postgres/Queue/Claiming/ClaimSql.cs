using Cade.Adapters.Postgres.Connection;
using Cade.Adapters.Postgres.Delivery;
using Cade.Application.Intake.Commands;
using Cade.Application.Queue;
using Cade.Application.Queue.Leases;
using Cade.Domain.Errors;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.PullRequests;
using Cade.Domain.Tasks;
using Cade.Domain.Tasks.Lifecycle;
using Npgsql;

namespace Cade.Adapters.Postgres.Queue.Claiming;

internal static class ClaimSql
{
    internal static Task<ClaimRow?> TakeNextAsync(
        NpgsqlConnection connection, string holder, TimeSpan duration, CancellationToken ct) =>
        connection.QuerySingleOrDefaultAsync<ClaimRow>(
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
                   and (tasks.retried_at is null or date_trunc('second', d.decided_at) > tasks.retried_at)) as split_rejections
            """,
            new
            {
                owner = holder,
                duration,
                merged = PullRequestStateNames.Name(PullRequestState.Merged),
                running = TaskStateNames.Name(TaskState.Running),
                queued = PostgresTaskQueue.QueuedName,
                fix = OwnerCommandKindNames.Name(OwnerCommandKind.Fix),
                retry = OwnerCommandKindNames.Name(OwnerCommandKind.Retry),
                approveSplit = DecisionNames.ApproveSplitAction,
                rejected = DecisionNames.Rejected,
            },
            transaction: null,
            ct);

    internal static Claim ToClaim(ClaimRow row, string holder)
    {
        var id = TaskSql.StoredSlug(row.Slug);
        var spec = TaskSql.Stored(
            key: row.Slug, column: "spec", parse: () => TaskSpec.Parse(id, row.Spec, "the spec"));
        var (source, request) = RequestOf(row);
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
}
