namespace Cade.Panel.Api;

internal static partial class Log
{
    [LoggerMessage(Level = LogLevel.Error, Message = "The stream of a run failed. {Failure}")]
    public static partial void RunStreamFailed(ILogger logger, string failure);
}
