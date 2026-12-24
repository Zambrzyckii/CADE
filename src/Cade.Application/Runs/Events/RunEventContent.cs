using Cade.Domain.Jobs;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;

namespace Cade.Application.Runs.Events;

public abstract record RunEventContent
{
    public sealed record TaskRunStarted(RunKind Kind, string Model, TaskId Task, int Attempt) : RunEventContent;

    public sealed record JobRunStarted(RunKind Kind, string Model, JobKey Job) : RunEventContent;

    public sealed record Said(string Text) : RunEventContent;

    public sealed record ToolCall(string CallId, string Tool, string Detail) : RunEventContent;

    public sealed record ToolReturn(string CallId, bool IsError) : RunEventContent;

    public sealed record Finished(RunOutcome Outcome, TimeSpan Duration, int? Turns, decimal? CostUsd) : RunEventContent;
}
