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
    public const int MaxQuestionBytes = 4 * 1024;
    public const string QuestionFileName = "question.md";
    private const string TruncationNote = "\n[handoff truncated at 32 KiB]";
    private const string QuestionTruncationNote = "\n[question cut at 4 KiB]";

    public HandoffLocation Create(RunId run)
    {
        var directory = layout.HandoffDirectory(run);
        Directory.CreateDirectory(directory);
        return new HandoffLocation(directory);
    }

    public string? Read(RunId run) => ReadEntry(run, FileName, MaxBytes, TruncationNote);

    public string? ReadQuestion(RunId run)
    {
        var text = ReadEntry(run, QuestionFileName, MaxQuestionBytes, QuestionTruncationNote)?.Trim();
        return string.IsNullOrEmpty(text) ? null : text;
    }

    private string? ReadEntry(RunId run, string fileName, int maxBytes, string truncationNote)
    {
        var path = Path.Combine(layout.HandoffDirectory(run), fileName);
        var entry = new FileInfo(path);
        if (entry.LinkTarget is not null || Directory.Exists(path))
        {
            LogNotRegular(logger, run.Value, path);
            return null;
        }

        if (!entry.Exists)
        {
            return null;
        }

        if (entry.Length == 0)
        {
            LogNotRegular(logger, run.Value, path);
            return null;
        }

        FileStream stream;
        try
        {
            stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1, FileOptions.None);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            LogOpenFailed(logger, run.Value, path, exception.Message);
            return null;
        }

        using (stream)
        {
            if (!stream.CanSeek)
            {
                LogNotRegular(logger, run.Value, path);
                return null;
            }

            var buffer = new byte[maxBytes + 1];
            var length = stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
            return length > maxBytes
                ? Encoding.UTF8.GetString(buffer, 0, maxBytes) + truncationNote
                : Encoding.UTF8.GetString(buffer, 0, length);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Run {RunId} left a handoff entry that is a link, a folder, empty or not a regular file, so it was not read: {Path}")]
    private static partial void LogNotRegular(ILogger logger, string runId, string path);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Run {RunId} left a handoff file that could not be opened, so it was not read: {Path}: {Error}")]
    private static partial void LogOpenFailed(ILogger logger, string runId, string path, string error);
}
