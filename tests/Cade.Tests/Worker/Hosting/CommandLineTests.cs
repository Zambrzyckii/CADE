using System.Runtime.Versioning;
using System.Text.Json;
using Cade.Application.Ports;
using Cade.Application.Ports.Runs;
using Cade.Application.Ports.Tasks;
using Cade.Application.Queue;
using Cade.Application.Queue.Leases;
using Cade.Application.Runs;
using Cade.Application.Tasks;
using Cade.Application.Tasks.Stages;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;
using Cade.Domain.Tasks.Lifecycle;
using Cade.Worker.CommandLine;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.EnvironmentVariables;
using Microsoft.Extensions.Configuration.Json;
using Microsoft.Extensions.Configuration.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;
using Microsoft.Extensions.Options;
using QueueLog = Cade.Application.Queue.Log;
using RunsLog = Cade.Application.Runs.Log;

namespace Cade.Tests.Worker.Hosting;

public sealed class CommandLineTests : IDisposable
{
    private readonly CommandLineFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    [Fact]
    public async Task Usage_lists_the_three_commands()
    {
        var result = await _fixture.RunAsync(["serve"]);

        Assert.Equal(2, result.ExitCode);
        Assert.Equal(CommandArguments.Usage + Environment.NewLine, result.Error);
        Assert.Equal("", result.Out);
        Assert.Contains("cade worker", CommandArguments.Usage);
        Assert.Contains("cade enqueue", CommandArguments.Usage);
        Assert.Contains("cade retry", CommandArguments.Usage);
    }

    [Fact]
    public async Task Missing_option_exits_2()
    {
        var result = await _fixture.RunAsync(
            ["enqueue", "--repo", CommandLineFixture.RepositoryName, "--task", _fixture.TaskPath]);

        Assert.Equal(2, result.ExitCode);
        Assert.Equal(CommandArguments.Usage + Environment.NewLine, result.Error);
        Assert.Equal("", result.Out);
    }

    [Fact]
    public async Task Repeated_option_exits_2()
    {
        var result = await _fixture.RunAsync(
            ["enqueue", "--repo", CommandLineFixture.RepositoryName, "--repo", "test/other", "--base", "main"]);

        Assert.Equal(2, result.ExitCode);
        Assert.Equal(CommandArguments.Usage + Environment.NewLine, result.Error);
    }

    [Fact]
    public async Task Usage_error_wins_over_bad_configuration()
    {
        _fixture.WriteAppsettings("{ not json");

        var result = await _fixture.RunAsync(["enqueue"]);

        Assert.Equal(2, result.ExitCode);
        Assert.Equal(CommandArguments.Usage + Environment.NewLine, result.Error);
    }

    [Fact]
    public async Task Malformed_appsettings_exits_3()
    {
        _fixture.WriteAppsettings("{ not json");

        var result = await _fixture.RunAsync(_fixture.ValidArguments);

        Assert.Equal(3, result.ExitCode);
        Assert.Contains("appsettings.json", result.Error);
        Assert.Equal("", result.Out);
        Assert.False(Directory.Exists(_fixture.DataRoot));
    }

    [Fact]
    [SupportedOSPlatform("linux")]
    public async Task Unreadable_appsettings_exits_3()
    {
        var path = Path.Combine(_fixture.ContentRoot, "appsettings.json");
        File.SetUnixFileMode(path, UnixFileMode.None);
        (int ExitCode, string Out, string Error) result;
        try
        {
            result = await _fixture.RunAsync(_fixture.ValidArguments);
        }
        finally
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        Assert.Equal(3, result.ExitCode);
        Assert.Contains("appsettings.json", result.Error);
        Assert.Equal("", result.Out);
        Assert.False(Directory.Exists(_fixture.DataRoot));
    }

