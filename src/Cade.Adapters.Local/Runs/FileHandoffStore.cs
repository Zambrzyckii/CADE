using System.Text;
using Cade.Application.Night.Sweep;
using Cade.Application.Ports.Runs;
using Cade.Application.Sandbox.Mounts;
using Cade.Domain.Runs;
using Microsoft.Extensions.Logging;

namespace Cade.Adapters.Local.Runs;

internal sealed class FileHandoffStore(RunDirectoryLayout layout, ILogger<FileHandoffStore> logger) : IHandoffStore
{
    public const int MaxBytes = 32 * 1024;
    public const string FileName = "handoff.md";
    public const int MaxQuestionBytes = 4 * 1024;
    public const string QuestionFileName = "question.md";
    public const int MaxFindingsBytes = 64 * 1024;
    public const string FindingsFileName = "findings.jsonl";
    private const string TruncationNote = "\n[handoff truncated at 32 KiB]";
    private const string QuestionTruncationNote = "\n[question cut at 4 KiB]";

    public HandoffLocation Create(RunId run)
    {
        var directory = layout.HandoffDirectory(run);
        Directory.CreateDirectory(directory);
        return HandoffLocation.Parse(directory);
    }

    public string? Read(RunId run) => ReadWithNote(run, FileName, MaxBytes, TruncationNote);

    public string? ReadQuestion(RunId run)
    {
        var text = ReadWithNote(run, QuestionFileName, MaxQuestionBytes, QuestionTruncationNote)?.Trim();
        return string.IsNullOrEmpty(text) ? null : text;
    }

    public FindingsFile? ReadFindings(RunId run) =>
        ReadEntry(run, FindingsFileName, MaxFindingsBytes) is { } entry ? FindingLines.Parse(entry.Text, entry.Cut) : null;

    private string? ReadWithNote(RunId run, string fileName, int maxBytes, string truncationNote) =>
        ReadEntry(run, fileName, maxBytes) is { } entry ? entry.Text + (entry.Cut ? truncationNote : "") : null;

    private (string Text, bool Cut)? ReadEntry(RunId run, string fileName, int maxBytes)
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
            return (Encoding.UTF8.GetString(buffer, 0, Math.Min(length, maxBytes)), length > maxBytes);
        }
    }
}
