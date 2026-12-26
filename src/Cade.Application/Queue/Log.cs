using Cade.Domain.Tasks;
using Cade.Domain.Tasks.Lifecycle;
using Microsoft.Extensions.Logging;

namespace Cade.Application.Queue;

internal static partial class Log
{
    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not renew the lease of task {TaskKey}: {Error}")]
    public static partial void LeaseRenewalFailed(ILogger logger, TaskKey taskKey, string error);

    [LoggerMessage(Level = LogLevel.Information, Message = "Attempt ended in {Result}")]
    public static partial void AttemptEnded(ILogger logger, string result);

    [LoggerMessage(Level = LogLevel.Error, Message = "Queue slot {Slot} failed and goes on")]
    public static partial void QueueSlotFailed(ILogger logger, int slot, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "Task {TaskKey} lost its worker and is now {State}")]
    public static partial void TaskReaped(ILogger logger, TaskKey taskKey, TaskState state);

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Startup sweep removed {Sandboxes} sandboxes and {Networks} run networks, "
            + "archived {Workspaces} workspaces and removed {GitDirectories} git directories")]
    public static partial void StartupSweepFinished(
        ILogger logger, int sandboxes, int networks, int workspaces, int gitDirectories);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Startup sweep could not clean {Failure}")]
    public static partial void StartupSweepFailed(ILogger logger, string failure);
}