    [Fact]
    public async Task Retired_flat_key_exits_3_and_names_the_new_key()
    {
        _fixture.Set("Cade:MaxBudgetUsd", 0.01);
        var sandbox = new ScriptedSandboxRuntime("success");

        var result = await _fixture.RunAsync(
            _fixture.ValidArguments, services => services.AddSingleton<ISandboxRuntime>(sandbox));

        Assert.Equal(3, result.ExitCode);
        Assert.Equal(
            "configuration key 'Cade:MaxBudgetUsd' was renamed to 'Cade:Agent:MaxBudgetUsd', set Cade__Agent__MaxBudgetUsd instead."
            + Environment.NewLine,
            result.Error);
        Assert.Empty(sandbox.Removed);
        Assert.False(Directory.Exists(_fixture.DataRoot));
    }

    [Fact]
    public async Task Every_retired_key_is_reported()
    {
        _fixture.Set("Cade:Model", "claude-sonnet-5-5");
        _fixture.Set("Cade:Cpus", 2);

        var result = await _fixture.RunAsync(_fixture.ValidArguments);

        Assert.Equal(3, result.ExitCode);
        Assert.Equal(
            "configuration key 'Cade:Cpus' was renamed to 'Cade:Sandbox:Cpus', set Cade__Sandbox__Cpus instead."
            + Environment.NewLine
            + "configuration key 'Cade:Model' was renamed to 'Cade:Agent:Model', set Cade__Agent__Model instead."
            + Environment.NewLine,
            result.Error);
        Assert.Equal("", result.Out);
    }

    [Fact]
    public async Task Retired_reaper_key_exits_3_and_names_the_poll_key()
    {
        _fixture.Set("Cade:Queue:ReaperSeconds", 30);

        var result = await _fixture.RunAsync(_fixture.ValidArguments);

        Assert.Equal(3, result.ExitCode);
        Assert.Equal(
            "configuration key 'Cade:Queue:ReaperSeconds' was renamed to 'Cade:Queue:ReaperPollSeconds', set Cade__Queue__ReaperPollSeconds instead."
            + Environment.NewLine,
            result.Error);
    }

    [Fact]
    public async Task Retired_network_key_is_reported()
    {
        _fixture.Set("Cade:Docker:Network", "cade-sandbox");

        var result = await _fixture.RunAsync(_fixture.ValidArguments);

        Assert.Equal(3, result.ExitCode);
        Assert.Equal(
            "configuration key 'Cade:Docker:Network' is no longer used, every run gets its own network. Remove Cade__Docker__Network."
            + Environment.NewLine,
            result.Error);
        Assert.Equal("", result.Out);
    }

