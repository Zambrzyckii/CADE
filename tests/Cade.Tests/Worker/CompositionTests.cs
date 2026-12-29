using System.Runtime.Versioning;
using Cade.Adapters.ClaudeCode;
using Cade.Adapters.Docker;
using Cade.Adapters.GitHub;
using Cade.Adapters.Kafka;
using Cade.Adapters.Local;
using Cade.Adapters.OpenTelemetry;
using Cade.Adapters.Postgres;
using Cade.Adapters.Postgres.RoleSettings;
using Cade.Application;
using Cade.Application.Delivery;
using Cade.Application.Intake;
using Cade.Application.Night;
using Cade.Application.Ports;
using Cade.Application.Ports.Repositories;
using Cade.Application.Ports.Runs;
using Cade.Application.Ports.Tasks;
using Cade.Application.Queue;
using Cade.Application.RepositoryCopy;
using Cade.Application.Runs;
using Cade.Worker.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Cade.Tests.Worker;

public sealed class CompositionTests
{
    [Fact]
    [SupportedOSPlatform("linux")]
    public void Every_port_resolves_from_the_module_extensions()
    {
        using var config = new TempDir();
        var postgresEnvFile = Path.Combine(config.Path, "postgres.env");
        File.WriteAllText(postgresEnvFile, "POSTGRES_PASSWORD=test-db-password\n");
        File.SetUnixFileMode(postgresEnvFile, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Cade:Agent:Model"] = "claude-sonnet-5-5",
                ["Cade:Agent:Effort"] = "high",
                ["Cade:Agent:MaxTurns"] = "30",
                ["Cade:Agent:MaxBudgetUsd"] = "2",
                ["Cade:Agent:TimeoutSeconds"] = "60",
                ["Cade:Review:Model"] = "claude-sonnet-5-5",
                ["Cade:Review:Effort"] = "high",
                ["Cade:Review:MaxTurns"] = "15",
                ["Cade:Review:MaxBudgetUsd"] = "1",
                ["Cade:Review:TimeoutSeconds"] = "60",
                ["Cade:Plan:Model"] = "claude-opus-5-5",
                ["Cade:Plan:Effort"] = "high",
                ["Cade:Plan:MaxTurns"] = "40",
                ["Cade:Plan:MaxBudgetUsd"] = "3",
                ["Cade:Plan:TimeoutSeconds"] = "60",
                ["Cade:Sweep:Model"] = "claude-sonnet-5-5",
                ["Cade:Sweep:Effort"] = "high",
                ["Cade:Sweep:MaxTurns"] = "40",
                ["Cade:Sweep:MaxBudgetUsd"] = "4",
                ["Cade:Sweep:TimeoutSeconds"] = "60",
                ["Cade:Triage:Model"] = "claude-sonnet-5-5",
                ["Cade:Triage:Effort"] = "high",
                ["Cade:Triage:MaxTurns"] = "25",
                ["Cade:Triage:MaxBudgetUsd"] = "2",
                ["Cade:Triage:TimeoutSeconds"] = "60",
                ["Cade:Sandbox:Image"] = TestImages.FakeClaude,
                ["Cade:Sandbox:MemoryBytes"] = "536870912",
                ["Cade:Sandbox:Cpus"] = "1",
                ["Cade:Docker:ProxyUrl"] = "http://cade-proxy:3128",
                ["Cade:Docker:ProxyContainer"] = DockerTestEnvironment.ProxyContainer,
                ["Cade:Storage:DataRoot"] = "/tmp/cade-composition",
                ["Cade:Storage:SecretsFile"] = "/tmp/cade-composition/secrets.env",
                ["Cade:Storage:PostgresEnvFile"] = postgresEnvFile,
                ["Cade:Harness:Path"] = "harness",
                ["Cade:GitHub:CloneUrlTemplate"] = "https://github.com/{0}.git",
                ["Cade:GitHub:ApiBaseUrl"] = "https://api.github.com/",
                ["Cade:Postgres:ConnectionString"] = "Host=127.0.0.1;Port=55432;Database=cade;Username=cade",
            })
            .Build();
        var services = new ServiceCollection()
            .AddLogging()
            .AddCadeApplication(configuration)
            .AddCadeQueue(configuration)
            .AddCadeIntake(configuration)
            .AddCadeRepositoryCopy(configuration)
            .AddClaudeCodeAgent()
            .AddDockerSandbox(configuration)
            .AddFileStorage(configuration)
            .AddGitWorkspaces()
            .AddMirrorLock()
            .AddGitHarness(configuration)
            .AddGitHubDelivery(configuration)
            .AddPostgres(configuration)
            .AddOpenTelemetryExport(configuration)
            .AddKafkaRunEvents(configuration);
        using var provider = services.BuildServiceProvider(validateScopes: true);

