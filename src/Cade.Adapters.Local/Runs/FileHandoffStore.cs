using System.Text;
using Cade.Application.Ports;
using Cade.Application.Sandbox;
using Cade.Domain.Runs;
using Microsoft.Extensions.Logging;

namespace Cade.Adapters.Local.Runs;

internal sealed class FileHandoffStore(RunDirectoryLayout layout, ILogger<FileHandoffStore> logger) : IHandoffStore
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
        return HandoffLocation.Parse(directory);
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
            Log.LogNotRegular(logger, run.Value, path);
            return null;
        }

        if (!entry.Exists)
        {
            return null;
        }

        if (entry.Length == 0)
        {
            Log.LogNotRegular(logger, run.Value, path);
            return null;
        }

        FileStream stream;
        try
        {
            stream = new FileStream(
                path: path,
                mode: FileMode.Open,
                access: FileAccess.Read,
                share: FileShare.ReadWrite,
                bufferSize: 1,
                options: FileOptions.None);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Log.LogOpenFailed(logger, run.Value, path, exception.Message);
            return null;
        }

        using (stream)
        {
            if (!stream.CanSeek)
            {
                Log.LogNotRegular(logger, run.Value, path);
                return null;
            }

            var buffer = new byte[maxBytes + 1];
            var length = stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
            return length > maxBytes
                ? Encoding.UTF8.GetString(buffer, 0, maxBytes) + truncationNote
                : Encoding.UTF8.GetString(buffer, 0, length);
        }
    }
}
