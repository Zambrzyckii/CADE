using Cade.Application.Runs;
using Cade.Application.Runs.Steps;
using Cade.Domain.Runs;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cade.Tests.Application;

public sealed class RunPipelineTests
{
    [Fact]
    public async Task Steps_run_in_order_and_stop_at_the_first_outcome()
    {
        var calls = new List<string>();
        var pipeline = new RunPipeline(
            [
                new RecordingStep("first", calls, StepResult.Continue),
                new RecordingStep("second", calls, StepResult.Finish(RunOutcome.NoChanges)),
                new RecordingStep("third", calls, StepResult.Finish(RunOutcome.PullRequestOpened)),
            ],
            NullLogger<RunPipeline>.Instance);
        var context = new RunContext(SampleRun.NewRun(), SampleRun.Prepared());

        await pipeline.RunAsync(context, CancellationToken.None);

        Assert.Equal(["first", "second"], calls);
        Assert.Equal(RunOutcome.NoChanges, context.Run.Outcome);
    }

    [Fact]
    public async Task Steps_without_an_outcome_are_a_bug()
    {
        var calls = new List<string>();
        var pipeline = new RunPipeline(
            [new RecordingStep("first", calls, StepResult.Continue), new RecordingStep("second", calls, StepResult.Continue)],
            NullLogger<RunPipeline>.Instance);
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
        var pipeline = new RunPipeline(
            [
                new CancellingStep("first", calls, cancellation),
                new RecordingStep("second", calls, StepResult.Finish(RunOutcome.PullRequestOpened)),
            ],
            NullLogger<RunPipeline>.Instance);
        var context = new RunContext(SampleRun.NewRun(), SampleRun.Prepared());

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pipeline.RunAsync(context, cancellation.Token));

        Assert.Equal(["first"], calls);
        Assert.Null(context.Run.Outcome);
    }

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
