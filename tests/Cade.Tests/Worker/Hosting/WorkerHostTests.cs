using System.Runtime.Versioning;
using Cade.Adapters.OpenTelemetry;
using Cade.Application;
using Cade.Application.Queue;
using Cade.Application.Queue.Leases;
using Cade.Application.Telemetry;
using Cade.Domain.Tasks;
using Cade.Domain.Tasks.Lifecycle;
using Cade.Worker.Hosting;
using LibGit2Sharp;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OpenTelemetry.Trace;

namespace Cade.Tests.Worker.Hosting;

[Trait("Category", "Postgres")]
[SupportedOSPlatform("linux")]
public sealed class WorkerHostTests
{
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan StopDeadline = TimeSpan.FromSeconds(15);

    internal static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Task<PipelineFixture> CreateAsync(
        RunScenario scenario, int concurrency = 1, Action<IServiceCollection>? more = null) =>
        PipelineFixture.CreateAsync(
            scenario,
            services =>
            {
                var configuration = new ConfigurationBuilder()
                    .AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["Cade:Queue:Concurrency"] = concurrency.ToString(System.Globalization.CultureInfo.InvariantCulture),
                        ["Cade:Queue:LeaseSeconds"] = "6",
                        ["Cade:Queue:RenewSeconds"] = "2",
                        ["Cade:Queue:ReaperPollSeconds"] = "1",
                        ["Cade:Queue:PollSeconds"] = "1",
                    })
                    .Build();
                services.AddCadeQueue(configuration).AddWorkerLoops(configuration).AddMirrorLock();
                more?.Invoke(services);
            });

    private static void KeepSpansForOneDay(IServiceCollection services)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Cade:Spans:RetentionDays"] = "1" })
            .Build();
        services.AddOpenTelemetryExport(configuration);
        services.Configure<SpanStoreOptions>(options => options.RetentionDays = 1);
    }

    private static async Task<RunningWorker> StartAsync(PipelineFixture fixture)
    {
        var loops = fixture.Scenario.Services.GetServices<IHostedService>().ToList();
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        foreach (var loop in loops)
        {
            builder.Services.AddSingleton(loop);
        }

        var host = builder.Build();
        await host.StartAsync(Ct);
        return new RunningWorker(host);
    }

    private static async Task WaitUntilAsync(Func<Task<bool>> condition, string what, TimeSpan? within = null)
    {
        var limit = within ?? Deadline;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        deadline.CancelAfter(limit);
        while (!await condition())
        {
            if (deadline.IsCancellationRequested)
            {
                Assert.Fail($"{what} did not happen within {limit.TotalSeconds} seconds.");
            }

            await Task.Delay(100, Ct);
        }
    }

    private static async Task<bool> AreDelivered(PipelineFixture fixture, int count) =>
        await fixture.Scalar<int>("select count(*) from tasks where status = 'delivered'") == count;

    private static Task<IReadOnlyList<string>> SpanNamesOfAsync(PipelineFixture fixture, string slug) =>
        fixture.Strings(
            """
            select name from spans
            where trace_id in (select trace_id from spans where name = 'attempt' and attributes->>'cade.task.id' = @slug)
            """,
            new { slug });

    [Fact]
    public async Task Worker_delivers_an_enqueued_task()
    {
        await using var fixture = await CreateAsync(RunScenario.InProcess().AgentEditsTheReadme());
        await fixture.EnqueueAsync("worker-delivers");
        await using var worker = await StartAsync(fixture);

        await WaitUntilAsync(() => AreDelivered(fixture, 1), "The delivery");
        await worker.StopAsync();

        using (var remote = new Repository(fixture.Scenario.Remote.Path))
        {
            var branch = remote.Branches["agent/worker-delivers"];
            Assert.NotNull(branch);
            var commits = remote.Commits.QueryBy(
                new CommitFilter
                {
                    IncludeReachableFrom = branch.Tip,
                    ExcludeReachableFrom = remote.Branches["main"].Tip
                }).ToList();
            var commit = Assert.Single(commits);
            Assert.Equal("owner@example.invalid", commit.Author.Email);
        }

        var draft = Assert.Single(fixture.Scenario.Host.Created);
        Assert.Equal("agent/worker-delivers", draft.Head.Value);
        Assert.Equal(5, await fixture.Scalar<int>("select count(*) from outbox_actions where status = 'done'"));
        Assert.Equal("https://example.invalid/pr/1", await fixture.Scalar<string>("select pull_request_url from tasks"));
        Assert.False(Directory.Exists(fixture.Scenario.GitDirectoryOf(PipelineFixture.RunIdOf("worker-delivers"))));
        Assert.Equal("committed", await fixture.Scalar<string>("select outcome from runs where kind = 'implement'"));
    }

    [Fact]
    public async Task Stopping_the_worker_returns_a_running_task_to_queued()
    {
        await using var fixture = await CreateAsync(RunScenario.InProcess().AgentNeverFinishes(timeoutSeconds: 60));
        await fixture.EnqueueAsync("worker-stopped");
        await using var worker = await StartAsync(fixture);
        await fixture.Scenario.Sandbox!.FirstLineSent.WaitAsync(Deadline, Ct);

        await worker.StopAsync();

        Assert.Equal("queued", await fixture.Scalar<string>("select status from tasks"));
        Assert.Equal(1, await fixture.Scalar<int>("select attempt from tasks"));
        Assert.Equal(fixture.Scenario.Sandbox.Started, fixture.Scenario.Sandbox.Removed);
    }

    [Fact]
    public async Task A_stopped_task_ends_its_run_and_stays_stopped()
    {
        await using var fixture = await CreateAsync(RunScenario.InProcess().AgentNeverFinishes(timeoutSeconds: 60));
        await fixture.EnqueueAsync("worker-told-to-stop");
        await using var worker = await StartAsync(fixture);
        var sandbox = fixture.Scenario.Sandbox!;
        await sandbox.FirstLineSent.WaitAsync(Deadline, Ct);
        var task = new TaskKey(await fixture.Scalar<long>("select id from tasks"));

        var result = await fixture.Queue.StopAsync(task, 1, Ct);
        var stoppedAt = await fixture.Scalar<DateTime>("select state_since from tasks");

        async Task<bool> HasRunEnded()
        {
            var records = await fixture.Scalar<int>("select count(*) from runs where outcome = 'cancelled'");
            var isReleased = sandbox.Removed.Count == sandbox.Started.Count;
            return records == 1 && isReleased;
        }

        await WaitUntilAsync(HasRunEnded, "The end of the stopped run", StopDeadline);
        Assert.Equal(sandbox.Started, sandbox.Removed);
        await worker.StopAsync();

        Assert.Equal(new TransitionResult.Applied(From: TaskState.Running, To: TaskState.NeedsHuman), result);
        Assert.Equal("needs_human", await fixture.Scalar<string>("select status from tasks"));
        Assert.Equal(OwnerStop.Reason, await fixture.Scalar<string>("select status_reason from tasks"));
        Assert.Equal(stoppedAt, await fixture.Scalar<DateTime>("select state_since from tasks"));
    }

    [Fact]
    public async Task Reaper_requeues_a_task_whose_worker_died()
    {
        await using var fixture = await CreateAsync(RunScenario.InProcess().AgentEditsTheReadme());
        await fixture.EnqueueAsync("worker-died");
        Assert.NotNull(await fixture.Queue.ClaimAsync("dead-worker", TimeSpan.FromSeconds(60), Ct));
        await fixture.Execute("update tasks set lease_expires_at = now() - interval '1 second'");
        await using var worker = await StartAsync(fixture);

        await WaitUntilAsync(() => AreDelivered(fixture, 1), "The delivery");
        await worker.StopAsync();

        Assert.Equal(2, await fixture.Scalar<int>("select attempt from tasks"));
    }

    [Fact]
    public async Task Two_slots_deliver_two_tasks_of_one_repository()
    {
        await using var fixture = await CreateAsync(RunScenario.InProcess().AgentEditsTheReadme(), concurrency: 2);
        await fixture.EnqueueAsync("worker-first");
        await fixture.EnqueueAsync("worker-second");
        await using var worker = await StartAsync(fixture);

        await WaitUntilAsync(() => AreDelivered(fixture, 2), "Both deliveries");
        await worker.StopAsync();

        using var remote = new Repository(fixture.Scenario.Remote.Path);
        Assert.NotNull(remote.Branches["agent/worker-first"]);
        Assert.NotNull(remote.Branches["agent/worker-second"]);
    }

    [Fact]
    public async Task Worker_stores_the_spans_of_a_task()
    {
        await using var fixture = await CreateAsync(RunScenario.InProcess().AgentEditsTheReadme(), more: KeepSpansForOneDay);
        await fixture.EnqueueAsync("worker-keeps-spans");
        await using var worker = await StartAsync(fixture);
        var tracing = fixture.Scenario.Services.GetRequiredService<TracerProvider>();
        IReadOnlyList<string> names = [];

        async Task<bool> IsPullRequestSpanStored()
        {
            tracing.ForceFlush();
            names = await SpanNamesOfAsync(fixture, "worker-keeps-spans");
            return names.Contains("delivery open_pull_request");
        }

        await WaitUntilAsync(() => AreDelivered(fixture, 1), "The delivery");
        await WaitUntilAsync(IsPullRequestSpanStored, "The span of the pull request");
        await worker.StopAsync();

        Assert.Contains("stage running", names);
        Assert.Contains("run implement", names);
        Assert.Contains(names, name => name.StartsWith("step", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_worker_with_the_store_off_writes_no_span()
    {
        await using var fixture = await CreateAsync(RunScenario.InProcess().AgentEditsTheReadme());
        await fixture.EnqueueAsync("worker-keeps-none");
        await using var worker = await StartAsync(fixture);

        await WaitUntilAsync(() => AreDelivered(fixture, 1), "The delivery");
        await worker.StopAsync();

        Assert.Equal(0, await fixture.Scalar<int>("select count(*) from spans"));
    }
}
