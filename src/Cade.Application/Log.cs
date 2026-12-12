using Cade.Domain.Workspaces;
using Microsoft.Extensions.Logging;

namespace Cade.Application;

internal static partial class Log
{
    [LoggerMessage(Level = LogLevel.Information, Message = "Step {Step} started")]
    public static partial void StepStarted(ILogger logger, string step);

    [LoggerMessage(Level = LogLevel.Information, Message = "Step {Step} finished with {Result}")]
    public static partial void StepFinished(ILogger logger, string step, string result);

    [LoggerMessage(Level = LogLevel.Information, Message = "Workspace {Location} retained, git metadata {GitMetadata}")]
    public static partial void WorkspaceRetained(ILogger logger, string location, GitMetadataState gitMetadata);

    [LoggerMessage(Level = LogLevel.Error, Message = "Run failed: {Details}")]
    public static partial void RunFailed(ILogger logger, string details);
}
