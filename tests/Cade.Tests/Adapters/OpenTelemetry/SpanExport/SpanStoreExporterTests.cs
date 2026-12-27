using System.Diagnostics;
using Cade.Adapters.OpenTelemetry.SpanExport;
using Cade.Application.Telemetry;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;
using Cade.Domain.Tasks.Lifecycle;
using OpenTelemetry;

namespace Cade.Tests.Adapters.OpenTelemetry.SpanExport;

public sealed class SpanStoreExporterTests : IDisposable
{
    private readonly ActivityListener _listener = new()
    {
        ShouldListenTo = source => source.Name == Spans.SourceName,
        Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
    };

    private readonly MovableClock _clock = new(new DateTimeOffset(2026, 12, 10, 8, 9, 10, TimeSpan.Zero));
    private readonly CapturingLogger<SpanStoreExporter> _logger = new();

    public SpanStoreExporterTests() => ActivitySource.AddActivityListener(_listener);

    public void Dispose() => _listener.Dispose();

    [Fact]
    public void A_finished_span_reaches_the_store_as_a_record()
    {
        var attempt = Spans.StartAttempt(TaskId.Parse("update-readme"), 2, RepositoryId.Parse("test/sample"))!;
        var stage = Spans.StartStage(TaskState.Running)!;
        stage.Dispose();
        attempt.Dispose();
        var store = new ScriptedSpanStore((_, _) => Task.CompletedTask);
        using var exporter = ExporterTo(store);

        var result = Export(exporter, stage, attempt);

        Assert.Equal(ExportResult.Success, result);
        var batch = Assert.Single(store.Batches);
        var child = Assert.Single(batch, record => record.SpanId == stage.SpanId.ToHexString());
        var parent = Assert.Single(batch, record => record.SpanId == attempt.SpanId.ToHexString());
        Assert.Equal("stage running", child.Name);
        Assert.Equal(parent.SpanId, child.ParentSpanId);
        Assert.Equal("running", child.Texts["cade.task.state"]);
        Assert.True(child.Duration >= TimeSpan.Zero);
        Assert.Equal(2, parent.Numbers["cade.task.attempt"]);
    }

    [Fact]
    public void A_store_that_throws_drops_the_batch()
    {
        const string token = "made-up-token";
        var store = new ScriptedSpanStore((_, _) => Task.FromException(new InvalidOperationException(token)));
        using var exporter = ExporterTo(store);

        var result = Export(exporter, EndedSpan());

        Assert.Equal(ExportResult.Failure, result);
        var line = Assert.Single(_logger.Entries);
        Assert.DoesNotContain(token, line.Message, StringComparison.Ordinal);
        Assert.Null(line.Exception);
    }

    [Fact]
    public void A_store_that_never_answers_is_left_after_the_limit()
    {
        var never = new TaskCompletionSource();
        var given = CancellationToken.None;
        var store = new ScriptedSpanStore((_, limit) =>
        {
            given = limit;
            return never.Task;
        });
        using var exporter = ExporterTo(store);
        var span = EndedSpan();

        var watch = Stopwatch.StartNew();
        var result = Export(exporter, span);

        Assert.Equal(ExportResult.Failure, result);
        Assert.True(watch.Elapsed < SpanStoreExporter.LeaveAfter + TimeSpan.FromSeconds(2), $"Export took {watch.Elapsed}.");
        Assert.True(given.IsCancellationRequested);
    }

    [Fact]
    public void A_store_that_blocks_is_left_after_the_limit()
    {
        var ct = TestContext.Current.CancellationToken;
        using var release = new ManualResetEventSlim();
        var store = new ScriptedSpanStore((_, _) =>
        {
            release.Wait(ct);
            return Task.CompletedTask;
        });
        using var exporter = ExporterTo(store);
        var span = EndedSpan();

        try
        {
            var watch = Stopwatch.StartNew();
            var result = Export(exporter, span);

            Assert.Equal(ExportResult.Failure, result);
            Assert.True(watch.Elapsed < SpanStoreExporter.LeaveAfter + TimeSpan.FromSeconds(2), $"Export took {watch.Elapsed}.");
        }
        finally
        {
            release.Set();
        }
    }

    [Fact]
    public void After_a_failed_write_the_next_batches_are_dropped_without_a_try()
    {
        var store = new ScriptedSpanStore((_, _) => Task.FromException(new InvalidOperationException("The store is away.")));
        using var exporter = ExporterTo(store);
        var span = EndedSpan();

        Export(exporter, span);
        var second = Export(exporter, span);
        var third = Export(exporter, span);
        _clock.Advance(SpanStoreExporter.PauseAfterFailure + TimeSpan.FromSeconds(1));
        Export(exporter, span);

        Assert.Equal(ExportResult.Failure, second);
        Assert.Equal(ExportResult.Failure, third);
        Assert.Equal(2, store.Batches.Count);
    }

    private static Activity EndedSpan()
    {
        var span = Spans.StartStage(TaskState.Running)!;
        span.Dispose();
        return span;
    }

    private static ExportResult Export(SpanStoreExporter exporter, params Activity[] spans) =>
        exporter.Export(new Batch<Activity>(spans, spans.Length));

    private SpanStoreExporter ExporterTo(ScriptedSpanStore store) => new(store, _clock, _logger);
}
