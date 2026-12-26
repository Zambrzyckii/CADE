using Cade.Application.Panel.LiveView;
using Cade.Application.Runs.Events;
using Cade.Domain.Runs;

namespace Cade.Panel.Api.Runs;

internal sealed record LiveRunDto(string Id, string Kind, string Model, DateTimeOffset StartedAt)
{
    /// <summary>Null also for a run whose start the log does not hold, because such a run is never live.</summary>
    public static LiveRunDto? For(RunSummary? run) => run?.Started?.Content switch
    {
        RunEventContent.TaskRunStarted start => Of(run, start.Kind, start.Model),
        RunEventContent.JobRunStarted start => Of(run, start.Kind, start.Model),
        _ => null,
    };

    private static LiveRunDto Of(RunSummary run, RunKind kind, string model) => new(
        Id: run.Run.Value,
        Kind: RunKindNames.Name(kind),
        Model: model,
        StartedAt: run.Started!.At.ToUniversalTime());
}
