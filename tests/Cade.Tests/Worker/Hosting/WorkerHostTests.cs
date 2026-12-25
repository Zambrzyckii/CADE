using System.Runtime.Versioning;
using Cade.Application;
using Cade.Worker.Hosting;
using LibGit2Sharp;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Cade.Tests.Worker.Hosting;

[Trait("Category", "Postgres")]
[SupportedOSPlatform("linux")]
public sealed class WorkerHostTests
{
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(30);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Task<PipelineFixture> CreateAsync(RunScenario scenario, int concurrency = 1) =>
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
            });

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

    private static async Task WaitUntilAsync(Func<Task<bool>> condition, string what)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        deadline.CancelAfter(Deadline);
        while (!await condition())
        {
            if (deadline.IsCancellationRequested)
            {
                Assert.Fail($"{what} did not happen within {Deadline.TotalSeconds} seconds.");
            }

            await Task.Delay(100, Ct);
        }
    }

    private static async Task<bool> AreDelivered(PipelineFixture fixture, int count) =>
        await fixture.Scalar<int>("select count(*) from tasks where status = 'delivered'") == count;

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

    private sealed class RunningWorker(IHost host) : IAsyncDisposable
    {
        private bool _stopped;

        public async Task StopAsync()
        {
            if (_stopped)
            {
                return;
            }

            _stopped = true;
            await host.StopAsync(Ct);
        }

        public async ValueTask DisposeAsync()
        {
            await StopAsync();
            host.Dispose();
        }
    }
}
