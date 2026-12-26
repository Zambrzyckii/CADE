using Cade.Adapters.Postgres.Intake;
using Cade.Adapters.Postgres.Queue;
using Cade.Application.Intake.Commands;
using Cade.Application.Queue;
using Cade.Application.Queue.Leases;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;
using Cade.Domain.Tasks.Lifecycle;
using Dapper;

namespace Cade.Tests.Adapters.Postgres.Intake;

[Trait("Category", "Postgres")]
public sealed class PostgresIssueLedgerTests : IAsyncLifetime
{
    private static readonly RepositoryId Repository = RepositoryId.Parse("test/sample");
    private static readonly TimeSpan LeaseDuration = TimeSpan.FromSeconds(60);

    private PostgresTestDatabase _database = null!;
    private PostgresTaskQueue _queue = null!;
    private PostgresIssueLedger _issues = null!;

    public async ValueTask InitializeAsync()
    {
        _database = await PostgresTestDatabase.CreateAsync();
        _queue = new PostgresTaskQueue(_database.DataSource);
        _issues = new PostgresIssueLedger(_database.DataSource);
    }

    public async ValueTask DisposeAsync()
    {
        if (_database is not null)
        {
            await _database.DisposeAsync();
        }
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static TaskSpec SpecOf(string slug, TaskKind kind, string? parent, string[] dependsOn)
    {
        var markdown = string.Join(
            "\n",
            "# Add a sample thing",
            "",
            "## Goal",
            "Do the thing.",
            "",
            "## Acceptance criteria",
            "- It is done.",
            "",
            "## Kind",
            kind.ToString().ToLowerInvariant(),
            parent is null ? "" : $"\n## Parent\n{parent}",
            dependsOn.Length == 0 ? "" : "\n## Depends on\n" + string.Join("\n", dependsOn.Select(d => $"- {d}")),
            "");
        return TaskSpec.Parse(TaskId.Parse(slug), markdown, slug);
    }

    private Task<EnqueueResult> Add(
        string slug, TaskKind kind = TaskKind.Chore, int priority = 0, string[]? dependsOn = null, string? parent = null) =>
        _queue.EnqueueAsync(
            new NewTask(
                Source: TaskSource.File,
                ExternalId: slug,
                Spec: SpecOf(slug, kind, parent, dependsOn ?? []),
                Repository: Repository,
                BaseBranch: BranchName.Parse("main"),
                Priority: priority),
            Ct);

    private async Task<Claim> ClaimAsync(string holder = "w1") =>
        await _queue.ClaimAsync(holder, LeaseDuration, Ct) ?? throw new InvalidOperationException("Nothing was claimed.");

    private async Task<T?> Scalar<T>(string sql, object? parameters = null)
    {
        await using var connection = await _database.DataSource.OpenConnectionAsync(Ct);
        return await connection.ExecuteScalarAsync<T>(sql, parameters);
    }

    private async Task Execute(string sql, object? parameters = null)
    {
        await using var connection = await _database.DataSource.OpenConnectionAsync(Ct);
        await connection.ExecuteAsync(sql, parameters);
    }

    private static OwnerCommand AnswerTo(TaskKey task) => new(
        TaskKey: task,
        Attempt: 1,
        CommentId: new CommentId(100),
        Kind: OwnerCommandKind.Answer,
        Text: "Use the second option.",
        CommentedAt: new DateTimeOffset(2026, 12, 14, 9, 0, 0, TimeSpan.Zero));

    [Fact]
    public async Task Close_applied()
    {
        var added = await Add("sample");
        await Execute("update tasks set status = 'needs_human'");

        var result = await _issues.CloseAsync(added.Key, Ct);

        Assert.Equal(new TransitionResult.Applied(From: TaskState.NeedsHuman, To: TaskState.Closed), result);
        Assert.Equal("closed", await Scalar<string>("select status from tasks"));
    }

    [Fact]
    public async Task Close_already_there()
    {
        var added = await Add("sample");
        await Execute("update tasks set status = 'closed'");

        Assert.Equal(new TransitionResult.AlreadyThere(TaskState.Closed), await _issues.CloseAsync(added.Key, Ct));
    }

    [Fact]
    public async Task Close_not_applicable()
    {
        var added = await Add("sample");
        await ClaimAsync();

        Assert.Equal(new TransitionResult.NotApplicable(TaskState.Running), await _issues.CloseAsync(added.Key, Ct));
        Assert.Equal("running", await Scalar<string>("select status from tasks"));
    }

    [Fact]
    public async Task Close_missing()
    {
        var added = await Add("sample");

        Assert.Equal(new TransitionResult.Missing(), await _issues.CloseAsync(new TaskKey(added.Key.Value + 1), Ct));
    }

    [Fact]
    public async Task Command_applied()
    {
        var added = await Add("sample");
        await Execute("update tasks set status = 'awaiting_answer', attempt = 1");

        var result = await _issues.ApplyCommandAsync(AnswerTo(added.Key), "\nAnswer\n", [], Ct);

        Assert.Equal(new TransitionResult.Applied(From: TaskState.AwaitingAnswer, To: TaskState.Queued), result);
        Assert.Equal("queued", await Scalar<string>("select status from tasks"));
    }

    [Fact]
    public async Task Command_already_there()
    {
        var added = await Add("sample");
        await Execute("update tasks set status = 'awaiting_answer', attempt = 1");
        await _issues.ApplyCommandAsync(AnswerTo(added.Key), "\nAnswer\n", [], Ct);

        var result = await _issues.ApplyCommandAsync(AnswerTo(added.Key), "\nAnswer\n", [], Ct);

        Assert.Equal(new TransitionResult.AlreadyThere(TaskState.Queued), result);
        Assert.Equal(1, await Scalar<int>("select count(*) from owner_commands"));
    }

    [Fact]
    public async Task Command_not_applicable()
    {
        var added = await Add("sample");
        await Execute("update tasks set status = 'needs_human', attempt = 1");

        var result = await _issues.ApplyCommandAsync(AnswerTo(added.Key), "\nAnswer\n", [], Ct);

        Assert.Equal(new TransitionResult.NotApplicable(TaskState.NeedsHuman), result);
        Assert.Equal(0, await Scalar<int>("select count(*) from owner_commands"));
        Assert.Equal("needs_human", await Scalar<string>("select status from tasks"));
    }
}