        Assert.NotNull(provider.GetRequiredService<IAgentCli>());
        Assert.NotNull(provider.GetRequiredService<ICommitAuthorSource>());
        Assert.NotNull(provider.GetRequiredService<IHarness>());
        Assert.NotNull(provider.GetRequiredService<IRepositoryHost>());
        Assert.NotNull(provider.GetRequiredService<IItemHost>());
        Assert.NotNull(provider.GetRequiredService<IRepositoryCopyStore>());
        Assert.NotNull(provider.GetRequiredService<IRunOutputStore>());
        Assert.NotNull(provider.GetRequiredService<IRunRecordStore>());
        Assert.IsType<PostgresRoleSettingsStore>(provider.GetRequiredService<IRoleSettingsStore>());
        Assert.NotNull(provider.GetRequiredService<ISandboxRuntime>());
        Assert.NotNull(provider.GetRequiredService<ISecretStore>());
        Assert.NotNull(provider.GetRequiredService<IWorkspaceGit>());
        Assert.NotNull(provider.GetRequiredService<IWorkspaceStore>());
        Assert.NotNull(provider.GetRequiredService<RunService>());
        Assert.NotNull(provider.GetRequiredService<ISchemaMigrator>());
        Assert.NotNull(provider.GetRequiredService<ITaskQueue>());
        Assert.NotNull(provider.GetRequiredService<IOutboxStore>());
        Assert.NotNull(provider.GetRequiredService<IRepositoryLock>());
        Assert.NotNull(provider.GetRequiredService<QueueWorker>());
        Assert.NotNull(provider.GetRequiredService<MergeObserver>());
        Assert.NotNull(provider.GetRequiredService<IssuePoller>());
        Assert.NotNull(provider.GetRequiredService<RepositoryCopier>());
        Assert.NotNull(provider.GetRequiredService<NightLoop>());
    }

    [Fact]
    public void Worker_loops_are_registered_only_for_the_worker_command()
    {
        Assert.Equal(
            ["QueueWorkerService", "ReaperService", "OutboxDispatcherService", "MergeObserverService"],
            LoopsRegisteredFor(["worker"]));
        Assert.Empty(LoopsRegisteredFor(["enqueue", "--repo", "a/b", "--task", "t.md", "--base", "main"]));
        Assert.Empty(LoopsRegisteredFor(["retry", "some-task"]));
    }

    [Fact]
    public void Intake_and_night_loops_are_registered_only_with_repositories()
    {
        string[] loops = ["IssuePollerService", "NightLoopService"];
        Assert.Empty(LoopsRegisteredFor(["worker"]).Intersect(loops));
        Assert.Empty(
            LoopsRegisteredFor(["worker"], new Dictionary<string, string?> { ["Cade:Intake:PollSeconds"] = "60" })
                .Intersect(loops));
        Assert.Equal(
            loops,
            LoopsRegisteredFor(
                ["worker"], new Dictionary<string, string?> { ["Cade:Intake:Repositories:0:Repository"] = "a/b" }).TakeLast(2));
        Assert.Empty(
            LoopsRegisteredFor(
                ["retry", "some-task"], new Dictionary<string, string?> { ["Cade:Intake:Repositories:0:Repository"] = "a/b" }));
    }

    [Fact]
    public void Git_workspaces_without_file_storage_fail_at_composition()
    {
        var exception = Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddGitWorkspaces());

        Assert.Contains("AddFileStorage", exception.Message);
    }

    private static List<string?> LoopsRegisteredFor(string[] args, Dictionary<string, string?>? settings = null)
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        if (settings is not null)
        {
            builder.Configuration.AddInMemoryCollection(settings);
        }

        builder.AddCommand(args);

        return builder.Services
            .Where(descriptor => descriptor.ServiceType == typeof(IHostedService))
            .Select(descriptor => descriptor.ImplementationType?.Name)
            .ToList();
    }
}
