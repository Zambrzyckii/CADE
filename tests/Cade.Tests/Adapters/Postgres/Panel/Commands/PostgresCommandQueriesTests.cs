using Cade.Adapters.Postgres.Outbox;
using Cade.Adapters.Postgres.Outbox.Payloads;
using Cade.Adapters.Postgres.Outbox.Results;
using Cade.Adapters.Postgres.Panel.Commands;
using Cade.Application.Intake.Commands;
using Cade.Application.Outbox;
using Cade.Application.Outbox.Commands;
using Cade.Application.Outbox.Comments;
using Cade.Application.Outbox.Issues;
using Cade.Application.Panel.Commands;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;
using Dapper;

namespace Cade.Tests.Adapters.Postgres.Panel.Commands;

[Trait("Category", "Postgres")]
public sealed class PostgresCommandQueriesTests : IAsyncLifetime
{
    private static readonly RepositoryId Repository = RepositoryId.Parse("test/sample");
    private static readonly DateTimeOffset Noon =
        new(year: 2026, month: 12, day: 27, hour: 12, minute: 0, second: 0, offset: TimeSpan.Zero);

    private PostgresTestDatabase _database = null!;
    private PostgresCommandQueries _queries = null!;

    public async ValueTask InitializeAsync()
    {
        _database = await PostgresTestDatabase.CreateAsync();
        _queries = new PostgresCommandQueries(_database.DataSource);
    }

