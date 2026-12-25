using Cade.Adapters.Local.Runs;
using Cade.Application.Sandbox.Session;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;

namespace Cade.Tests.Adapters.Local.Runs;

public sealed class FileRunOutputStoreTests : IDisposable
{
    private readonly TempDir _runs = new();
    private readonly RunDirectoryLayout _layout;
    private readonly RunId _run = RunId.For(TaskId.Parse("t1"), new DateTimeOffset(2026, 12, 10, 8, 9, 10, TimeSpan.Zero));

    public FileRunOutputStoreTests() => _layout = new RunDirectoryLayout(_runs.Path);

    public void Dispose() => _runs.Dispose();

    [Fact]
    public async Task Stdout_goes_to_the_transcript_and_stderr_to_the_log()
    {
        var store = new FileRunOutputStore(_layout, TestStorage.Under(_runs.Path));

        await using (var output = await store.OpenAsync(_run, CancellationToken.None))
        {
            await output.WriteAsync(new OutputLine(OutputChannel.StdOut, "first"));
            await output.WriteAsync(new OutputLine(OutputChannel.StdErr, "warning"));
            await output.WriteAsync(new OutputLine(OutputChannel.StdOut, "second"));
        }

        var directory = Path.Combine(_runs.Path, _run.Value);
        Assert.Equal(directory, _layout.DirectoryFor(_run));
        Assert.Equal(["first", "second"], File.ReadAllLines(Path.Combine(directory, RunDirectoryLayout.TranscriptFile)));
        Assert.Equal(["warning"], File.ReadAllLines(Path.Combine(directory, RunDirectoryLayout.StderrFile)));
    }

    [Fact]
    public async Task Each_line_is_on_disk_before_dispose()
    {
        var store = new FileRunOutputStore(_layout, TestStorage.Under(_runs.Path));
        var transcript = Path.Combine(_layout.DirectoryFor(_run), RunDirectoryLayout.TranscriptFile);
        var stderr = Path.Combine(_layout.DirectoryFor(_run), RunDirectoryLayout.StderrFile);

        await using var output = await store.OpenAsync(_run, CancellationToken.None);
        await output.WriteAsync(new OutputLine(OutputChannel.StdOut, "first"));
        await output.WriteAsync(new OutputLine(OutputChannel.StdErr, "warning"));

        Assert.Equal(["first"], ReadWhileOpen(transcript));
        Assert.Equal(["warning"], ReadWhileOpen(stderr));
    }

    private static string[] ReadWhileOpen(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries);
    }
}
