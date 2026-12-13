using System.Runtime.CompilerServices;
using Cade.Application.Ports;
using Cade.Application.Sandbox;

namespace Cade.Tests.Support;

public sealed class ScriptedSandboxRuntime(string scenario) : ISandboxRuntime
{
    public const string HandoffText = "## What I changed\nThe fake agent added fake-change.txt.\n";

    private readonly TaskCompletionSource _firstLineSent = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly List<string> _events = [];
    private readonly List<string> _removed = [];
    private readonly List<string> _started = [];
    private readonly List<SandboxSpec> _startedSpecs = [];
    private readonly List<SidecarSpec> _startedSidecars = [];

    public string Name => "scripted";

    public IReadOnlyList<string> Events => _events;

    public IReadOnlyList<string> Removed => _removed;

    public IReadOnlyList<string> Started => _started;

    public IReadOnlyList<SandboxSpec> StartedSpecs => _startedSpecs;

    public IReadOnlyList<SidecarSpec> StartedSidecars => _startedSidecars;

    public string? NetworkRemovalFailure { get; init; }

    public string? SidecarRemovalFailure { get; init; }

    public string? FailingSidecar { get; init; }

    public string? HangingSidecar { get; init; }

    public Task FirstLineSent => _firstLineSent.Task;

    public Task<SandboxImage> ResolveImageAsync(ImageReference image, CancellationToken ct) =>
        Task.FromResult(new SandboxImage(image, "sha256:scripted"));

    public Task StartAsync(SandboxSpec spec, CancellationToken ct)
    {
        _started.Add(spec.Name.Value);
        _startedSpecs.Add(spec);
        _events.Add("start " + spec.Name.Value);
        var workspace = spec.Workspace.Value;
        switch (scenario)
        {
            case "success":
                File.WriteAllText(Path.Combine(workspace, "fake-change.txt"), "changed by the fake agent\n");
                if (spec.Handoff is not null)
                {
                    File.WriteAllText(Path.Combine(spec.Handoff.Value, "handoff.md"), HandoffText);
                }

                break;
            case "leak":
                File.WriteAllText(
                    Path.Combine(workspace, "leak.txt"), spec.Command.Environment["CLAUDE_CODE_OAUTH_TOKEN"] + "\n");
                break;
        }

        return Task.CompletedTask;
    }

    public async IAsyncEnumerable<OutputLine> ReadOutputAsync(SandboxName name, [EnumeratorCancellation] CancellationToken ct)
    {
        foreach (var line in Output())
        {
            ct.ThrowIfCancellationRequested();
            yield return line;
        }

        if (scenario == "hang")
        {
            _firstLineSent.TrySetResult();
            await Task.Delay(Timeout.Infinite, ct);
        }
    }

    public Task<long> WaitAsync(SandboxName name, CancellationToken ct) =>
        Task.FromResult(scenario switch
        {
            "fail" => 1L,
            "success" or "nochange" or "leak" or "hang" => 0L,
            _ => 2L,
        });

    public async Task StartSidecarAsync(SidecarSpec spec, CancellationToken ct)
    {
        if (spec.Alias == FailingSidecar)
        {
            throw new InvalidOperationException($"Sidecar {spec.Alias} did not become ready: unhealthy");
        }

        _startedSidecars.Add(spec);
        _events.Add("start-sidecar " + spec.Name.Value);
        if (spec.Alias == HangingSidecar)
        {
            await Task.Delay(Timeout.Infinite, ct);
        }
    }

    public Task RemoveAsync(SandboxName name, CancellationToken ct)
    {
        _removed.Add(name.Value);
        _events.Add("remove " + name.Value);
        return SidecarRemovalFailure is not null && name.Value.Contains("-sidecar-", StringComparison.Ordinal)
            ? Task.FromException(new InvalidOperationException(SidecarRemovalFailure))
            : Task.CompletedTask;
    }

    public Task<int> RemoveAllAsync(CancellationToken ct) => Task.FromResult(0);

    public Task CreateNetworkAsync(RunNetworkName network, CancellationToken ct)
    {
        _events.Add("create-network " + network.Value);
        return Task.CompletedTask;
    }

    public Task RemoveNetworkAsync(RunNetworkName network, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (NetworkRemovalFailure is not null)
        {
            throw new InvalidOperationException(NetworkRemovalFailure);
        }

        _events.Add("remove-network " + network.Value);
        return Task.CompletedTask;
    }

    public Task<int> RemoveAllNetworksAsync(CancellationToken ct) => Task.FromResult(0);

    private IEnumerable<OutputLine> Output() =>
        scenario switch
        {
            "success" or "nochange" or "leak" => Lines("success.jsonl"),
            "hang" => Lines("success.jsonl").Take(1),
            "fail" => Lines("failure.jsonl"),
            _ => [new OutputLine(OutputChannel.StdErr, $"unknown scenario: {scenario}")],
        };

    private static IEnumerable<OutputLine> Lines(string file) =>
        File.ReadLines(Path.Combine(RepositoryRoot.Path, "tests", "Cade.Tests", "FakeClaude", file))
            .Select(line => new OutputLine(OutputChannel.StdOut, line));
}
