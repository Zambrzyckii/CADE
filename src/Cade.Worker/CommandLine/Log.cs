using Microsoft.Extensions.Logging;

namespace Cade.Worker.CommandLine;

internal static partial class Log
{
    [LoggerMessage(Level = LogLevel.Error, Message = "The command failed with an unexpected error")]
    public static partial void CommandFailed(ILogger logger, Exception exception);
}
