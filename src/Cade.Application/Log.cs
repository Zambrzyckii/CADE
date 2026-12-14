using Cade.Application.Intake;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;
using Microsoft.Extensions.Logging;

namespace Cade.Application;

internal static partial class Log
{
    private static readonly Func<ILogger, string, int, IDisposable?> AttemptScopeDefinition =
        LoggerMessage.DefineScope<string, int>("Task {TaskId} attempt {Attempt}");

    private static readonly Func<ILogger, string, string, IDisposable?> RunScopeDefinition =
        LoggerMessage.DefineScope<string, string>("Run {RunId} task {TaskId}");

    public static IDisposable? AttemptScope(ILogger logger, string taskId, int attempt) =>
        AttemptScopeDefinition(logger, taskId, attempt);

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

    [LoggerMessage(Level = LogLevel.Information, Message = "Outbox action {Key} done")]
    public static partial void OutboxActionDone(ILogger logger, string key);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Outbox action {Key} failed on attempt {Attempt}: {Error}")]
    public static partial void OutboxActionFailed(ILogger logger, string key, int attempt, string error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Outbox action {Key} refused: {Error}")]
    public static partial void OutboxActionRefused(ILogger logger, string key, string error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not delete the git directory of workspace {Location}: {Error}")]
    public static partial void GitDirectoryReleaseFailed(ILogger logger, string location, string error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Attempt of task {TaskId} failed in state {State}: {Details}")]
    public static partial void AttemptFailed(ILogger logger, long taskId, TaskState state, string details);

    [LoggerMessage(Level = LogLevel.Information, Message = "Attempt of task {TaskId} stopped in state {State}, the lease is lost")]
    public static partial void AttemptLeaseLost(ILogger logger, long taskId, TaskState state);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not renew the lease of task {TaskId}: {Error}")]
    public static partial void LeaseRenewalFailed(ILogger logger, long taskId, string error);

    [LoggerMessage(Level = LogLevel.Information, Message = "Attempt ended in {Result}")]
    public static partial void AttemptEnded(ILogger logger, string result);

    [LoggerMessage(Level = LogLevel.Error, Message = "Queue slot {Slot} failed and goes on")]
    public static partial void QueueSlotFailed(ILogger logger, int slot, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "Task {TaskId} lost its worker and is now {State}")]
    public static partial void TaskReaped(ILogger logger, long taskId, TaskState state);

    [LoggerMessage(Level = LogLevel.Information, Message = "Startup sweep removed {Sandboxes} sandboxes and {Networks} run networks, archived {Workspaces} workspaces and removed {GitDirectories} git directories")]
    public static partial void StartupSweepFinished(ILogger logger, int sandboxes, int networks, int workspaces, int gitDirectories);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Startup sweep could not clean {Failure}")]
    public static partial void StartupSweepFailed(ILogger logger, string failure);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not remove sandbox {Sandbox} after another failure: {Error}")]
    public static partial void SandboxRemovalFailed(ILogger logger, string sandbox, string error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not remove sidecar {Sidecar}: {Error}")]
    public static partial void SidecarRemovalFailed(ILogger logger, string sidecar, string error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not remove run network {Network}: {Error}")]
    public static partial void RunNetworkRemovalFailed(ILogger logger, string network, string error);

    [LoggerMessage(Level = LogLevel.Information, Message = "Pull request {Number} of task {Task} is now {Status}")]
    public static partial void PullRequestFinished(ILogger logger, int number, string task, PullRequestStatus status);

    [LoggerMessage(Level = LogLevel.Information, Message = "Task {Task} needs a human, because its dependency {Dependency} was closed without merge")]
    public static partial void DependentNeedsHuman(ILogger logger, string task, string dependency);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not record pull request {Number} of task {Task}: {Error}")]
    public static partial void PullRequestObservationFailed(ILogger logger, int number, string task, string error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not delete the checkout of verifier run {Run}: {Error}")]
    public static partial void CheckoutDiscardFailed(ILogger logger, string run, string error);

    [LoggerMessage(Level = LogLevel.Information, Message = "Intake acts for {Login} ({Id})")]
    public static partial void IntakeActsFor(ILogger logger, string login, long id);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Intake of {Repository} failed: {Error}")]
    public static partial void IntakeRepositoryFailed(ILogger logger, string repository, string error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Intake of issue {Issue} of {Repository} failed: {Error}")]
    public static partial void IntakeIssueFailed(ILogger logger, int issue, RepositoryId repository, string error);

    [LoggerMessage(Level = LogLevel.Information, Message = "Task {Task} created from issue {Issue} of {Repository}")]
    public static partial void IssueTaskCreated(ILogger logger, string task, int issue, RepositoryId repository);

    [LoggerMessage(Level = LogLevel.Information, Message = "Issue {Issue} of {Repository} is not ready, {Problems} problems")]
    public static partial void IssueNotReady(ILogger logger, int issue, RepositoryId repository, int problems);

    [LoggerMessage(Level = LogLevel.Information, Message = "Task {Task} closed with its issue {Issue} of {Repository}")]
    public static partial void IssueTaskClosed(ILogger logger, string task, int issue, RepositoryId repository);

    [LoggerMessage(Level = LogLevel.Information, Message = "Comment {Comment} applied as {Command} to task {Task}")]
    public static partial void OwnerCommandApplied(ILogger logger, OwnerCommandKind command, string task, long comment);
}
