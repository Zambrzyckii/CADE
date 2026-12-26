using System.Diagnostics;
using Cade.Application.Ports;
using Cade.Application.Telemetry;
using Microsoft.Extensions.Logging;
using OpenTelemetry;

namespace Cade.Adapters.OpenTelemetry.SpanExport;

internal sealed class SpanStoreExporter(ISpanStore store, TimeProvider clock, ILogger<SpanStoreExporter> logger)
    : BaseExporter<Activity>
{
    public static readonly TimeSpan WriteLimit = TimeSpan.FromSeconds(3);
    public static readonly TimeSpan LeaveAfter = TimeSpan.FromSeconds(4);
    public static readonly TimeSpan PauseAfterFailure = TimeSpan.FromSeconds(30);

    private DateTimeOffset _pausedUntil;

    public override ExportResult Export(in Batch<Activity> batch)
    {
        if (clock.GetUtcNow() < _pausedUntil)
        {
            return ExportResult.Failure;
        }

        using var suppression = SuppressInstrumentationScope.Begin();
        if (FailureOfWrite(batch) is not { } failure)
        {
            return ExportResult.Success;
        }

        _pausedUntil = clock.GetUtcNow() + PauseAfterFailure;
        Log.SpansDropped(logger, batch.Count, failure.GetType().Name);
        return ExportResult.Failure;
    }

    private Exception? FailureOfWrite(in Batch<Activity> batch)
    {
        try
        {
            var spans = new List<SpanRecord>();
            foreach (var span in batch)
            {
                spans.Add(SpanRecords.Of(span));
            }

            var write = Task.Run(() => FailureOfStoreAsync(spans));
            return write.Wait(LeaveAfter) ? write.Result : new TimeoutException();
        }
        catch (Exception exception)
        {
            return exception;
        }
    }

    private async Task<Exception?> FailureOfStoreAsync(IReadOnlyList<SpanRecord> spans)
    {
        try
        {
            using var limit = new CancellationTokenSource(WriteLimit);
            await store.StoreAsync(spans, limit.Token);
            return null;
        }
        catch (Exception exception)
        {
            return exception;
        }
    }
}