    [Fact]
    public async Task Unconvertible_value_prints_one_line_and_exits_3()
    {
        _fixture.Set("Logging:LogLevel:Default", "Information");
        _fixture.Set("Logging:LogLevel:Microsoft", "Warning");
        _fixture.Set("Cade:Agent:MaxTurns", "abc");
        var logs = new CapturingLoggerProvider();

        var result = await _fixture.RunAsync(
            _fixture.ValidArguments,
            services =>
            {
                services.RemoveAll<ILoggerProvider>();
                services.AddSingleton<ILoggerProvider>(logs);
            });

        Assert.Equal(3, result.ExitCode);
        var line = Assert.Single(result.Error.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries));
        Assert.StartsWith("Failed to convert configuration value", line);
        Assert.Contains("Cade:Agent:MaxTurns", line);
        Assert.Equal("", result.Out);
        Assert.Empty(logs.Entries);
    }

    [Fact]
    public async Task Missing_task_file_prints_one_line_and_exits_3()
    {
        var path = Path.Combine(_fixture.ContentRoot, "absent-task.md");
        var args = _fixture.ValidArguments;
        args[4] = path;

        var result = await _fixture.RunAsync(args);

        Assert.Equal(3, result.ExitCode);
        var line = Assert.Single(result.Error.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries));
        Assert.Contains(path, line);
        Assert.Contains("does not exist", line);
        Assert.DoesNotContain(
            result.Error.Split(Environment.NewLine), text => text.StartsWith("   at ", StringComparison.Ordinal));
        Assert.Equal("", result.Out);
    }

    [Fact]
    public async Task Invalid_task_exits_3_with_the_message()
    {
        _fixture.WriteTask("no title here\n");
        _fixture.WriteSecrets("CLAUDE_CODE_OAUTH_TOKEN=\n");

        var result = await _fixture.RunAsync(_fixture.ValidArguments);

        Assert.Equal(3, result.ExitCode);
        Assert.Equal(
            $"Task file '{_fixture.TaskPath}' is invalid, the first line must be '# <Title>'." + Environment.NewLine,
            result.Error);
        Assert.False(Directory.Exists(_fixture.DataRoot));
    }

    [Fact]
    public async Task Invalid_task_title_exits_3_and_starts_nothing()
    {
        _fixture.WriteTask(
            "# update the readme file\n\n## Goal\nChange it.\n\n## Acceptance criteria\n- Done.\n\n## Kind\nchore\n");
        var sandbox = new ScriptedSandboxRuntime("success");

        var result = await _fixture.RunAsync(
            _fixture.ValidArguments, services => services.AddSingleton<ISandboxRuntime>(sandbox));

        Assert.Equal(3, result.ExitCode);
        Assert.Contains($"Task file '{_fixture.TaskPath}' is invalid", result.Error);
        Assert.Empty(sandbox.Removed);
        Assert.False(Directory.Exists(_fixture.DataRoot));
    }

    [Fact]
    public async Task Invalid_repository_exits_3_and_starts_nothing()
    {
        var sandbox = new ScriptedSandboxRuntime("success");
        var args = _fixture.ValidArguments;
        args[2] = "test/sample\n";

        var result = await _fixture.RunAsync(args, services => services.AddSingleton<ISandboxRuntime>(sandbox));

        Assert.Equal(3, result.ExitCode);
        Assert.Contains("test/sample", result.Error);
        Assert.Empty(sandbox.Removed);
        Assert.False(Directory.Exists(_fixture.DataRoot));
    }

    [Fact]
    public void Console_logger_writes_every_level_to_stderr()
    {
        using var host = _fixture.Build(_fixture.ValidArguments, new CommandOutput(TextWriter.Null, TextWriter.Null));

        var options = host.Services.GetRequiredService<IOptions<ConsoleLoggerOptions>>().Value;

        Assert.Equal(LogLevel.Trace, options.LogToStandardErrorThreshold);
    }

    [Fact]
    public async Task Console_logging_includes_scopes()
    {
        _fixture.WriteAppsettings(File.ReadAllText(Path.Combine(RepositoryRoot.Path, "src", "Cade.Worker", "appsettings.json")));
        var spec = TaskSpec.Parse(
            TaskId.Parse("scope-task"),
            "# Add a scope\n\n## Goal\nShow it.\n\n## Acceptance criteria\n- Done.\n\n## Kind\nchore\n",
            "scope-task");
        var queue = new SingleClaimQueue(new Claim(
            new QueuedTask(new TaskKey(7), spec, RepositoryId.Parse("test/sample"), BranchName.Parse("main")),
            new Lease(new TaskKey(7), 2, "scope-test")));
        var console = new StringWriter();
        var original = Console.Error;
        Console.SetError(console);
        try
        {
            using (var host = _fixture.Build(
                _fixture.ValidArguments,
                new CommandOutput(TextWriter.Null, TextWriter.Null),
                services =>
                {
                    services.RemoveAll<ITaskQueue>().AddSingleton<ITaskQueue>(queue);
                    services.RemoveAll<ITaskStage>().AddSingleton<ITaskStage>(new EndingStep());
                }))
            {
                using var stopping = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
                var slot = host.Services.GetRequiredService<QueueWorker>().RunSlotAsync(1, stopping.Token);
                await queue.Drained.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
                await stopping.CancelAsync();
                await slot;
                var runLogger = host.Services.GetRequiredService<ILogger<RunService>>();
                using (RunsLog.RunScope(runLogger, "scope-task-1", "scope-task"))
                {
                    QueueLog.AttemptEnded(runLogger, "the run scope");
                }
            }
        }
        finally
        {
            Console.SetError(original);
        }

        var lines = console.ToString().Split('\n').Select(text => text.Trim()).ToList();
        Assert.Equal("=> Task scope-task attempt 2", lines[lines.IndexOf("Attempt ended in NeedsHuman") - 1]);
        Assert.Equal("=> Run scope-task-1 task scope-task", lines[lines.IndexOf("Attempt ended in the run scope") - 1]);
    }

    private sealed class EndingStep : ITaskStage
    {
        public TaskState State => TaskState.Running;

        public Task<StageResult> RunAsync(Attempt attempt, CancellationToken ct) =>
            Task.FromResult<StageResult>(new StageResult.Transition(TaskState.NeedsHuman, "scope test"));
    }

    [Fact]
    public void Only_appsettings_and_environment_are_read()
    {
        _fixture.WriteContentFile("appsettings.Production.json", """{ "Cade": { "Agent": { "MaxTurns": 7 } } }""");
        using var host = _fixture.Build(_fixture.ValidArguments, new CommandOutput(TextWriter.Null, TextWriter.Null));

        var configuration = (IConfigurationRoot)host.Services.GetRequiredService<IConfiguration>();

        Assert.Equal("30", configuration["Cade:Agent:MaxTurns"]);
        var file = Assert.Single(configuration.Providers.OfType<JsonConfigurationProvider>());
        Assert.Equal("appsettings.json", file.Source.Path);
        Assert.Equal(
            _fixture.ContentRoot, Path.TrimEndingDirectorySeparator(((PhysicalFileProvider)file.Source.FileProvider!).Root));
        Assert.Single(configuration.Providers.OfType<EnvironmentVariablesConfigurationProvider>());
        Assert.Equal(
            [typeof(JsonConfigurationProvider), typeof(EnvironmentVariablesConfigurationProvider)],
            configuration.Providers
                .Where(provider => provider is not MemoryConfigurationProvider)
                .Select(provider => provider.GetType())
                .ToArray());
    }

    [Fact]
    public void Host_uses_the_console_lifetime()
    {
        using var host = _fixture.Build(_fixture.ValidArguments, new CommandOutput(TextWriter.Null, TextWriter.Null));

        Assert.IsType<ConsoleLifetime>(host.Services.GetRequiredService<IHostLifetime>());
    }

    [Fact]
    public async Task Lease_lost_prints_without_a_stack()
    {
        _fixture.Set("Logging:LogLevel:Default", "Information");
        _fixture.Set("Logging:LogLevel:Microsoft", "Warning");
        var logs = new CapturingLoggerProvider();

        var result = await _fixture.RunAsync(
            _fixture.ValidArguments,
            services =>
            {
                services.RemoveAll<ILoggerProvider>();
                services.AddSingleton<ILoggerProvider>(logs);
                services.RemoveAll<ISchemaMigrator>()
                    .AddSingleton<ISchemaMigrator>(
                        new FailingMigrator(new LeaseLostException(new Lease(new TaskKey(7), 2, "w1"))));
            });

        Assert.Equal(3, result.ExitCode);
        Assert.Equal("Task 7 attempt 2 is no longer leased by w1." + Environment.NewLine, result.Error);
        Assert.Equal("", result.Out);
        Assert.Empty(logs.Entries);
    }

    private sealed class FailingMigrator(Exception exception) : ISchemaMigrator
    {
        public Task<IReadOnlyList<string>> MigrateAsync(CancellationToken ct) =>
            Task.FromException<IReadOnlyList<string>>(exception);
    }
}
