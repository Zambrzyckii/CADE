using Cade.Domain.Tasks;
using Cade.Domain.Tasks.Lifecycle;
using Microsoft.Extensions.Logging;

namespace Cade.Application.Tasks;

internal static partial class Log
{
    private static readonly Func<ILogger, string, int, IDisposable?> AttemptScopeDefinition =
        LoggerMessage.DefineScope<string, int>("Task {TaskId} attempt {Attempt}");

    public static IDisposable? AttemptScope(ILogger logger, string taskId, int attempt) =>
        AttemptScopeDefinition(logger, taskId, attempt);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not delete the git directory of workspace {Location}: {Error}")]
    public static partial void GitDirectoryReleaseFailed(ILogger logger, string location, string error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Attempt of task {TaskKey} failed in state {State}: {Details}")]
    public static partial void AttemptFailed(ILogger logger, TaskKey taskKey, TaskState state, string details);

    [LoggerMessage(
        Level = LogLevel.Information, Message = "Attempt of task {TaskKey} stopped in state {State}, the lease is lost")]
    public static partial void AttemptLeaseLost(ILogger logger, TaskKey taskKey, TaskState state);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The findings of review run {RunId} were not recorded: {Error}")]
    public static partial void FindingsNotRecorded(ILogger logger, string runId, string error);
}
