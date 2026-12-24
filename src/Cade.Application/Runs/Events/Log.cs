using Microsoft.Extensions.Logging;

namespace Cade.Application.Runs.Events;

internal static partial class Log
{
    [LoggerMessage(Level = LogLevel.Warning, Message = "Run event {Sequence} of run {Run} was dropped after {Failure}")]
    public static partial void RunEventDropped(ILogger logger, string run, int sequence, string failure);
}
