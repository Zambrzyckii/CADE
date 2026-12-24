namespace Cade.Panel.Security;

internal static partial class Log
{
    [LoggerMessage(Level = LogLevel.Error, Message = "A request to the panel failed. {Failure}")]
    public static partial void RequestFailed(ILogger logger, string failure);
}
