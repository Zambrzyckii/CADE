using Microsoft.Extensions.Logging;

namespace Cade.Application.Verification;

internal static partial class Log
{
    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not delete the checkout of verifier run {Run}: {Error}")]
    public static partial void CheckoutDiscardFailed(ILogger logger, string run, string error);
}
