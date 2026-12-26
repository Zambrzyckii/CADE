using Microsoft.Extensions.Logging;

namespace Cade.Adapters.OpenTelemetry;

internal static partial class Log
{
    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "{Count} spans were not stored after {Failure}. Later batches are dropped for a while without a log line")]
    public static partial void SpansDropped(ILogger logger, long count, string failure);
}
