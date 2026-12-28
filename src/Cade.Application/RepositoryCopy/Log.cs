using Microsoft.Extensions.Logging;

namespace Cade.Application.RepositoryCopy;

internal static partial class Log
{
    [LoggerMessage(Level = LogLevel.Warning, Message = "Copy of {Repository} failed: {Message}")]
    public static partial void RepositoryCopyFailed(ILogger logger, string repository, string message);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Checks of pull request {Number} of {Repository} not read: {Message}")]
    public static partial void ChecksNotRead(ILogger logger, string repository, int number, string message);
}
