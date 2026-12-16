using Microsoft.Extensions.Logging;

namespace Cade.Worker.Hosting;

internal static partial class Log
{
    [LoggerMessage(Level = LogLevel.Error, Message = "The {Loop} loop failed and goes on")]
    public static partial void LoopFailed(ILogger logger, string loop, Exception exception);
}
