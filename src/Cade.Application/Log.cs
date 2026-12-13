using Cade.Domain.Tasks;
using Microsoft.Extensions.Logging;

namespace Cade.Application;

internal static partial class Log
{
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

    [LoggerMessage(Level = LogLevel.Information, Message = "Outbox action {Key} done")]
    public static partial void OutboxActionDone(ILogger logger, string key);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Outbox action {Key} failed on attempt {Attempt}: {Error}")]
    public static partial void OutboxActionFailed(ILogger logger, string key, int attempt, string error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not delete the git directory of workspace {Location}: {Error}")]
    public static partial void GitDirectoryReleaseFailed(ILogger logger, string location, string error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Attempt of task {TaskId} failed in state {State}: {Details}")]
    public static partial void AttemptFailed(ILogger logger, long taskId, TaskState state, string details);

    [LoggerMessage(Level = LogLevel.Information, Message = "Attempt of task {TaskId} stopped in state {State}, the lease is lost")]
    public static partial void AttemptLeaseLost(ILogger logger, long taskId, TaskState state);
}