    public async ValueTask DisposeAsync()
    {
        if (_database is not null)
        {
            await _database.DisposeAsync();
        }
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_sent_command_is_the_newest_of_the_attempt_and_the_waiting_period()
    {
        var task = await TaskAsync("asked", attempt: 2);
        await CommandAsync(task, seq: 1, attempt: 2, number: 1, minutesAgo: 5);
        await CommandAsync(task: task, seq: 2, attempt: 2, number: 2, minutesAgo: 4, kind: OwnerCommandKind.Retry);
        await CommandAsync(task, seq: 3, attempt: 1, number: 3, minutesAgo: 3);
        await CommandAsync(task, seq: 4, attempt: 2, number: 4, minutesAgo: 20);

        var sent = Assert.Single(await SentAsync(task));

        var waiting = Assert.IsType<SentCommand.Waiting>(sent.Value);
        Assert.Equal((OwnerCommandKind.Retry, new IssueNumber(2)), (waiting.Kind, waiting.Number));
    }

    [Fact]
    public async Task A_task_without_a_command_is_not_in_the_answer()
    {
        var asked = await TaskAsync("asked");
        var silent = await TaskAsync("silent");
        await CommandAsync(asked, seq: 1);
        var comment = new PostCommentPayload(Repository, IssueTarget.Issue(1), "What now?");
        await ActionAsync(silent, seq: 1, OutboxActionType.PostComment, comment);

        var sent = await SentAsync(asked, silent);

        Assert.Equal(asked, Assert.Single(sent).Key);
    }

    [Theory]
    [InlineData(OutboxStatusNames.Failed, "the repository is gone")]
    [InlineData(OutboxStatusNames.Skipped, null)]
    public async Task A_failed_or_skipped_command_is_not_sent(string status, string? error)
    {
        var task = await TaskAsync("asked");
        await CommandAsync(task, seq: 1, status: status, error: error);

        var sent = Assert.Single(await SentAsync(task));

        Assert.Equal(error, Assert.IsType<SentCommand.NotSent>(sent.Value).Error);
    }

    [Fact]
    public async Task A_posted_command_carries_the_id_of_its_comment()
    {
        var task = await TaskAsync("asked");
        var result = OutboxResultCodec.ResultJson(pullRequest: null, commentId: 42, issue: null);
        await CommandAsync(task, seq: 1, status: OutboxStatusNames.Done, result: result);

        var sent = Assert.Single(await SentAsync(task));

        Assert.Equal(42, Assert.IsType<SentCommand.Posted>(sent.Value).Comment);
    }

    [Fact]
    public async Task Notes_are_what_cade_posted_and_what_the_owner_sent_in_order()
    {
        var task = await TaskAsync("asked");
        var issue = await IssueAsync(task);
        await CommentAsync(task, issue: null, seq: 1, "Which port?", minute: 1);
        await OwnerCommandAsync(task, "Port 80.", commentedAt: Noon, appliedAt: Noon.AddMinutes(2));
        await CommentAsync(task: null, issue, seq: 1, "Port 80 it is.", minute: 3);
        await CommentAsync(
            task: task, issue: null, seq: 2, body: "Not sent yet.", minute: 4, status: OutboxStatusNames.Pending);

        var notes = await _queries.ListNotesAsync(task, Ct);

        TaskNote[] expected =
        [
            new TaskNote.FromCade(Noon.AddMinutes(1), "Which port?"),
            new TaskNote.FromOwner(Noon, OwnerCommandKind.Answer, "Port 80."),
            new TaskNote.FromCade(Noon.AddMinutes(3), "Port 80 it is."),
        ];
        Assert.Equal(expected, notes);
    }

    private Task<IReadOnlyDictionary<TaskKey, SentCommand>> SentAsync(params TaskKey[] tasks) =>
        _queries.LastSentAsync(tasks, Ct);

    private async Task<TaskKey> TaskAsync(string slug, int attempt = 1) => new(await Scalar<long>(
        """
        insert into tasks (source, external_id, slug, kind, repo, base_branch, title, spec, status, attempt, state_since)
        values ('file', @slug, @slug, 'chore', 'test/sample', 'main', @slug, 'spec', 'awaiting_answer', @attempt,
            now() - interval '10 minutes')
        returning id
        """,
        new { slug, attempt }));

    private Task CommandAsync(
        TaskKey task, int seq, int attempt = 1, int number = 1, int minutesAgo = 0,
        OwnerCommandKind kind = OwnerCommandKind.Answer, string status = OutboxStatusNames.Pending, string? error = null,
        string? result = null)
    {
        var payload = new PostCommandPayload(Repository, new IssueNumber(number), kind, "text");
        return ActionAsync(
            task: task, seq: seq, type: OutboxActionType.PostCommand, payload: payload, attempt: attempt, minutesAgo: minutesAgo,
            status: status, error: error, result: result);
    }

    private Task ActionAsync(
        TaskKey task, int seq, OutboxActionType type, object payload, int attempt = 1, int minutesAgo = 0,
        string status = OutboxStatusNames.Pending, string? error = null, string? result = null) => Execute(
        """
        insert into outbox_actions (task_id, attempt, seq, type, idempotency_key, payload, status, last_error, result,
            created_at)
        values (@task, @attempt, @seq, @type, @key, @payload::jsonb, @status, @error, @result::jsonb,
            now() - make_interval(mins => @minutesAgo))
        """,
        new
        {
            task = task.Value,
            attempt,
            seq,
            type = OutboxActionTypeNames.Name(type),
            key = $"{task}/{seq}",
            payload = OutboxPayloadCodec.Serialize(payload),
            status,
            error,
            result,
            minutesAgo,
        });

    private Task<long> IssueAsync(TaskKey task) => Scalar<long>(
        "insert into issues (repo, number, task_id) values ('test/sample', 1, @task) returning id", new { task = task.Value });

    private Task CommentAsync(
        TaskKey? task, long? issue, int seq, string body, int minute, string status = OutboxStatusNames.Done) => Execute(
        """
        insert into outbox_actions (task_id, attempt, issue_id, seq, type, idempotency_key, payload, status, updated_at)
        values (@task, @attempt, @issue, @seq, @type, @key, @payload::jsonb, @status, @updatedAt)
        """,
        new
        {
            task = task?.Value,
            attempt = task is null ? (int?)null : 1,
            issue,
            seq,
            type = OutboxActionTypeNames.Name(OutboxActionType.PostComment),
            key = $"comment/{minute}",
            payload = OutboxPayloadCodec.Serialize(new PostCommentPayload(Repository, IssueTarget.Issue(1), body)),
            status,
            updatedAt = Noon.AddMinutes(minute),
        });

    private Task OwnerCommandAsync(
        TaskKey task, string argument, DateTimeOffset commentedAt, DateTimeOffset appliedAt) => Execute(
        """
        insert into owner_commands (comment_id, task_id, attempt, command, argument, commented_at, applied_at)
        values (7, @task, 1, @command, @argument, @commentedAt, @appliedAt)
        """,
        new
        {
            task = task.Value,
            command = OwnerCommandKindNames.Name(OwnerCommandKind.Answer),
            argument,
            commentedAt,
            appliedAt,
        });

    private async Task<T> Scalar<T>(string sql, object? parameters = null)
    {
        await using var connection = await _database.DataSource.OpenConnectionAsync(Ct);
        return await connection.QuerySingleAsync<T>(sql, parameters);
    }

    private async Task Execute(string sql, object? parameters = null)
    {
        await using var connection = await _database.DataSource.OpenConnectionAsync(Ct);
        await connection.ExecuteAsync(sql, parameters);
    }
}
