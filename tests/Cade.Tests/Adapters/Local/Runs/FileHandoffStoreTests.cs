using System.Diagnostics;
using System.Net.Sockets;
using System.Runtime.Versioning;
using Cade.Adapters.Local.Runs;
using Cade.Application.Sandbox.Mounts;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;
using Microsoft.Extensions.Logging;

namespace Cade.Tests.Adapters.Local.Runs;

[SupportedOSPlatform("linux")]
public sealed class FileHandoffStoreTests : IDisposable
{
    private readonly TempDir _runs = new();
    private readonly CapturingLogger<FileHandoffStore> _logger = new();
    private readonly RunId _run = RunId.For(TaskId.Parse("t1"), new DateTimeOffset(2026, 12, 10, 8, 9, 10, TimeSpan.Zero));

    public void Dispose() => _runs.Dispose();

    private FileHandoffStore Store => new(new RunDirectoryLayout(_runs.Path), _logger);

    private string HandoffFile => Path.Combine(_runs.Path, _run.Value, "handoff", FileHandoffStore.FileName);

    private void WriteHandoff(string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(HandoffFile)!);
        File.WriteAllText(HandoffFile, content);
    }

    [Fact]
    public void Created_folder_is_empty_and_under_the_run()
    {
        var location = Store.Create(_run);

        var expected = Path.Combine(_runs.Path, _run.Value, "handoff");
        Assert.Equal(expected, location.Value);
        Assert.True(Directory.Exists(expected));
        Assert.Empty(Directory.GetFileSystemEntries(expected));
    }

    [Fact]
    public void Missing_handoff_reads_as_null()
    {
        Store.Create(_run);

        Assert.Null(Store.Read(_run));
        Assert.Empty(_logger.Entries);
    }

    [Fact]
    public void Handoff_text_is_read()
    {
        Store.Create(_run);
        WriteHandoff("## What I changed\nThe readme.\n");

        Assert.Equal("## What I changed\nThe readme.\n", Store.Read(_run));
    }

    [Fact]
    public void Long_handoff_is_cut_with_a_note()
    {
        Store.Create(_run);
        WriteHandoff(new string('a', 40 * 1024));

        var text = Store.Read(_run);

        Assert.NotNull(text);
        Assert.StartsWith(new string('a', 32_768), text, StringComparison.Ordinal);
        Assert.EndsWith("[handoff truncated at 32 KiB]", text, StringComparison.Ordinal);
        Assert.Equal(32_768 + "\n[handoff truncated at 32 KiB]".Length, text.Length);
    }

    [Fact]
    public void Handoff_of_exactly_the_limit_is_not_cut()
    {
        Store.Create(_run);
        WriteHandoff(new string('a', FileHandoffStore.MaxBytes));

        Assert.Equal(new string('a', FileHandoffStore.MaxBytes), Store.Read(_run));
    }

    [Fact]
    public void Symlinked_handoff_is_not_followed()
    {
        Store.Create(_run);
        using var outside = new TempDir();
        var secret = Path.Combine(outside.Path, "outside.txt");
        File.WriteAllText(secret, "outside");
        File.CreateSymbolicLink(HandoffFile, secret);

        var text = Store.Read(_run);

        Assert.Null(text);
        var warning = Assert.Single(_logger.Entries);
        Assert.Equal(LogLevel.Warning, warning.Level);
        Assert.Equal("outside", File.ReadAllText(secret));
    }

    [Fact]
    public void Dangling_symlink_is_not_followed()
    {
        Store.Create(_run);
        File.CreateSymbolicLink(HandoffFile, Path.Combine(_runs.Path, "absent"));

        Assert.Null(Store.Read(_run));
        Assert.Single(_logger.Entries);
    }

    [Fact]
    public void Folder_named_like_the_handoff_reads_as_null()
    {
        Store.Create(_run);
        Directory.CreateDirectory(HandoffFile);

        Assert.Null(Store.Read(_run));
        Assert.Single(_logger.Entries);
    }

    [Theory]
    [InlineData("0644")]
    [InlineData("0444")]
    public async Task Named_pipe_named_like_the_handoff_reads_as_null(string mode)
    {
        Store.Create(_run);
        var start = new ProcessStartInfo("mkfifo") { UseShellExecute = false };
        start.ArgumentList.Add("-m");
        start.ArgumentList.Add(mode);
        start.ArgumentList.Add(HandoffFile);
        using (var process = Process.Start(start)!)
        {
            process.WaitForExit();
            Assert.Equal(0, process.ExitCode);
        }

        var read = Task.Run(() => Store.Read(_run), TestContext.Current.CancellationToken);

        var finished = await Task.WhenAny(read, Task.Delay(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
        Assert.Same(read, finished);
        Assert.Null(await read);
        Assert.Single(_logger.Entries);
    }

    [Fact]
    public void Empty_handoff_reads_as_null()
    {
        Store.Create(_run);
        WriteHandoff("");

        Assert.Null(Store.Read(_run));
    }

    [Fact]
    public void Socket_named_like_the_handoff_reads_as_null()
    {
        Store.Create(_run);
        using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        socket.Bind(new UnixDomainSocketEndPoint(HandoffFile));

        Assert.Null(Store.Read(_run));
        Assert.Single(_logger.Entries);
    }

    [Fact]
    public void Unreadable_handoff_reads_as_null()
    {
        Store.Create(_run);
        WriteHandoff("secret");
        File.SetUnixFileMode(HandoffFile, UnixFileMode.None);

        Assert.Null(Store.Read(_run));
        var warning = Assert.Single(_logger.Entries);
        Assert.Contains("could not be opened", warning.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void File_name_matches_the_sandbox_layout()
    {
        Assert.Equal(SandboxLayout.HandoffFile, SandboxLayout.HandoffPath + "/" + FileHandoffStore.FileName);
    }

    private string QuestionFile => Path.Combine(_runs.Path, _run.Value, "handoff", FileHandoffStore.QuestionFileName);

    [Fact]
    public void Question_is_read_and_trimmed()
    {
        Store.Create(_run);
        File.WriteAllText(QuestionFile, "\n  Which branch should the fix target?\n\n");

        Assert.Equal("Which branch should the fix target?", Store.ReadQuestion(_run));
        Assert.Empty(_logger.Entries);
    }

    [Fact]
    public void Missing_or_empty_question_reads_as_null()
    {
        Store.Create(_run);
        Assert.Null(Store.ReadQuestion(_run));
        Assert.Empty(_logger.Entries);

        File.WriteAllText(QuestionFile, "");
        Assert.Null(Store.ReadQuestion(_run));

        File.WriteAllText(QuestionFile, " \n\t\n");
        Assert.Null(Store.ReadQuestion(_run));
    }

    [Fact]
    public void Symlinked_question_is_not_followed()
    {
        Store.Create(_run);
        using var outside = new TempDir();
        var secret = Path.Combine(outside.Path, "outside.txt");
        File.WriteAllText(secret, "outside");
        File.CreateSymbolicLink(QuestionFile, secret);

        var text = Store.ReadQuestion(_run);

        Assert.Null(text);
        var warning = Assert.Single(_logger.Entries);
        Assert.Equal(LogLevel.Warning, warning.Level);
        Assert.Equal("outside", File.ReadAllText(secret));
    }

    [Fact]
    public void Long_question_is_cut_with_a_note()
    {
        Store.Create(_run);
        File.WriteAllText(QuestionFile, new string('q', 6 * 1024));

        var text = Store.ReadQuestion(_run);

        Assert.NotNull(text);
        Assert.StartsWith(new string('q', 4096), text, StringComparison.Ordinal);
        Assert.EndsWith("\n[question cut at 4 KiB]", text, StringComparison.Ordinal);
        Assert.Equal(4096 + "\n[question cut at 4 KiB]".Length, text.Length);
    }

    [Fact]
    public void Question_file_name_matches_the_sandbox_layout()
    {
        Assert.Equal(SandboxLayout.QuestionFile, SandboxLayout.HandoffPath + "/" + FileHandoffStore.QuestionFileName);
    }
}
