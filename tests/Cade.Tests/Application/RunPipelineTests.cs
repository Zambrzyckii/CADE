using Cade.Application.Runs;
using Cade.Application.Runs.Steps;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cade.Tests.Application;

public sealed class RunPipelineTests
{
    [Fact]
    public async Task Steps_run_in_order_and_stop_at_the_first_outcome()
    {
        var calls = new List<string>();
        var pipeline = PipelineOf(
            RunKind.Implement,
            new RecordingStep("first", calls, StepResult.Continue),
            new RecordingStep("second", calls, StepResult.Finish(RunOutcome.NoChanges)),
            new RecordingStep("third", calls, StepResult.Finish(RunOutcome.Committed)));
        var context = new RunContext(SampleRun.NewRun(), SampleRun.Prepared());

        await pipeline.RunAsync(context, CancellationToken.None);

        Assert.Equal(["first", "second"], calls);
        Assert.Equal(RunOutcome.NoChanges, context.Run.Outcome);
    }

    [Fact]
    public async Task Steps_without_an_outcome_are_a_bug()
    {
        var calls = new List<string>();
        var pipeline = PipelineOf(
            RunKind.Implement,
            new RecordingStep("first", calls, StepResult.Continue),
            new RecordingStep("second", calls, StepResult.Continue));
        var context = new RunContext(SampleRun.NewRun(), SampleRun.Prepared());

        await Assert.ThrowsAsync<InvalidOperationException>(() => pipeline.RunAsync(context, CancellationToken.None));

        Assert.Equal(["first", "second"], calls);
        Assert.Null(context.Run.Outcome);
    }

    [Fact]
    public async Task Cancelled_token_stops_before_the_next_step()
    {
        using var cancellation = new CancellationTokenSource();
        var calls = new List<string>();
        var pipeline = PipelineOf(
            RunKind.Implement,
            new CancellingStep("first", calls, cancellation),
            new RecordingStep("second", calls, StepResult.Finish(RunOutcome.Committed)));
        var context = new RunContext(SampleRun.NewRun(), SampleRun.Prepared());

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pipeline.RunAsync(context, cancellation.Token));

        Assert.Equal(["first"], calls);
        Assert.Null(context.Run.Outcome);
    }

    [Fact]
    public async Task Steps_of_the_run_kind_run_in_order()
    {
        var calls = new List<string>();
        var pipeline = new RunPipeline(
            [
                new RunStepList(RunKind.Implement, [new RecordingStep("implement", calls, StepResult.Finish(RunOutcome.Committed))]),
                new RunStepList(
                    RunKind.Fix,
                    [
                        new RecordingStep("fix first", calls, StepResult.Continue),
                        new RecordingStep("fix second", calls, StepResult.Finish(RunOutcome.NoChanges)),
                    ]),
            ],
            NullLogger<RunPipeline>.Instance);
        var context = new RunContext(NewRun(RunKind.Fix), SampleRun.Prepared());

        await pipeline.RunAsync(context, CancellationToken.None);

        Assert.Equal(["fix first", "fix second"], calls);
        Assert.Equal(RunOutcome.NoChanges, context.Run.Outcome);
    }

    [Fact]
    public async Task Missing_step_list_throws()
    {
        var calls = new List<string>();
        var pipeline = PipelineOf(RunKind.Implement, new RecordingStep("implement", calls, StepResult.Finish(RunOutcome.Committed)));
        var context = new RunContext(NewRun(RunKind.Fix), SampleRun.Prepared());

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => pipeline.RunAsync(context, CancellationToken.None));

        Assert.Equal("No step list is registered for run kind Fix.", error.Message);
        Assert.Empty(calls);
        Assert.Null(context.Run.Outcome);
    }

    private static RunPipeline PipelineOf(RunKind kind, params IRunStep[] steps) =>
        new([new RunStepList(kind, steps)], NullLogger<RunPipeline>.Instance);

    private static Run NewRun(RunKind kind) => Run.Start(
        kind, SampleRun.Task(), RepositoryId.Parse("acme/widgets"), BranchName.Parse("main"), DateTimeOffset.UnixEpoch);

    private sealed class CancellingStep(string name, List<string> calls, CancellationTokenSource cancellation) : IRunStep
    {
        public async Task<StepResult> ExecuteAsync(RunContext context, CancellationToken ct)
        {
            calls.Add(name);
            await cancellation.CancelAsync();
            return StepResult.Continue;
        }
    }

    private sealed class RecordingStep(string name, List<string> calls, StepResult result) : IRunStep
    {
        public Task<StepResult> ExecuteAsync(RunContext context, CancellationToken ct)
        {
            calls.Add(name);
            return Task.FromResult(result);
        }
    }
}
