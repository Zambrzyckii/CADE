using System.Diagnostics;
using System.Globalization;
using Cade.Application.Agents;
using Cade.Application.Outbox;
using Cade.Application.Runs;
using Cade.Application.Runs.Steps;
using Cade.Domain.Jobs;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;

namespace Cade.Application.Telemetry;

/// <summary>
/// The only code that starts a span or sets an attribute, so a reviewer finds every attribute in this one file.
/// The types of the parameters do not keep free text out.
/// RunReport and StepResult carry error texts, and OutboxAction carries a payload.
/// The methods read only ids, names and numbers from the records they get.
/// </summary>
public static class Spans
{
    public const string SourceName = "Cade";

    private static readonly ActivitySource Source = new(SourceName);

    public static string? CurrentTraceParent => Activity.Current?.Id;

    public static Activity? StartAttempt(TaskId task, int attempt, RepositoryId repository) =>
        Source.StartActivity("attempt")
            ?.SetTag("cade.task.id", task.Value)
            .SetTag("cade.task.attempt", attempt)
            .SetTag("cade.repository", repository.Value);

    public static Activity? StartStage(TaskState state)
    {
        var name = TaskStateNames.Name(state);
        return Source.StartActivity($"stage {name}")?.SetTag("cade.task.state", name);
    }

    public static Activity? StartRun(RunKind kind)
    {
        var name = RunKindNames.Name(kind);
        return Source.StartActivity($"run {name}")?.SetTag("cade.run.kind", name);
    }

    public static Activity? StartStep(IRunStep step)
    {
        var name = step.GetType().Name;
        return Source.StartActivity($"step {name}")?.SetTag("cade.step", name);
    }

    public static Activity? StartNight(DateOnly night, RepositoryId repository) =>
        Source.StartActivity("night")
            ?.SetTag("cade.night", night.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))
            .SetTag("cade.repository", repository.Value);

    /// <summary>A trace parent that is absent or cannot be read starts a trace of its own.</summary>
    public static Activity? StartDelivery(OutboxAction action)
    {
        var name = OutboxActionTypeNames.Name(action.Type);
        ActivityContext.TryParse(traceParent: action.TraceParent, traceState: null, context: out var parent);
        return Source.StartActivity($"delivery {name}", ActivityKind.Internal, parent)
            ?.SetTag("cade.delivery.type", name)
            .SetTag("cade.delivery.id", action.Id)
            .SetTag("cade.delivery.try", action.Tries + 1)
            .SetTag("cade.task.key", action.TaskKey?.Value)
            .SetTag("cade.task.attempt", action.Attempt);
    }

    /// <summary>A null state is a lost lease.</summary>
    public static void EndAttempt(Activity? span, TaskState? state)
    {
        span?.SetTag("cade.task.state", state is { } left ? TaskStateNames.Name(left) : "lease_lost");
        if (state is null)
        {
            Fail(span);
        }
    }

    public static void EndStage(Activity? span, TaskState next) =>
        span?.SetTag("cade.task.next_state", TaskStateNames.Name(next));

    /// <summary>The model is the configured one, because the model a session reports is text the sandbox printed.</summary>
    public static void EndRun(Activity? span, RunReport report, AgentProfile profile)
    {
        var telemetry = report.Record.Telemetry;
        span?.SetTag("cade.run.id", report.Record.Identity.Run.Value)
            .SetTag("cade.run.outcome", RunOutcomeNames.Name(report.Outcome))
            .SetTag("cade.run.model", profile.Model)
            .SetTag("cade.run.turns", telemetry?.Finished?.NumTurns)
            .SetTag("cade.run.tool_calls", telemetry?.ToolCalls)
            .SetTag("cade.run.cost_usd", (double?)telemetry?.Finished?.TotalCostUsd);
        if (report.Outcome.WentWrong)
        {
            Fail(span);
        }
    }

    public static void EndStep(Activity? span, StepResult result)
    {
        if (result.Outcome is { } outcome)
        {
            span?.SetTag("cade.run.outcome", RunOutcomeNames.Name(outcome));
        }
    }

    public static void EndNight(Activity? span, JobOutcome outcome)
    {
        span?.SetTag("cade.night.outcome", JobOutcomeNames.Name(outcome));
        if (outcome is JobOutcome.Failed or JobOutcome.PreflightFailed)
        {
            Fail(span);
        }
    }

    public static void EndDelivery(Activity? span) => span?.SetTag("cade.delivery.result", "done");

    public static void FailDelivery(Activity? span, TimeSpan? retryAfter)
    {
        span?.SetTag("cade.delivery.result", retryAfter is null ? "failed" : "retry");
        Fail(span);
    }

    /// <summary>A description would be the text of an exception, so the status has none.</summary>
    public static void Fail(Activity? span) => span?.SetStatus(ActivityStatusCode.Error);

    /// <summary>Adds an event to the current span, which is the agent step.</summary>
    public static void MarkEnvironmentReady() => Activity.Current?.AddEvent(new ActivityEvent("environment-ready"));

    /// <summary>Adds an event to the current span, which is the agent step.</summary>
    public static void MarkFirstOutput() => Activity.Current?.AddEvent(new ActivityEvent("first-output"));

    /// <summary>
    /// Marks the span failed when an exception leaves the work, except an OperationCanceledException while ct is cancelled.
    /// Without a cancelled token no stop caused it, so a timeout counts as a failure.
    /// The exception goes on unchanged.
    /// </summary>
    public static async Task<T> InsideAsync<T>(Activity? span, Func<Task<T>> work, CancellationToken ct)
    {
        try
        {
            return await work();
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            Fail(span);
            throw;
        }
    }
}
