using Microsoft.Extensions.Logging;

namespace Cade.Application.Agents.RoleSettings;

internal static partial class Log
{
    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "The stored row {Row} of the {Role} is not used, {Key} {Rule}, so the run takes the values of the file")]
    public static partial void StoredRowRefused(ILogger logger, long row, string role, string key, string rule);
}
