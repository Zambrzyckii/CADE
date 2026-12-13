using System.Text;
using Cade.Application.Ports;
using Cade.Application.Sandbox;
using Cade.Domain.Runs;
using Microsoft.Extensions.Logging;

namespace Cade.Adapters.Local.Runs;

internal sealed partial class FileHandoffStore(RunDirectoryLayout layout, ILogger<FileHandoffStore> logger) : IHandoffStore
{
    public const int MaxBytes = 32 * 1024;
    public const string FileName = "handoff.md";
    private const string TruncationNote = "\n[handoff truncated at 32 KiB]";
    private static readonly TimeSpan OpenTimeout = TimeSpan.FromSeconds(2);

    public HandoffLocation Create(RunId run)
    {
        var directory = layout.HandoffDirectory(run);
        Directory.CreateDirectory(directory);
        return new HandoffLocation(directory);
    }

    public string? Read(RunId run)
    {
        var path = Path.Combine(layout.HandoffDirectory(run), FileName);
        var entry = new FileInfo(path);
        if (entry.LinkTarget is not null || Directory.Exists(path))
        {
            LogIgnored(logger, run.Value, path);
            return null;
        }

        if (!entry.Exists)
        {
            return null;
        }

        using var stream = OpenRegularFile(path);
        if (stream is null)
        {
            LogIgnored(logger, run.Value, path);
            return null;
        }

        var buffer = new byte[MaxBytes + 1];
        var length = stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
        return length > MaxBytes
            ? Encoding.UTF8.GetString(buffer, 0, MaxBytes) + TruncationNote
            : Encoding.UTF8.GetString(buffer, 0, length);
    }

    private static FileStream? OpenRegularFile(string path)
    {
        var opening = Task.Run(() => TryOpen(path));
        if (!opening.Wait(OpenTimeout))
        {
            ReleaseBlockedOpen(path);
            opening.ContinueWith(done => done.Result?.Dispose(), CancellationToken.None, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default);
            return null;
        }

        var stream = opening.Result;
        if (stream is null || stream.CanSeek)
        {
            return stream;
        }

        stream.Dispose();
        return null;
    }

    private static FileStream? TryOpen(string path, FileAccess access = FileAccess.Read)
    {
        try
        {
            return new FileStream(path, FileMode.Open, access, FileShare.ReadWrite, 1, FileOptions.None);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static void ReleaseBlockedOpen(string path)
    {
        using var writer = TryOpen(path, FileAccess.ReadWrite);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Run {RunId} left a handoff entry that is not a regular file, so it was not read: {Path}")]
    private static partial void LogIgnored(ILogger logger, string runId, string path);
}
