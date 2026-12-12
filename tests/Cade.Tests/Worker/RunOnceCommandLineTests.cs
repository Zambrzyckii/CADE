using System.Runtime.Versioning;
using Cade.Adapters.Local.Workspaces;
using Cade.Application.Ports;
using Cade.Application.Workspaces;
using Cade.Domain.Workspaces;
using Cade.Worker.CommandLine;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.EnvironmentVariables;
using Microsoft.Extensions.Configuration.Json;
using Microsoft.Extensions.Configuration.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;
using Microsoft.Extensions.Options;

namespace Cade.Tests.Worker;

public sealed class RunOnceCommandLineTests : IDisposable
{
    private readonly CommandLineFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    [Fact]
    public async Task Missing_option_exits_2()
    {
        var result = await _fixture.RunAsync(["run-once", "--repo", CommandLineFixture.RepositoryName, "--task", _fixture.TaskPath]);

        Assert.Equal(2, result.ExitCode);
        Assert.Equal(RunOnceArguments.Usage + Environment.NewLine, result.Error);
        Assert.Equal("", result.Out);
    }

    [Fact]
    public async Task Repeated_option_exits_2()
    {
        var result = await _fixture.RunAsync(
            ["run-once", "--repo", CommandLineFixture.RepositoryName, "--repo", "test/other", "--base", "main"]);

        Assert.Equal(2, result.ExitCode);
        Assert.Equal(RunOnceArguments.Usage + Environment.NewLine, result.Error);
    }

    [Fact]
    public async Task Usage_error_wins_over_bad_configuration()
    {
        _fixture.WriteAppsettings("{ not json");

        var result = await _fixture.RunAsync(["run-once"]);

        Assert.Equal(2, result.ExitCode);
        Assert.Equal(RunOnceArguments.Usage + Environment.NewLine, result.Error);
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

        var result = await _fixture.RunAsync(_fixture.ValidArguments, services => services.AddSingleton<ISandboxRuntime>(sandbox));

        Assert.Equal(3, result.ExitCode);
        Assert.Equal(
            "configuration key 'Cade:MaxBudgetUsd' was renamed to 'Cade:Agent:MaxBudgetUsd', set Cade__Agent__MaxBudgetUsd instead."
            + Environment.NewLine,
            result.Error);
        Assert.Empty(sandbox.Removed);
        Assert.False(Directory.Exists(_fixture.DataRoot));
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
        _fixture.WriteTask("# update the readme file\n\n## Goal\nChange it.\n\n## Acceptance criteria\n- Done.\n\n## Kind\nchore\n");
        var sandbox = new ScriptedSandboxRuntime("success");

        var result = await _fixture.RunAsync(_fixture.ValidArguments, services => services.AddSingleton<ISandboxRuntime>(sandbox));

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
    public async Task Pull_request_opened_exits_0_and_prints_three_lines()
    {
        var result = await _fixture.RunAsync(_fixture.ValidArguments);

        Assert.Equal(0, result.ExitCode);
        Assert.Equal("", result.Error);
        var lines = result.Out.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(3, lines.Length);
        Assert.Equal("outcome: PullRequestOpened", lines[0]);
        Assert.Equal("pull request: https://example.invalid/pr/1", lines[1]);
        Assert.StartsWith("record: ", lines[2]);
        Assert.True(File.Exists(lines[2]["record: ".Length..]));
    }

    [Fact]
    public async Task Agent_failure_exits_1()
    {
        var result = await _fixture.RunAsync(
            _fixture.ValidArguments, services => services.AddSingleton<ISandboxRuntime>(new ScriptedSandboxRuntime("fail")));

        Assert.Equal(1, result.ExitCode);
        Assert.StartsWith("outcome: AgentFailed" + Environment.NewLine, result.Out);
    }

    [Fact]
    public async Task Retained_workspace_with_git_metadata_prints_the_warning()
    {
        var result = await _fixture.RunAsync(
            _fixture.ValidArguments,
            services =>
            {
                services.AddSingleton<ISandboxRuntime>(new ScriptedSandboxRuntime("fail"));
                services.AddSingleton<IWorkspaceStore>(
                    provider => new GitMetadataStillPresentStore(ActivatorUtilities.CreateInstance<GitWorkspaceStore>(provider)));
            });

        Assert.Equal(1, result.ExitCode);
        Assert.Contains("warning: the kept workspace '", result.Error);
        Assert.Contains("' still has a .git entry. Never run git or open a git-aware tool there.", result.Error);
    }

    [Fact]
    public void Console_logger_writes_every_level_to_stderr()
    {
        using var host = _fixture.Build(_fixture.ValidArguments, new CommandOutput(TextWriter.Null, TextWriter.Null));

        var options = host.Services.GetRequiredService<IOptions<ConsoleLoggerOptions>>().Value;

        Assert.Equal(LogLevel.Trace, options.LogToStandardErrorThreshold);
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
        Assert.Equal(_fixture.ContentRoot, Path.TrimEndingDirectorySeparator(((PhysicalFileProvider)file.Source.FileProvider!).Root));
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

    private sealed class GitMetadataStillPresentStore(IWorkspaceStore inner) : IWorkspaceStore
    {
        public Task<Workspace> CreateAsync(WorkspaceRequest request, CancellationToken ct) => inner.CreateAsync(request, ct);

        public RetainedWorkspace Retain(Workspace workspace) =>
            new(workspace.Location, GitMetadataState.StillPresent, "the test refuses to hide it");

        public void Discard(Workspace workspace) => inner.Discard(workspace);
    }
}
