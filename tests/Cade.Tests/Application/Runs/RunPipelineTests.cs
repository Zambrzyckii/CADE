using System.Runtime.Versioning;
using Cade.Application.Runs;
using Cade.Application.Runs.Kinds;
using Cade.Application.Runs.Steps;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cade.Tests.Application.Runs;

[SupportedOSPlatform("linux")]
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
        var context = new RunContext(
            Run: SampleRun.NewRun(),
            Prepared: SampleRun.Prepared(),
            Request: SampleRun.Request(),
            Profile: SampleRun.Profile(),
            Shape: StubRunKind.ShapeOf(RunKind.Implement),
            Events: SampleRun.Events());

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
        var context = new RunContext(
            Run: SampleRun.NewRun(),
            Prepared: SampleRun.Prepared(),
            Request: SampleRun.Request(),
            Profile: SampleRun.Profile(),
            Shape: StubRunKind.ShapeOf(RunKind.Implement),
            Events: SampleRun.Events());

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
        var context = new RunContext(
            Run: SampleRun.NewRun(),
            Prepared: SampleRun.Prepared(),
            Request: SampleRun.Request(),
            Profile: SampleRun.Profile(),
            Shape: StubRunKind.ShapeOf(RunKind.Implement),
            Events: SampleRun.Events());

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
                new StubRunKind(
                    RunKind.Implement, [new RecordingStep("implement", calls, StepResult.Finish(RunOutcome.Committed))]),
                new StubRunKind(
                    RunKind.Fix,
                    [
                        new RecordingStep("fix first", calls, StepResult.Continue),
                        new RecordingStep("fix second", calls, StepResult.Finish(RunOutcome.NoChanges)),
                    ]),
            ],
            NullLogger<RunPipeline>.Instance);
        var context = new RunContext(
            Run: NewRun(RunKind.Fix),
            Prepared: SampleRun.Prepared(),
            Request: SampleRun.Request(RunKind.Fix),
            Profile: SampleRun.Profile(),
            Shape: StubRunKind.ShapeOf(RunKind.Fix),
            Events: SampleRun.Events());

        await pipeline.RunAsync(context, CancellationToken.None);

        Assert.Equal(["fix first", "fix second"], calls);
        Assert.Equal(RunOutcome.NoChanges, context.Run.Outcome);
    }

    [Fact]
    public async Task Missing_step_list_throws()
    {
        var calls = new List<string>();
        var pipeline = PipelineOf(
            RunKind.Implement, new RecordingStep("implement", calls, StepResult.Finish(RunOutcome.Committed)));
        var context = new RunContext(
            Run: NewRun(RunKind.Fix),
            Prepared: SampleRun.Prepared(),
            Request: SampleRun.Request(RunKind.Fix),
            Profile: SampleRun.Profile(),
            Shape: StubRunKind.ShapeOf(RunKind.Fix),
            Events: SampleRun.Events());

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => pipeline.RunAsync(context, CancellationToken.None));

        Assert.Equal("No run kind definition is registered for FixRequest.", error.Message);
        Assert.Empty(calls);
        Assert.Null(context.Run.Outcome);
    }

    [Fact]
    public async Task Fix_and_review_lists_are_registered()
    {
        await using var scenario = RunScenario.InProcess();

        var lists = scenario.Services.GetServices<RunKindDefinition>().ToDictionary(list => list.Kind);

        Assert.Equal(
            [
                typeof(CreateWorkspaceStep), typeof(RunAgentStep), typeof(KeepDocumentStep), typeof(CommitChangesStep),
                typeof(ScanCommitStep), typeof(FinishCommittedStep)
            ],
            lists[RunKind.Fix].Steps.Select(step => step.GetType()));
        Assert.Equal([typeof(AnswerStep)], lists[RunKind.Review].Steps.Select(step => step.GetType()));
        Assert.Equal(6, lists.Count);
    }

    [Fact]
    public async Task Only_implement_and_fix_lists_keep_a_document()
    {
        await using var scenario = RunScenario.InProcess();

        var lists = scenario.Services.GetServices<RunKindDefinition>()
            .ToDictionary(list => list.Kind, list => list.Steps.Select(step => step.GetType()).ToList());

        var keeping = lists.Keys.Where(kind => lists[kind].Contains(typeof(KeepDocumentStep))).Order().ToList();
        Assert.Equal([RunKind.Implement, RunKind.Fix], keeping);
        foreach (var kind in keeping)
        {
            Assert.Single(lists[kind], step => step == typeof(KeepDocumentStep));
            Assert.Equal(
                [typeof(RunAgentStep), typeof(KeepDocumentStep), typeof(CommitChangesStep)],
                lists[kind].SkipWhile(step => step != typeof(RunAgentStep)).Take(3));
        }
    }

    [Theory]
    [InlineData(RunKind.Plan)]
    [InlineData(RunKind.Sweep)]
    [InlineData(RunKind.Triage)]
    public async Task Read_only_kind_list_has_no_commit_scan_or_push_step(RunKind kind)
    {
        await using var scenario = RunScenario.InProcess();

        var definition = scenario.Services.GetServices<RunKindDefinition>().Single(registered => registered.Kind == kind);

        Assert.NotEmpty(definition.Steps);
        Assert.DoesNotContain(definition.Steps, step => step is CommitChangesStep or ScanCommitStep or FinishCommittedStep);
        Assert.False(definition.Shape.Sidecars);
    }

    private static RunPipeline PipelineOf(RunKind kind, params IRunStep[] steps) =>
        new([new StubRunKind(kind, steps)], NullLogger<RunPipeline>.Instance);

    private static Run NewRun(RunKind kind) => Run.Start(
        kind, SampleRun.Task(), RepositoryId.Parse("acme/widgets"), BranchName.Parse("main"), DateTimeOffset.UnixEpoch);
}
