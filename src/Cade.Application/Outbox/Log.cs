using Microsoft.Extensions.Logging;

namespace Cade.Application.Outbox;

internal static partial class Log
{
    [LoggerMessage(Level = LogLevel.Information, Message = "Outbox action {Key} done")]
    public static partial void OutboxActionDone(ILogger logger, string key);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Outbox action {Key} failed on attempt {Attempt}: {Error}")]
    public static partial void OutboxActionFailed(ILogger logger, string key, int attempt, string error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Outbox action {Key} refused: {Error}")]
    public static partial void OutboxActionRefused(ILogger logger, string key, string error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Outbox action {Key} could not read its item again: {Message}")]
    public static partial void ItemRefreshFailed(ILogger logger, string key, string message);
}
