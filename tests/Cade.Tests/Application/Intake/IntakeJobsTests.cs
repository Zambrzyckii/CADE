using Cade.Application.Intake;
using Cade.Application.Intake.Failures;
using Cade.Application.Intake.Labels;
using Cade.Application.Outbox.Comments;
using Cade.Application.Outbox.Issues;
using Cade.Application.Outbox.Labels;
using Cade.Application.Ports;
using Cade.Domain.Harness;
using Cade.Domain.Issues;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;
using Cade.Domain.Secrets;
using Cade.Domain.Tasks;
using Cade.Domain.Tasks.Lifecycle;
using Cade.Tests.Application.Intake.IntakeJobs;
using Microsoft.Extensions.Logging;

namespace Cade.Tests.Application.Intake;

public sealed class IntakeJobsTests
{
    internal const string Token = "intake-test-token";

    private static readonly RepositoryId Repository = RepositoryId.Parse("test/sample");
    private static readonly DateTimeOffset Since = new(2026, 12, 14, 10, 0, 0, TimeSpan.Zero);
    private static readonly HostUser Owner = new(1, "owner");
    private static readonly SecretSet Loaded = new([new Secret(SecretKey.Parse("INTAKE_TEST_TOKEN"), Token)]);

    private readonly CapturingLogger<IssuePoller> _logger = new();
    private readonly RecordingLedger _ledger = new();
    private readonly RecordingOutbox _outbox = new();
    private readonly RecordingQueue _queue = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task One_failing_issue_does_not_stop_the_others()
    {
        _ledger.FailingIssue = 5;

        var counts = await Ingest().IngestAsync(
            Repository, BranchName.Parse("main"), [Issue(5), Issue(6)], [], Owner, Loaded, Ct);

        Assert.Equal((2, 1, 0), counts);
        Assert.Equal("sample-issue-6", Assert.Single(_queue.Enqueued).Spec.Id.Value);
        var failure = Assert.Single(_logger.Entries, entry => entry.Level == LogLevel.Warning);
        Assert.Equal("Intake of issue 5 of test/sample failed: issue 5 broke with ***", failure.Message);
    }

    [Fact]
    public async Task Broken_harness_skips_ingest_of_the_repository()
    {
        var harness = new UnreadableHarness(project: ProjectName.Parse("sample"), problem: $"policy.json broke with {Token}");
        var ingest = new IssueIngest(harness, Preflight(harness), _queue, _ledger, _outbox, _logger);

        var counts = await ingest.IngestAsync(Repository, BranchName.Parse("main"), [Issue(5)], [], Owner, Loaded, Ct);

        Assert.Equal((0, 0, 0), counts);
        Assert.Empty(_queue.Enqueued);
        Assert.Empty(_ledger.Recorded);
        Assert.Empty(_outbox.IssueActions);
        var entry = Assert.Single(_logger.Entries);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Equal("Intake of test/sample skipped, harness file problem: policy.json broke with ***", entry.Message);
    }

    [Fact]
    public async Task FailureReports_posts_once_per_waiting_period()
    {
        var reports = new FailureReports(new NoEvidence(), _outbox, _logger);
        var waiting = TaskIn(5, TaskState.NeedsHuman) with { StateReason = "checks failed" };

        await reports.WriteAsync(Repository, [waiting, TaskIn(6, TaskState.Queued)], Loaded, Ct);
        await reports.WriteAsync(Repository, [waiting with { FailureReported = true }], Loaded, Ct);
        await reports.WriteAsync(Repository, [waiting with { StateSince = Since.AddHours(1) }], Loaded, Ct);

        Assert.Equal(2, _outbox.TaskWrites.Count);
        var first = _outbox.TaskWrites[0];
        Assert.Equal((waiting.Key, 1, TaskState.NeedsHuman), (first.Task, first.Attempt, first.Expected));
        var comment = Assert.IsType<PostCommentPayload>(first.Actions[0].Payload);
        Assert.Equal(IssueTarget.Issue(5), comment.Target);
        Assert.Contains("```text\nchecks failed\n```", comment.Body);
        var label = Assert.IsType<AddLabelsPayload>(first.Actions[1].Payload);
        Assert.Equal([WritableLabel.AwaitingOwner], label.Labels);
        var epoch = Since.ToUnixTimeSeconds();
        Assert.Equal(
            [$"failure-report-{epoch}", $"failure-report-{epoch}"], first.Actions.Select(action => action.Purpose.Value));
        Assert.Equal(
            [$"failure-report-{epoch + 3600}", $"failure-report-{epoch + 3600}"],
            _outbox.TaskWrites[1].Actions.Select(action => action.Purpose.Value));
    }

    [Fact]
    public async Task LabelRepairs_restores_awaiting_owner()
    {
        var repairs = new LabelRepairs(new FailureReports(new NoEvidence(), _outbox, _logger), _logger);
        var task = TaskIn(5, TaskState.AwaitingAnswer);

        await repairs.WriteAsync(Repository, [task], [Issue(5)], Loaded, Ct);

        var write = Assert.Single(_outbox.TaskWrites);
        Assert.Equal((task.Key, 1, TaskState.AwaitingAnswer), (write.Task, write.Attempt, write.Expected));
        var action = Assert.Single(write.Actions);
        var payload = Assert.IsType<AddLabelsPayload>(action.Payload);
        Assert.Equal(IssueTarget.Issue(5), payload.Target);
        Assert.Equal([WritableLabel.AwaitingOwner], payload.Labels);
        Assert.Equal($"restore-{Since.ToUnixTimeSeconds()}", action.Purpose.Value);
    }

    private IssueIngest Ingest()
    {
        var harness = new SampleHarness();
        return new IssueIngest(harness, Preflight(harness), _queue, _ledger, _outbox, _logger);
    }

    private static HarnessPreflight Preflight(IHarness harness) =>
        new(
            harness,
            [
                new StubRunKind(RunKind.Implement, []), new StubRunKind(RunKind.Fix, []), new StubRunKind(RunKind.Review, []),
                new StubRunKind(RunKind.Plan, []), new StubRunKind(RunKind.Sweep, []), new StubRunKind(RunKind.Triage, []),
            ]);

    private static IssueSnapshot Issue(int number) =>
        new(
            Number: number,
            Title: "Add the sample feature",
            Body: "## Goal\nChange it.\n\n## Acceptance criteria\n- Done.\n\n## Kind\nchore\n",
            State: IssueState.Open,
            Author: Owner,
            Labels: [AgentLabels.Start],
            IsPullRequest: false);

    private static IssueTask TaskIn(int number, TaskState state) =>
        new(
            Key: new TaskKey(40 + number),
            Id: IssueTaskIds.For("sample", number),
            IssueKey: new IssueKey(100 + number),
            Issue: new IssueNumber(number),
            State: state,
            Attempt: 1,
            StateSince: Since,
            StateReason: null,
            PullRequest: null,
            FailureReported: false);
}
