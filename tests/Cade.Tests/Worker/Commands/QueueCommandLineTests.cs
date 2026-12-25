using Cade.Application.Ports.Runs;
using Cade.Application.Sandbox;
using Cade.Application.Sandbox.Environments;
using Cade.Application.Sandbox.Session;
using Cade.Domain.Errors;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Cade.Tests.Worker.Commands;

[Trait("Category", "Postgres")]
public sealed class QueueCommandLineTests : IAsyncLifetime
{
    private const string TaskSlug = "update-readme-file";

    private readonly CommandLineFixture _fixture = new();
    private PostgresTestDatabase _database = null!;

    public async ValueTask InitializeAsync()
    {
        _database = await PostgresTestDatabase.CreateAsync();
        _fixture.UseDatabase(_database);
    }

    public async ValueTask DisposeAsync()
    {
        _fixture.Dispose();
        await _database.DisposeAsync();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string[] RetryArgs(string task) => ["retry", task];

    private async Task<T?> Scalar<T>(string sql, object? parameters = null)
    {
        await using var connection = await _database.DataSource.OpenConnectionAsync(Ct);
        return await connection.ExecuteScalarAsync<T>(sql, parameters);
    }

    private async Task MakeNeedsHumanAsync(string slug)
    {
        await using var connection = await _database.DataSource.OpenConnectionAsync(Ct);
        await connection.ExecuteAsync(
            "update tasks set status = 'needs_human', status_reason = 'The agent failed.' where slug = @slug", new { slug });
    }

    [Fact]
    public async Task Enqueue_prints_queued_and_exits_0()
    {
        var result = await _fixture.RunAsync(_fixture.ValidArguments);

        Assert.Equal(0, result.ExitCode);
        Assert.Equal($"task {TaskSlug} (1): queued" + Environment.NewLine, result.Out);
        Assert.Equal("", result.Error);
        Assert.Equal("queued", await Scalar<string>("select status from tasks where slug = @slug", new { slug = TaskSlug }));
    }

    [Fact]
    public async Task Enqueue_twice_prints_already_exists()
    {
        await _fixture.RunAsync(_fixture.ValidArguments);

        var result = await _fixture.RunAsync(_fixture.ValidArguments);

        Assert.Equal(0, result.ExitCode);
        Assert.Equal($"task {TaskSlug} (1): already exists, queued" + Environment.NewLine, result.Out);
        Assert.Equal(1, await Scalar<int>("select count(*) from tasks"));
    }

    [Fact]
    public async Task Enqueue_stores_the_priority_and_the_base_branch()
    {
        var result = await _fixture.RunAsync([.. _fixture.ValidArguments, "--priority", "7"]);

        Assert.Equal(0, result.ExitCode);
        Assert.Equal(7, await Scalar<int>("select priority from tasks"));
        Assert.Equal("main", await Scalar<string>("select base_branch from tasks"));
    }

    [Fact]
    public async Task Enqueue_with_an_unknown_dependency_exits_3_and_inserts_nothing()
    {
        _fixture.WriteTask(
            "# Update the readme file\n\n## Goal\nChange it.\n\n## Acceptance criteria\n- Done.\n\n## Kind\nchore\n\n## Depends on\n- ghost-task\n");

        var result = await _fixture.RunAsync(_fixture.ValidArguments);

        Assert.Equal(3, result.ExitCode);
        Assert.Contains("ghost-task", result.Error);
        Assert.Single(result.Error.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries));
        Assert.Equal("", result.Out);
        Assert.Equal(0, await Scalar<int>("select count(*) from tasks"));
    }

    [Fact]
    public async Task Enqueue_without_a_project_harness_exits_3()
    {
        var args = _fixture.ValidArguments;
        args[2] = "test/other";

        var result = await _fixture.RunAsync(args);

        Assert.Equal(3, result.ExitCode);
        Assert.Contains("Harness file", result.Error);
        Assert.Equal("", result.Out);
        Assert.Equal(0, await Scalar<int>("select count(*) from tasks"));
    }

    [Fact]
    public async Task Enqueue_for_an_unrouted_repository_exits_3()
    {
        var args = _fixture.ValidArguments;
        args[2] = "test/absent";

        var result = await _fixture.RunAsync(args);

        Assert.Equal(3, result.ExitCode);
        Assert.Equal("Repository 'test/absent' has no project in harness/projects.json." + Environment.NewLine, result.Error);
        Assert.Equal("", result.Out);
        Assert.Equal(0, await Scalar<int>("select count(*) from tasks"));
    }

