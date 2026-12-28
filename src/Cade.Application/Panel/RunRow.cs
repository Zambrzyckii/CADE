using Cade.Application.Verification;
using Cade.Domain.Jobs;
using Cade.Domain.Repositories;
using Cade.Domain.Reviews;
using Cade.Domain.Runs;
using Cade.Domain.Runs.AgentDocuments;
using Cade.Domain.Tasks;

namespace Cade.Application.Panel;

// The members of the task are null for the run of a job, and Job is null for the run of a task.
public sealed record RunRow(
    RunId Id, RunKind Kind, TaskKey? Task, TaskId? TaskId, string? TaskTitle, IssueNumber? Issue, RepositoryId? Repository,
    int? Attempt, JobKey? Job, string Model, DateTimeOffset StartedAt, TimeSpan Duration, RunOutcome Outcome, string? Error,
    decimal? CostUsd, int? Turns, int ToolCalls, string RecordPath, VerificationReport? Verification, DateTimeOffset? VerifiedAt,
    ReviewVerdict? Verdict, string? Question, DateTimeOffset? AskedAt, bool HasSplit,
    AgentDocumentOutcome? Document);
