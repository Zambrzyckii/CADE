using System.Diagnostics;
using Cade.Adapters.OpenTelemetry.SpanExport;
using Cade.Application.Outbox;
using Cade.Application.Outbox.Dispatch;
using Cade.Application.Panel.Timelines;
using Cade.Application.Runs.Steps;
using Cade.Application.Telemetry;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;
using Cade.Domain.Tasks.Lifecycle;

namespace Cade.Tests.Application.Panel.Timelines;

public sealed class SpanKindsTests : IDisposable
{
    private readonly ActivityListener _listener = new()
    {
        ShouldListenTo = source => source.Name == Spans.SourceName,
        Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
    };

    public SpanKindsTests() => ActivitySource.AddActivityListener(_listener);

    public void Dispose() => _listener.Dispose();

    [Fact]
    public void Every_span_the_worker_starts_has_a_kind()
    {
        var repository = RepositoryId.Parse("test/sample");
        var action = new OutboxAction(
            Id: 1, TaskKey: null, Attempt: null, Seq: 0, Type: OutboxActionType.PushBranch, IdempotencyKey: "key",
            Payload: new object(), Tries: 0, MaxTries: 1, IssueKey: null, FindingKey: null);

        var attempt = Spans.StartAttempt(TaskId.Parse("t1"), 1, repository)!;
        var stage = Spans.StartStage(TaskState.Running)!;
        var run = Spans.StartRun(RunKind.Implement)!;
        var step = Spans.StartStep(new FinishCommittedStep())!;
        Spans.MarkEnvironmentReady();
        Spans.MarkFirstOutput();
        Spans.EndStep(step, StepResult.Finish(RunOutcome.SecretDetected));
        step.Dispose();
        Spans.EndRun(run, SampleRun.Report(RunOutcome.Committed, SampleRun.Agent()), SampleRun.Profile());
        run.Dispose();
        Spans.EndStage(stage, TaskState.Reviewing);
        stage.Dispose();
        attempt.Dispose();
        var night = Spans.StartNight(new DateOnly(2026, 12, 9), repository)!;
        night.Dispose();
        var delivery = Spans.StartDelivery(action)!;
        delivery.Dispose();

        Assert.Contains(SpanAttributes.Task, Read(attempt, SpanKind.Attempt).Texts);
        Assert.Contains(SpanAttributes.Attempt, Read(attempt, SpanKind.Attempt).Numbers);
        Assert.Contains(SpanAttributes.State, Read(stage, SpanKind.Stage).Texts);
        Assert.Contains(SpanAttributes.NextState, Read(stage, SpanKind.Stage).Texts);
        Assert.Contains(SpanAttributes.Outcome, Read(step, SpanKind.Step).Texts);
        Assert.Contains(SpanAttributes.Run, Read(run, SpanKind.Run).Texts);
        Assert.Equal(
            [SpanAttributes.EnvironmentReady, SpanAttributes.FirstOutput],
            Read(step, SpanKind.Step).Marks.Select(mark => mark.Name));
        Assert.Contains(SpanAttributes.Night, Read(night, SpanKind.Night).Texts);
        Assert.Contains(SpanAttributes.Repository, Read(night, SpanKind.Night).Texts);
        Read(delivery, SpanKind.Delivery);

        var starts = typeof(Spans).GetMethods().Where(method => method.Name.StartsWith("Start", StringComparison.Ordinal));
        Assert.Equal(6, starts.Count());
    }

    private static SpanRecord Read(Activity span, SpanKind expected)
    {
        var record = SpanRecords.Of(span);
        Assert.True(SpanKinds.TryOf(record.Name, out var kind, out _), record.Name);
        Assert.Equal(expected, kind);
        return record;
    }
}
