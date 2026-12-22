using Cade.Domain.Jobs;
using Cade.Domain.Repositories;
using Microsoft.Extensions.Logging;

namespace Cade.Application.Night;

internal static partial class Log
{
    [LoggerMessage(Level = LogLevel.Information, Message = "Night {Night:yyyy-MM-dd} of {Repository} started")]
    public static partial void NightStarted(ILogger logger, DateOnly night, RepositoryId repository);

    [LoggerMessage(Level = LogLevel.Information, Message = "Night {Night:yyyy-MM-dd} of {Repository} ended {Outcome}")]
    public static partial void NightEnded(ILogger logger, DateOnly night, RepositoryId repository, JobOutcome outcome);

    [LoggerMessage(
        Level = LogLevel.Information, Message = "Night {Night:yyyy-MM-dd} of {Repository} ended {Outcome}: {Reason}")]
    public static partial void NightEndedWithReason(
        ILogger logger, DateOnly night, RepositoryId repository, JobOutcome outcome, string reason);

    [LoggerMessage(
        Level = LogLevel.Warning, Message = "Night {Night:yyyy-MM-dd} of {Repository} was interrupted and ended failed")]
    public static partial void NightInterrupted(ILogger logger, DateOnly night, RepositoryId repository);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Night {Night:yyyy-MM-dd} of {Repository} failed: {Details}")]
    public static partial void NightFailed(ILogger logger, DateOnly night, string repository, string details);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "The cost of the {RunKind} of job {Job} could not be recorded, so its budget stays: {Details}")]
    public static partial void RunCostNotRecorded(ILogger logger, string runKind, JobKey job, string details);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The waiting findings of job {Job} could not be counted: {Details}")]
    public static partial void WaitingFindingsNotCounted(ILogger logger, JobKey job, string details);

    [LoggerMessage(Level = LogLevel.Information, Message = "Sweep run {RunId} left {Findings} findings")]
    public static partial void SweepFindingsRecorded(ILogger logger, string runId, int findings);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The findings file of sweep run {RunId} was not read whole: {Problems}")]
    public static partial void SweepFindingsIncomplete(ILogger logger, string runId, string problems);

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Triage run {RunId} judged {Judged} findings and filed {Filed}, {Waiting} wait for a later night")]
    public static partial void TriageApplied(ILogger logger, string runId, int judged, int filed, int waiting);
}
