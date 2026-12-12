using Microsoft.Extensions.Logging;

namespace Cade.Adapters.Postgres;

internal static partial class Log
{
    [LoggerMessage(Level = LogLevel.Information, Message = "Applied migration {Name}")]
    public static partial void MigrationApplied(ILogger logger, string name);
}
