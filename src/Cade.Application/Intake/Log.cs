using Cade.Application.Intake.Commands;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks.Lifecycle;
using Microsoft.Extensions.Logging;

namespace Cade.Application.Intake;

internal static partial class Log
{
    [LoggerMessage(Level = LogLevel.Information, Message = "Intake acts for {Login} ({Id})")]
    public static partial void IntakeActsFor(ILogger logger, string login, long id);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Intake of {Repository} failed: {Error}")]
    public static partial void IntakeRepositoryFailed(ILogger logger, string repository, string error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Intake of {Repository} skipped, harness file problem: {Error}")]
    public static partial void IntakeHarnessBroken(ILogger logger, RepositoryId repository, string error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Intake of issue {Issue} of {Repository} failed: {Error}")]
    public static partial void IntakeIssueFailed(ILogger logger, int issue, RepositoryId repository, string error);

    [LoggerMessage(Level = LogLevel.Information, Message = "Task {Task} created from issue {Issue} of {Repository}")]
    public static partial void IssueTaskCreated(ILogger logger, string task, int issue, RepositoryId repository);

    [LoggerMessage(Level = LogLevel.Information, Message = "Issue {Issue} of {Repository} is not ready, {Problems} problems")]
    public static partial void IssueNotReady(ILogger logger, int issue, RepositoryId repository, int problems);

    [LoggerMessage(Level = LogLevel.Information, Message = "Task {Task} closed with its issue {Issue} of {Repository}")]
    public static partial void IssueTaskClosed(ILogger logger, string task, int issue, RepositoryId repository);

    [LoggerMessage(Level = LogLevel.Information, Message = "Finding {Finding} accepted with issue {Issue} of {Repository}")]
    public static partial void FilingAccepted(ILogger logger, long finding, int issue, RepositoryId repository);

    [LoggerMessage(Level = LogLevel.Information, Message = "Finding {Finding} rejected with issue {Issue} of {Repository}")]
    public static partial void FilingRejected(ILogger logger, long finding, int issue, RepositoryId repository);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The proposed issues of {Repository} could not be listed: {Error}")]
    public static partial void ProposedIssuesNotListed(ILogger logger, RepositoryId repository, string error);

    [LoggerMessage(Level = LogLevel.Information, Message = "Comment {Comment} applied as {Command} to task {Task}")]
    public static partial void OwnerCommandApplied(ILogger logger, OwnerCommandKind command, string task, long comment);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Task {Task} is now {State}, so its outbox actions were not written")]
    public static partial void OutboxWriteSkipped(ILogger logger, string task, TaskState state);
}
