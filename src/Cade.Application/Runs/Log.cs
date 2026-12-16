using Microsoft.Extensions.Logging;

namespace Cade.Application.Runs;

internal static partial class Log
{
    private static readonly Func<ILogger, string, string, IDisposable?> RunScopeDefinition =
        LoggerMessage.DefineScope<string, string>("Run {RunId} task {TaskId}");

    public static IDisposable? RunScope(ILogger logger, string runId, string taskId) => RunScopeDefinition(logger, runId, taskId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Step {Step} started")]
    public static partial void StepStarted(ILogger logger, string step);

    [LoggerMessage(Level = LogLevel.Information, Message = "Step {Step} finished with {Result}")]
    public static partial void StepFinished(ILogger logger, string step, string result);

    [LoggerMessage(Level = LogLevel.Information, Message = "Workspace {Location} kept, archive {Archive}")]
    public static partial void WorkspaceRetained(ILogger logger, string location, string? archive);

    [LoggerMessage(Level = LogLevel.Error, Message = "Run failed: {Details}")]
    public static partial void RunFailed(ILogger logger, string details);

    [LoggerMessage(Level = LogLevel.Error, Message = "Run record not saved: {Details}")]
    public static partial void RunRecordNotSaved(ILogger logger, string details);
}
