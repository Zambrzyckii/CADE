using Microsoft.Extensions.Logging;

namespace Cade.Application.Sandbox;

internal static partial class Log
{
    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not remove sandbox {Sandbox} after another failure: {Error}")]
    public static partial void SandboxRemovalFailed(ILogger logger, string sandbox, string error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not remove sidecar {Sidecar}: {Error}")]
    public static partial void SidecarRemovalFailed(ILogger logger, string sidecar, string error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not remove run network {Network}: {Error}")]
    public static partial void RunNetworkRemovalFailed(ILogger logger, string network, string error);
}
