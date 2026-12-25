using Cade.Application.Delivery.ExternalReview;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.PullRequests;
using Cade.Domain.Tasks.Lifecycle;
using Microsoft.Extensions.Logging;

namespace Cade.Application.Delivery;

internal static partial class Log
{
    [LoggerMessage(Level = LogLevel.Information, Message = "Pull request {Number} of task {Task} is now {State}")]
    public static partial void PullRequestFinished(ILogger logger, int number, string task, PullRequestState state);

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Task {Task} needs a human, because its dependency {Dependency} was closed without merge")]
    public static partial void DependentNeedsHuman(ILogger logger, string task, string dependency);

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Every child of epic {Repository}#{Issue} is merged, so its issue will be closed")]
    public static partial void EpicMerged(ILogger logger, RepositoryId repository, int issue);

    [LoggerMessage(
        Level = LogLevel.Information, Message = "Task {Task} of epic {Repository}#{Issue} was closed without merge")]
    public static partial void EpicChildClosed(ILogger logger, string task, RepositoryId repository, int issue);

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "{Count} issues of the split of epic {Repository}#{Issue} are not confirmed as opened")]
    public static partial void EpicChildrenUnopened(ILogger logger, int count, RepositoryId repository, int issue);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not observe the epics: {Error}")]
    public static partial void EpicObservationFailed(ILogger logger, string error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not record pull request {Number} of task {Task}: {Error}")]
    public static partial void PullRequestObservationFailed(ILogger logger, int number, string task, string error);

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Read {Texts} external review texts on pull request {Number} of task {Task}, result {Result}")]
    public static partial void ReviewWindowRead(ILogger logger, int number, string task, int texts, ReviewRoundResult result);

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Left the external review of pull request {Number} of task {Task} unread, because a /fix of the owner waits")]
    public static partial void ReviewWindowLeft(ILogger logger, int number, string task);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Could not read the external review of pull request {Number} of task {Task}: {Error}")]
    public static partial void ReviewRoundFailed(ILogger logger, int number, string task, string error);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Task {Task} is now {State}, so its outbox actions were not written")]
    public static partial void OutboxWriteSkipped(ILogger logger, string task, TaskState state);
}
