using Microsoft.Extensions.Logging;

namespace Cade.Adapters.Local;

internal static partial class Log
{
    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Run {RunId} left a handoff entry that is a link, a folder, empty or not a regular file, "
            + "so it was not read: {Path}")]
    public static partial void LogNotRegular(ILogger logger, string runId, string path);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Run {RunId} left a handoff file that could not be opened, so it was not read: {Path}: {Error}")]
    public static partial void LogOpenFailed(ILogger logger, string runId, string path, string error);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Run {RunId} left a document of which nothing was kept: {Outcome}")]
    public static partial void LogDocumentRefused(ILogger logger, string runId, string outcome);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Run {RunId} left a document whose copy could not be written, so it ends as not_stored: {Error}")]
    public static partial void LogDocumentNotStored(ILogger logger, string runId, string error);
}
