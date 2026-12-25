using Cade.Application.Panel;
using Cade.Application.Runs.Events;
using Cade.Domain.Runs;

namespace Cade.Panel.Api;

internal sealed record LiveRunDto(string Id, string Kind, string Model, DateTimeOffset StartedAt)
{
    // Null for no run and for a run whose start the log does not hold, which is never a live one.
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