    [Fact]
    public async Task Enqueue_with_an_issue_task_id_exits_3()
    {
        var issuePath = Path.Combine(Path.GetDirectoryName(_fixture.TaskPath)!, "claushh-issue-3.md");
        File.Copy(_fixture.TaskPath, issuePath);
        var args = _fixture.ValidArguments;
        args[4] = issuePath;

        var result = await _fixture.RunAsync(args);

        Assert.Equal(3, result.ExitCode);
        Assert.Equal("Task id 'claushh-issue-3' is reserved for issue tasks." + Environment.NewLine, result.Error);
        Assert.Equal("", result.Out);
        Assert.Equal(0, await Scalar<int>("select count(*) from tasks"));
    }

    [Fact]
    public async Task Enqueue_with_an_invalid_policy_file_exits_3()
    {
        _fixture.WriteHarnessFile(Path.Combine("projects", "sample", "policy.json"), """{ "defaultCategory": "Code" }""");

        var result = await _fixture.RunAsync(_fixture.ValidArguments);

        Assert.Equal(3, result.ExitCode);
        Assert.Contains(Path.Combine("projects", "sample", "policy.json"), result.Error);
        Assert.Single(result.Error.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries));
        Assert.Equal("", result.Out);
        Assert.Equal(0, await Scalar<int>("select count(*) from tasks"));
    }

    [Fact]
    public async Task Enqueue_with_an_invalid_verifiers_file_exits_3()
    {
        _fixture.WriteHarnessFile(Path.Combine("projects", "sample", "verifiers.json"), "{ \"verifierz\": [] }");

        var result = await _fixture.RunAsync(_fixture.ValidArguments);

        Assert.Equal(3, result.ExitCode);
        Assert.Contains(Path.Combine("projects", "sample", "verifiers.json"), result.Error);
        Assert.Single(result.Error.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries));
        Assert.Equal("", result.Out);
        Assert.Equal(0, await Scalar<int>("select count(*) from tasks"));
    }

    [Fact]
    public async Task Enqueue_without_a_prompt_template_exits_3()
    {
        _fixture.DeletePromptTemplate();

        var result = await _fixture.RunAsync(_fixture.ValidArguments);

        Assert.Equal(3, result.ExitCode);
        Assert.Contains("Harness file", result.Error);
        Assert.Equal("", result.Out);
        Assert.Equal(0, await Scalar<int>("select count(*) from tasks"));
    }

    [Theory]
    [InlineData("prompts/fix.md")]
    [InlineData("prompts/continue.md")]
    [InlineData("prompts/review.md")]
    [InlineData("projects/sample/review-skill.md")]
    public async Task Enqueue_without_a_template_or_review_skill_of_another_run_kind_exits_3(string file)
    {
        _fixture.DeleteHarnessFile(file);

        var result = await _fixture.RunAsync(_fixture.ValidArguments);

        Assert.Equal(3, result.ExitCode);
        Assert.Contains(Path.Combine(file.Split('/')), result.Error);
        Assert.Equal("", result.Out);
        Assert.Equal(0, await Scalar<int>("select count(*) from tasks"));
    }

    [Fact]
    public async Task Retry_of_needs_human_prints_queued_again()
    {
        await _fixture.RunAsync(_fixture.ValidArguments);
        await MakeNeedsHumanAsync(TaskSlug);

        var result = await _fixture.RunAsync(RetryArgs(TaskSlug));

        Assert.Equal(0, result.ExitCode);
        Assert.Equal($"task {TaskSlug}: queued again" + Environment.NewLine, result.Out);
        Assert.Equal("queued", await Scalar<string>("select status from tasks where slug = @slug", new { slug = TaskSlug }));
    }

    [Fact]
    public async Task Retry_of_an_unknown_task_exits_1()
    {
        var result = await _fixture.RunAsync(RetryArgs("ghost"));

        Assert.Equal(1, result.ExitCode);
        Assert.Equal("no task ghost" + Environment.NewLine, result.Error);
        Assert.Equal("", result.Out);
    }

    [Fact]
    public async Task Retry_of_a_queued_task_exits_1()
    {
        await _fixture.RunAsync(_fixture.ValidArguments);

        var result = await _fixture.RunAsync(RetryArgs(TaskSlug));

        Assert.Equal(1, result.ExitCode);
        Assert.Equal($"task {TaskSlug} is queued, only needs_human can be retried" + Environment.NewLine, result.Error);
        Assert.Equal("", result.Out);
    }

    [Fact]
    public async Task Retry_with_an_invalid_task_id_exits_3()
    {
        var result = await _fixture.RunAsync(RetryArgs("Not A Task"));

        Assert.Equal(3, result.ExitCode);
        Assert.Contains("Not A Task", result.Error);
        Assert.Equal("", result.Out);
    }

    [Fact]
    public async Task Worker_migrates_a_fresh_database_before_its_loops_start()
    {
        await using var fresh = await PostgresTestDatabase.CreateAsync(migrate: false);
        _fixture.UseDatabase(fresh);
        _fixture.Set("Logging:LogLevel:Default", "Information");
        StopAfterSweepProvider? stopper = null;

        var result = await _fixture.RunAsync(
            ["worker"],
            services =>
            {
                services.RemoveAll<ILoggerProvider>();
                services.AddSingleton<ILoggerProvider>(
                    provider => stopper = new StopAfterSweepProvider(
                        () => provider.GetRequiredService<IHostApplicationLifetime>()));
            });

        Assert.Equal(0, result.ExitCode);
        Assert.Equal("", result.Error);
        Assert.True(stopper!.SweepLogged);
        await using var connection = await fresh.DataSource.OpenConnectionAsync(Ct);
        Assert.Equal(
            [
                "0001_initial.sql", "0002_review_outcome.sql", "0003_intake.sql", "0004_retried_at.sql",
                "0005_names_and_outcomes.sql", "0006_stage_2_day.sql", "0007_stage_2_night.sql",
                "0008_outbox_traceparent.sql",
            ],
            (await connection.QueryAsync<string>("select name from schema_migrations")).ToList());
    }

    [Fact]
    public async Task Failed_startup_sweep_prints_one_line_and_exits_3()
    {
        var result = await _fixture.RunAsync(
            ["worker"], services => services.AddSingleton<ISandboxRuntime>(new FailingSweepRuntime()));

        Assert.Equal(3, result.ExitCode);
        Assert.Equal("The sandboxes cannot be listed." + Environment.NewLine, result.Error);
    }

    [Fact]
    public async Task Cancelled_call_that_is_not_a_stop_fails_the_worker()
    {
        var result = await _fixture.RunAsync(
            ["worker"],
            services => services.AddSingleton<ISandboxRuntime>(
                new FailingSweepRuntime(new TaskCanceledException("The Docker call timed out."))));

        Assert.Equal(3, result.ExitCode);
        Assert.Equal("The Docker call timed out." + Environment.NewLine, result.Error);
    }

    private sealed class FailingSweepRuntime(Exception? failure = null) : ISandboxRuntime
    {
        public string Name => "failing";

        public Task<SandboxImage> ResolveImageAsync(ImageReference image, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task StartAsync(SandboxSpec spec, CancellationToken ct) => throw new NotSupportedException();

        public IAsyncEnumerable<OutputLine> ReadOutputAsync(SandboxName name, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<long> WaitAsync(SandboxName name, CancellationToken ct) => throw new NotSupportedException();

        public Task RemoveAsync(SandboxName name, CancellationToken ct) => throw new NotSupportedException();

        public Task<int> RemoveAllAsync(CancellationToken ct) =>
            throw (failure ?? new InvalidInputException("The sandboxes cannot be listed."));

        public Task StartSidecarAsync(SidecarSpec spec, CancellationToken ct) => throw new NotSupportedException();

        public Task CreateNetworkAsync(RunNetworkName network, CancellationToken ct) => throw new NotSupportedException();

        public Task RemoveNetworkAsync(RunNetworkName network, CancellationToken ct) => throw new NotSupportedException();

        public Task<int> RemoveAllNetworksAsync(CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class StopAfterSweepProvider(Func<IHostApplicationLifetime> lifetime) : ILoggerProvider
    {
        private int _sweepLogged;

        private void Stop() => lifetime().StopApplication();

        public bool SweepLogged => Volatile.Read(ref _sweepLogged) == 1;

        public ILogger CreateLogger(string categoryName) => new Logger(this);

        public void Dispose()
        {
        }

        private sealed class Logger(StopAfterSweepProvider owner) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                if (!formatter(state, exception).StartsWith("Startup sweep removed", StringComparison.Ordinal))
                {
                    return;
                }

                Interlocked.Exchange(ref owner._sweepLogged, 1);
                owner.Stop();
            }
        }
    }
}
