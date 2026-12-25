using Cade.Application.Intake;
using Cade.Application.Intake.Commands;
using Cade.Application.Intake.Failures;
using Cade.Application.Intake.FiledIssues;
using Cade.Application.Intake.Labels;
using Cade.Application.Intake.PostedComments;
using Cade.Application.Outbox;
using Cade.Application.Outbox.Comments;
using Cade.Application.Outbox.Dispatch;
using Cade.Application.Outbox.Issues;
using Cade.Application.Outbox.Labels;
using Cade.Application.Policy;
using Cade.Application.Ports;
using Cade.Application.Ports.Runs;
using Cade.Application.Ports.Tasks;
using Cade.Application.Prompts;
using Cade.Application.Queue;
using Cade.Application.Queue.Leases;
using Cade.Application.Queue.Recovery;
using Cade.Application.Sandbox.Mounts;
using Cade.Application.Verification;
using Cade.Domain.Errors;
using Cade.Domain.Findings;
using Cade.Domain.Findings.Triage;
using Cade.Domain.Harness;
using Cade.Domain.Issues;
using Cade.Domain.Planning;
using Cade.Domain.Repositories;
using Cade.Domain.Reviews;
using Cade.Domain.Runs;
using Cade.Domain.Secrets;
using Cade.Domain.Tasks;
using Cade.Domain.Tasks.Lifecycle;
using Cade.Domain.Workspaces;
using Microsoft.Extensions.Logging;

namespace Cade.Tests.Application.Intake;

public sealed class IntakeJobsTests
{
    private const string Token = "intake-test-token";

    private static readonly RepositoryId Repository = RepositoryId.Parse("test/sample");
    private static readonly DateTimeOffset Since = new(2026, 12, 14, 10, 0, 0, TimeSpan.Zero);
    private static readonly HostUser Owner = new(1, "owner");
    private static readonly SecretSet Loaded = new([new Secret(SecretKey.Parse("INTAKE_TEST_TOKEN"), Token)]);

    private readonly CapturingLogger<IssuePoller> _logger = new();
    private readonly FakeRepositoryHost _host = new("unused");
    private readonly RecordingLedger _ledger = new();
    private readonly RecordingOutbox _outbox = new();
    private readonly RecordingQueue _queue = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task IssueIngest_enqueues_a_ready_issue()
    {
        var counts = await Ingest().IngestAsync(Repository, BranchName.Parse("main"), [Issue(5)], [], Owner, Loaded, Ct);

        Assert.Equal((1, 1, 0), counts);
        var task = Assert.Single(_queue.Enqueued);
        Assert.Equal("sample-issue-5", task.Spec.Id.Value);
        Assert.Equal("test/sample#5", task.ExternalId);
        Assert.Equal([5], _ledger.Recorded);
        Assert.Empty(_outbox.IssueActions);
        Assert.Contains(_logger.Entries, entry => entry.Message == "Task sample-issue-5 created from issue 5 of test/sample");
    }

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
    public async Task Missing_project_still_comments_on_the_issue()
    {
        var harness = new UnreadableHarness(
            project: null, problem: "Repository 'test/sample' has no project in harness/projects.json.");
        var ingest = new IssueIngest(harness, Preflight(harness), _queue, _ledger, _outbox, _logger);

        var counts = await ingest.IngestAsync(Repository, BranchName.Parse("main"), [Issue(5)], [], Owner, Loaded, Ct);

        Assert.Equal((1, 0, 1), counts);
        Assert.Empty(_queue.Enqueued);
        var action = Assert.Single(_outbox.IssueActions);
        Assert.Equal("no-project", action.Purpose.Value);
        var comment = Assert.IsType<PostCommentPayload>(action.Payload);
        Assert.Equal(IssueTarget.Issue(5), comment.Target);
        Assert.Equal(ReadinessComment.NoProject, comment.Body);
        Assert.DoesNotContain(_logger.Entries, entry => entry.Level == LogLevel.Warning);
    }

