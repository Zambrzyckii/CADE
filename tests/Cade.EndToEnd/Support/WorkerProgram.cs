using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;

namespace Cade.EndToEnd.Support;

// Cade.Worker as a process of its own, started from the folder that its build fills.
internal sealed class WorkerProgram : IAsyncDisposable
{
    public const string Name = "Cade.Worker";

    // Longer than the 60 seconds that the worker gives its loops to end.
    private static readonly TimeSpan StopLimit = TimeSpan.FromSeconds(70);

    private readonly Process _process;
    private readonly ConcurrentQueue<string> _output = new();

    private WorkerProgram(ProcessStartInfo start)
    {
        _process = new Process { StartInfo = start };
        _process.OutputDataReceived += (_, line) => Keep(line.Data);
        _process.ErrorDataReceived += (_, line) => Keep(line.Data);
    }

    public bool HasExited => _process.HasExited;

    public IReadOnlyCollection<string> Output => _output;

    public static WorkerProgram Start(IReadOnlyDictionary<string, string> environment, string workingDirectory)
    {
        var start = new ProcessStartInfo(ExecutablePath(), ["worker"])
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = workingDirectory,
        };
        start.Environment.Clear();
        foreach (var (name, value) in environment)
        {
            start.Environment[name] = value;
        }

        var program = new WorkerProgram(start);
        program._process.Start();
        program._process.BeginOutputReadLine();
        program._process.BeginErrorReadLine();
        return program;
    }

    // Stops it as systemd does. The exit code is null when the program still runs after the limit.
    public async Task<int?> StopAsync(CancellationToken ct)
    {
        var id = _process.Id.ToString(CultureInfo.InvariantCulture);
        using var signal = Process.Start("kill", ["-TERM", id]);
        await signal.WaitForExitAsync(ct);
        var end = _process.WaitForExitAsync(ct);
        await Task.WhenAny(end, Task.Delay(StopLimit, ct));
        return end.IsCompletedSuccessfully ? _process.ExitCode : null;
    }

    public async ValueTask DisposeAsync()
    {
        if (!_process.HasExited)
        {
            _process.Kill(entireProcessTree: true);
            await _process.WaitForExitAsync();
        }

        _process.Dispose();
    }

    // The output of a build has the same configuration and framework folders in every project.
    private static string ExecutablePath()
    {
        var ownOutput = Path.Combine(RepositoryRoot.Path, "tests", "Cade.EndToEnd", "bin");
        var build = Path.GetRelativePath(ownOutput, AppContext.BaseDirectory);
        return Path.Combine(RepositoryRoot.Path, "src", Name, "bin", build, Name);
    }

    private void Keep(string? line)
    {
        if (line is not null)
        {
            _output.Enqueue(line);
        }
    }
}
