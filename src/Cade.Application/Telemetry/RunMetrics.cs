using System.Diagnostics;
using System.Diagnostics.Metrics;
using Cade.Domain.Runs;

namespace Cade.Application.Telemetry;

public static class RunMetrics
{
    public const string MeterName = "Cade";

    private static readonly Meter Meter = new(MeterName);

    /// <summary>Both instruments are of double, because the OpenTelemetry SDK never exports a decimal one.</summary>
    private static readonly Histogram<double> Duration = Meter.CreateHistogram<double>(name: "cade.run.duration", unit: "s");

    private static readonly Histogram<double> Cost = Meter.CreateHistogram<double>(
        name: "cade.run.cost", unit: "{USD}", description: null, tags: null,
        advice: new InstrumentAdvice<double> { HistogramBucketBoundaries = [0.1, 0.25, 0.5, 1, 2, 3, 5] });

    public static void Record(RunKind kind, RunOutcome outcome, TimeSpan duration, decimal? costUsd)
    {
        var tags = new TagList
        {
            { "cade.run.kind", RunKindNames.Name(kind) },
            { "cade.run.outcome", RunOutcomeNames.Name(outcome) },
        };
        Duration.Record(duration.TotalSeconds, tags);
        if (costUsd is { } cost)
        {
            Cost.Record((double)cost, tags);
        }
    }
}