    [Fact]
    public async Task OwnerCommands_applies_a_retry()
    {
        var task = TaskIn(5, TaskState.NeedsHuman);
        _host.AddComment(5, new IssueCommentSnapshot(12, Owner, "/retry use the new API", Since.AddMinutes(5)));

        await Commands().ApplyAsync(Repository, [task], Owner, Loaded, Ct);

        Assert.Equal(Since.AddMinutes(-1), _host.LastCommentsSince);
        var applied = Assert.Single(_ledger.Commands);
        Assert.Equal(OwnerCommandKind.Retry, applied.Command.Kind);
        Assert.Equal("use the new API", applied.Command.Text);
        Assert.Equal(task.Key, applied.Command.TaskKey);
        Assert.Equal(SpecAppendix.ForRetry("use the new API", 12), applied.Appendix);
        Assert.Equal(["command-12", "command-12"], applied.Actions.Select(action => action.Purpose.Value));
        var removal = Assert.IsType<RemoveLabelsPayload>(applied.Actions[0].Payload);
        Assert.Equal([WritableLabel.AwaitingOwner], removal.Labels);
        var reply = Assert.IsType<PostCommentPayload>(applied.Actions[1].Payload);
        Assert.Equal(IssueTarget.Issue(5), reply.Target);
        Assert.Equal(CommandReplies.RetryTaken, reply.Body);
        Assert.Contains(_logger.Entries, entry => entry.Message == "Comment 12 applied as Retry to task sample-issue-5");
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

    [Fact]
    public async Task IssueClosures_closes_the_task_of_a_closed_issue()
    {
        var task = TaskIn(5, TaskState.NeedsHuman);
        _host.AddIssue(Issue(5));
        _host.SetIssueState(5, IssueState.Closed);

        var closed = await new IssueClosures(_host, _ledger, _logger).CloseAsync(Repository, [task], [], Loaded, Ct);

        Assert.Equal([task.Key], closed);
        Assert.Equal([task.Key], _ledger.Closed);
        Assert.Contains(_logger.Entries, entry => entry.Message == "Task sample-issue-5 closed with its issue 5 of test/sample");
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

    private OwnerCommands Commands() =>
        new(_host, _ledger, _outbox, new FailureReports(new NoEvidence(), _outbox, _logger), _logger);

    private sealed record TaskWrite(TaskKey Task, int Attempt, TaskState Expected, IReadOnlyList<PurposedOutboxAction> Actions);

    private sealed record AppliedCommand(OwnerCommand Command, string Appendix, IReadOnlyList<PurposedOutboxAction> Actions);

    private sealed class RecordingLedger : IIssueLedger
    {
        public int? FailingIssue { get; set; }

        public List<int> Recorded { get; } = [];

        public List<TaskKey> Closed { get; } = [];

        public List<AppliedCommand> Commands { get; } = [];

        public Task<IReadOnlyList<IssueTask>> IssueTasksAsync(RepositoryId repository, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<IssueKey> RecordIssueAsync(RepositoryId repository, IssueNumber number, CancellationToken ct)
        {
            if (number.Value == FailingIssue)
            {
                return Task.FromException<IssueKey>(
                    new InvalidOperationException($"issue {number.Value} broke with {Token}"));
            }

            Recorded.Add(number.Value);
            return Task.FromResult(new IssueKey(100 + number.Value));
        }

        public Task<TransitionResult> CloseAsync(TaskKey task, CancellationToken ct)
        {
            Closed.Add(task);
            return Task.FromResult<TransitionResult>(
                new TransitionResult.Applied(From: TaskState.NeedsHuman, To: TaskState.Closed));
        }

        public Task<IReadOnlyList<FiledIssue>> FiledIssuesAsync(RepositoryId repository, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<FindingDecisionResult> AcceptFindingAsync(FindingKey finding, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<FindingDecisionResult> RejectFindingAsync(FindingKey finding, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<SplitProposal?> OpenSplitAsync(TaskKey task, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<TransitionResult> ApplyCommandAsync(
            OwnerCommand command, string appendix, IReadOnlyList<PurposedOutboxAction> actions, CancellationToken ct)
        {
            Commands.Add(new AppliedCommand(command, appendix, actions));
            return Task.FromResult<TransitionResult>(
                new TransitionResult.Applied(From: TaskState.NeedsHuman, To: TaskState.Queued));
        }
    }

    private sealed class RecordingOutbox : IOutboxStore
    {
        public List<PurposedOutboxAction> IssueActions { get; } = [];

        public List<TaskWrite> TaskWrites { get; } = [];

        public Task<int> EnqueueForIssueAsync(IssueKey issue, IReadOnlyList<PurposedOutboxAction> actions, CancellationToken ct)
        {
            IssueActions.AddRange(actions);
            return Task.FromResult(actions.Count);
        }

        public Task<OutboxWriteResult> EnqueueForTaskAsync(
            TaskKey task, int attempt, TaskState expected, IReadOnlyList<PurposedOutboxAction> actions, CancellationToken ct)
        {
            TaskWrites.Add(new TaskWrite(task, attempt, expected, actions));
            return Task.FromResult<OutboxWriteResult>(new OutboxWriteResult.Written(actions.Count));
        }

        public Task<IOutboxClaim?> ClaimNextAsync(CancellationToken ct) => throw new NotSupportedException();

        public Task<IReadOnlyDictionary<string, OutboxResult>> ResultsOfAsync(
            IReadOnlyList<string> keys, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<WorkspaceLocation>> WorkspacesInUseAsync(CancellationToken ct) =>
            throw new NotSupportedException();
    }

    private sealed class RecordingQueue : ITaskQueue
    {
        public List<NewTask> Enqueued { get; } = [];

        public Task<EnqueueResult> EnqueueAsync(NewTask task, CancellationToken ct)
        {
            Enqueued.Add(task);
            return Task.FromResult(new EnqueueResult(Key: new TaskKey(Enqueued.Count), Created: true, State: TaskState.Queued));
        }

        public Task<Claim?> ClaimAsync(string holder, TimeSpan duration, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task RenewAsync(Lease lease, TimeSpan duration, CancellationToken ct) => throw new NotSupportedException();

        public Task TransitionAsync(
            Lease lease, TaskState from, TaskState to, string? reason, IReadOnlyList<NewOutboxAction> actions,
            CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<TaskState> RequeueAsync(
            Lease lease, TaskState from, string reason, TimeSpan delay, bool spendsAttempt, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<ReapedTask>> ReapAsync(CancellationToken ct) => throw new NotSupportedException();

        public Task<TransitionResult> RetryAsync(TaskId task, CancellationToken ct) => throw new NotSupportedException();

        public Task DeliverAsync(
            Lease lease, MergeProposal? proposal, IReadOnlyList<NewOutboxAction> actions, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task ProposeSplitAsync(
            Lease lease, SplitDecision split, string reason, IReadOnlyList<NewOutboxAction> actions, CancellationToken ct) =>
            throw new NotSupportedException();
    }

    private sealed class SampleHarness : IHarness
    {
        public HarnessLocation Location => throw new NotSupportedException();

        public ProjectName? ProjectOf(RepositoryId repository) => ProjectName.Parse("sample");

        public HarnessVersion ReadVersion() => throw new NotSupportedException();

        public PromptTemplate ReadPromptTemplate(PromptKind kind) => new(SampleRun.TaskTemplate);

        public ProjectInstructions ReadProjectInstructions(RepositoryId repository) => new("Sample.\n");

        public string ReadSkill(RepositoryId repository, RunKind kind) => SampleRun.ReviewSkill;

        public string? FindSkill(RepositoryId repository, RunKind kind) => null;

        public VerificationRules ReadVerification(RepositoryId repository) => SampleRun.Verification();

        public IReadOnlyList<SidecarDefinition> ReadSidecars(RepositoryId repository) => [];

        public ProjectPolicy ReadPolicy(RepositoryId repository) => new([], [], "change", [], SelfStartGate.Default);
    }

    private sealed class UnreadableHarness(ProjectName? project, string problem) : IHarness
    {
        public HarnessLocation Location => throw new NotSupportedException();

        public ProjectName? ProjectOf(RepositoryId repository) => project;

        public HarnessVersion ReadVersion() => throw new NotSupportedException();

        public PromptTemplate ReadPromptTemplate(PromptKind kind) => throw new InvalidInputException(problem);

        public ProjectInstructions ReadProjectInstructions(RepositoryId repository) => throw new InvalidInputException(problem);

        public string ReadSkill(RepositoryId repository, RunKind kind) => throw new InvalidInputException(problem);

        public string? FindSkill(RepositoryId repository, RunKind kind) => throw new InvalidInputException(problem);

        public VerificationRules ReadVerification(RepositoryId repository) => throw new InvalidInputException(problem);

        public IReadOnlyList<SidecarDefinition> ReadSidecars(RepositoryId repository) => throw new InvalidInputException(problem);

        public ProjectPolicy ReadPolicy(RepositoryId repository) => throw new InvalidInputException(problem);
    }

    private sealed class NoEvidence : IRunEvidenceStore
    {
        public Task<AttemptEvidence> ReadAttemptAsync(TaskKey task, int attempt, CancellationToken ct) =>
            Task.FromResult(new AttemptEvidence([], null, null, null));

        public Task SaveVerificationAsync(RunId run, VerificationReport report, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task SaveVerdictAsync(RunId run, CommitId commit, ReviewVerdict verdict, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task SaveQuestionAsync(RunId run, string question, CancellationToken ct) => throw new NotSupportedException();

        public Task SaveSplitAsync(RunId run, SplitAnswer answer, CancellationToken ct) => throw new NotSupportedException();

        public Task SaveTriageAsync(RunId run, TriageAnswer answer, CancellationToken ct) => throw new NotSupportedException();
    }
}
