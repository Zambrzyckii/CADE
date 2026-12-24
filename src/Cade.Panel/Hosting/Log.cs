namespace Cade.Panel.Hosting;

internal static partial class Log
{
    [LoggerMessage(Level = LogLevel.Error, Message = "The reading of the run events failed and starts again. {Failure}")]
    public static partial void RunEventReadingFailed(ILogger logger, string failure);
}
