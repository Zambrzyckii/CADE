using System.Runtime.Versioning;
using Cade.Application.Intake;
using Cade.Application.Outbox;
using Cade.Domain.Issues;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Cade.Tests.Application;

[Trait("Category", "Postgres")]
[SupportedOSPlatform("linux")]
public sealed class IssuePollerTests : IAsyncLifetime
{
    private const string Title = "Add the sample feature";
    private const string ReadyBody = "## Goal\nChange it.\n\n## Acceptance criteria\n- Done.\n\n## Kind\nchore\n";
    private const string Sample = "test/sample";

    private PipelineFixture _fixture = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _fixture = await PipelineFixture.CreateAsync(RunScenario.InProcess());

    public async ValueTask DisposeAsync() => await _fixture.DisposeAsync();

    [Fact]
    public async Task Ready_issue_becomes_a_task()
    {
        _fixture.Scenario.Host.AddIssue(Issue(5));

        var report = await PollerFor(Sample).PollOnceAsync(Ct);

        Assert.Equal(new IntakeReport(1, 1, 0, 0), report);
        Assert.Equal("sample-issue-5", await _fixture.Scalar<string>("select slug from tasks"));
        Assert.Equal("chore", await _fixture.Scalar<string>("select kind from tasks"));
        Assert.Equal("github_issue", await _fixture.Scalar<string>("select source from tasks"));
        Assert.Equal("test/sample#5", await _fixture.Scalar<string>("select external_id from tasks"));
        Assert.Equal("queued", await _fixture.Scalar<string>("select status from tasks"));
        Assert.Equal("agent", await _fixture.Scalar<string>("select array_to_string(labels, ',') from tasks"));
        Assert.Equal("main", await _fixture.Scalar<string>("select base_branch from tasks"));
        Assert.StartsWith("# " + Title + "\n\n## Goal", await _fixture.Scalar<string>("select spec from tasks"));
        Assert.Equal(1, await _fixture.Scalar<int>("select count(*) from issues where task_id is not null"));
        Assert.Empty(await _fixture.ActionsAsync());
    }

    [Fact]
    public async Task Second_pass_creates_no_second_task()
    {
        _fixture.Scenario.Host.AddIssue(Issue(5));
        var poller = PollerFor(Sample);
        await poller.PollOnceAsync(Ct);

        var report = await poller.PollOnceAsync(Ct);

        Assert.Equal(new IntakeReport(1, 0, 0, 0), report);
        Assert.Equal(1, await _fixture.Scalar<int>("select count(*) from tasks"));
    }

    [Fact]
    public async Task Issue_by_another_author_gives_no_task()
    {
        _fixture.Scenario.Host.IgnoreCreatorFilter = true;
        _fixture.Scenario.Host.AddIssue(Issue(5, author: new HostUser(2, "owner")));

        var report = await PollerFor(Sample).PollOnceAsync(Ct);

        Assert.Equal(new IntakeReport(0, 0, 0, 0), report);
        Assert.Equal(0, await _fixture.Scalar<int>("select count(*) from tasks"));
        Assert.Equal(0, await _fixture.Scalar<int>("select count(*) from issues"));
        Assert.Empty(await _fixture.ActionsAsync());
    }

    [Fact]
    public async Task Pull_request_with_the_label_gives_no_task()
    {
        _fixture.Scenario.Host.AddIssue(Issue(5, isPullRequest: true));

        var report = await PollerFor(Sample).PollOnceAsync(Ct);

        Assert.Equal(new IntakeReport(0, 0, 0, 0), report);
        Assert.Equal(0, await _fixture.Scalar<int>("select count(*) from tasks"));
        Assert.Equal(0, await _fixture.Scalar<int>("select count(*) from issues"));
        Assert.Empty(await _fixture.ActionsAsync());
    }

    [Fact]
    public async Task Unready_issue_gets_one_comment_and_the_label()
    {
        _fixture.Scenario.Host.AddIssue(Issue(5, body: "## Goal\nChange it.\n\n## Kind\nchore\n"));
        var poller = PollerFor(Sample);

        var report = await poller.PollOnceAsync(Ct);
        await poller.PollOnceAsync(Ct);

        Assert.Equal(new IntakeReport(1, 0, 1, 0), report);
        Assert.Equal(0, await _fixture.Scalar<int>("select count(*) from tasks"));
        var actions = await _fixture.ActionsAsync();
        Assert.Equal([OutboxActionType.PostComment, OutboxActionType.AddLabels], actions.Select(action => action.Type));
        var comment = Assert.IsType<PostCommentPayload>(actions[0].Payload);
        Assert.Equal(IssueTarget.Issue(5), comment.Target);
        Assert.Equal("test/sample", comment.Repository.ToString());
        Assert.Contains("```text\n- the task needs a section 'Acceptance criteria'", comment.Body);
        var label = Assert.IsType<AddLabelsPayload>(actions[1].Payload);
        Assert.Equal(IssueTarget.Issue(5), label.Target);
        Assert.Equal([AgentLabels.NeedsSpec], label.Labels);
    }

    [Fact]
    public async Task Edited_issue_with_other_problems_is_reported_again()
    {
        var host = _fixture.Scenario.Host;
        host.AddIssue(Issue(5, body: "## Goal\nChange it.\n\n## Kind\nchore\n"));
        var poller = PollerFor(Sample);
        await poller.PollOnceAsync(Ct);

        host.AddIssue(Issue(5, labels: [AgentLabels.Start, AgentLabels.NeedsSpec], body: "## Kind\nchore\n"));
        await poller.PollOnceAsync(Ct);

        var actions = await _fixture.ActionsAsync();
        Assert.Equal(4, actions.Count);
        var comments = actions.Where(action => action.Type == OutboxActionType.PostComment)
            .Select(action => ((PostCommentPayload)action.Payload).Body)
            .ToList();
        Assert.Equal(2, comments.Count);
        Assert.DoesNotContain("'Goal'", comments[0]);
        Assert.Contains("- the task needs a section 'Goal'", comments[1]);
    }

    [Fact]
    public async Task Edited_ready_issue_becomes_a_task_and_loses_the_label()
    {
        var host = _fixture.Scenario.Host;
        host.AddIssue(Issue(5, body: "## Goal\nChange it.\n\n## Kind\nchore\n"));
        var poller = PollerFor(Sample);
        await poller.PollOnceAsync(Ct);

        host.AddIssue(Issue(5, labels: [AgentLabels.Start, AgentLabels.NeedsSpec]));
        var report = await poller.PollOnceAsync(Ct);

        Assert.Equal(new IntakeReport(1, 1, 0, 0), report);
        Assert.Equal("sample-issue-5", await _fixture.Scalar<string>("select slug from tasks"));
        Assert.Equal(
            "agent,agent:needs-spec", await _fixture.Scalar<string>("select array_to_string(labels, ',') from tasks"));
        var actions = await _fixture.ActionsAsync();
        Assert.Equal(
            [OutboxActionType.PostComment, OutboxActionType.AddLabels, OutboxActionType.RemoveLabels],
            actions.Select(action => action.Type));
        var removal = Assert.IsType<RemoveLabelsPayload>(actions[2].Payload);
        Assert.Equal(IssueTarget.Issue(5), removal.Target);
        Assert.Equal([AgentLabels.NeedsSpec], removal.Labels);
        await poller.PollOnceAsync(Ct);
        Assert.Equal(3, (await _fixture.ActionsAsync()).Count);
    }

    [Fact]
    public async Task Unknown_dependency_is_reported_as_a_problem()
    {
        _fixture.Scenario.Host.AddIssue(Issue(5, body: ReadyBody + "\n## Depends on\n- #9\n"));

        var report = await PollerFor(Sample).PollOnceAsync(Ct);

        Assert.Equal(new IntakeReport(1, 0, 1, 0), report);
        Assert.Equal(0, await _fixture.Scalar<int>("select count(*) from tasks"));
        var comment = Assert.IsType<PostCommentPayload>((await _fixture.ActionsAsync())[0].Payload);
        Assert.Contains("sample-issue-9", comment.Body);
    }

    [Fact]
    public async Task Feature_without_a_spec_is_reported_as_a_problem()
    {
        _fixture.Scenario.Host.AddIssue(Issue(5, body: ReadyBody.Replace("chore", "feature", StringComparison.Ordinal)));

        var report = await PollerFor(Sample).PollOnceAsync(Ct);

        Assert.Equal(new IntakeReport(1, 0, 1, 0), report);
        Assert.Equal(0, await _fixture.Scalar<int>("select count(*) from tasks"));
        var comment = Assert.IsType<PostCommentPayload>((await _fixture.ActionsAsync())[0].Payload);
        Assert.Contains("must depend on a spec task", comment.Body);
    }

    [Fact]
    public async Task Repository_without_a_project_gets_one_comment()
    {
        _fixture.Scenario.Host.AddIssue(Issue(5));
        var poller = PollerFor("test/unrouted");

        var report = await poller.PollOnceAsync(Ct);
        await poller.PollOnceAsync(Ct);

        Assert.Equal(new IntakeReport(1, 0, 1, 0), report);
        Assert.Equal(0, await _fixture.Scalar<int>("select count(*) from tasks"));
        var action = Assert.Single(await _fixture.ActionsAsync());
        var comment = Assert.IsType<PostCommentPayload>(action.Payload);
        Assert.Equal(ReadinessComment.NoProject, comment.Body);
        Assert.Equal(IssueTarget.Issue(5), comment.Target);
        Assert.Equal("test/unrouted", comment.Repository.ToString());
    }

    [Fact]
    public async Task Issue_title_with_a_control_character_is_not_ready()
    {
        _fixture.Scenario.Host.AddIssue(Issue(5, title: "Add the \u0007 sample feature"));

        var report = await PollerFor(Sample).PollOnceAsync(Ct);

        Assert.Equal(new IntakeReport(1, 0, 1, 0), report);
        Assert.Equal(0, await _fixture.Scalar<int>("select count(*) from tasks"));
        var comment = Assert.IsType<PostCommentPayload>((await _fixture.ActionsAsync())[0].Payload);
        Assert.Contains("the title must not contain control or format characters", comment.Body);
    }

    [Fact]
    public async Task Closed_issue_closes_a_waiting_task()
    {
        await EnqueueIssueTaskAsync(5);
        await _fixture.Execute("update tasks set status = 'needs_human', state_since = now()");
        _fixture.Scenario.Host.AddIssue(Issue(5));
        _fixture.Scenario.Host.SetIssueState(5, IssueState.Closed);

        var report = await PollerFor(Sample).PollOnceAsync(Ct);

        Assert.Equal(new IntakeReport(0, 0, 0, 1), report);
        Assert.Equal("closed", await _fixture.Scalar<string>("select status from tasks"));
        Assert.Equal("issue closed", await _fixture.Scalar<string>("select status_reason from tasks"));
    }

    [Fact]
    public async Task Closed_issue_closes_a_delivered_task()
    {
        await EnqueueIssueTaskAsync(5);
        await _fixture.Execute("update tasks set status = 'delivered', state_since = now()");
        _fixture.Scenario.Host.AddIssue(Issue(5));
        _fixture.Scenario.Host.SetIssueState(5, IssueState.Closed);

        var report = await PollerFor(Sample).PollOnceAsync(Ct);

        Assert.Equal(new IntakeReport(0, 0, 0, 1), report);
        Assert.Equal("closed", await _fixture.Scalar<string>("select status from tasks"));
        Assert.Equal("issue closed", await _fixture.Scalar<string>("select status_reason from tasks"));
    }

    [Fact]
    public async Task Deleted_issue_closes_its_task()
    {
        await EnqueueIssueTaskAsync(5);

        var report = await PollerFor(Sample).PollOnceAsync(Ct);

        Assert.Equal(new IntakeReport(0, 0, 0, 1), report);
        Assert.Equal("closed", await _fixture.Scalar<string>("select status from tasks"));
    }

    [Fact]
    public async Task Issue_that_throws_does_not_stop_the_next_one()
    {
        _fixture.Scenario.Host.AddIssue(Issue(5, body: ReadyBody.Replace("Change it.", "Change\0it.", StringComparison.Ordinal)));
        _fixture.Scenario.Host.AddIssue(Issue(6));

        var report = await PollerFor(Sample).PollOnceAsync(Ct);

        Assert.Equal(new IntakeReport(2, 1, 0, 0), report);
        Assert.Equal("sample-issue-6", await _fixture.Scalar<string>("select slug from tasks"));
    }

    [Fact]
    public async Task Closure_check_that_throws_does_not_stop_the_next_one()
    {
        var host = _fixture.Scenario.Host;
        await EnqueueIssueTaskAsync(5);
        await EnqueueIssueTaskAsync(6);
        host.AddIssue(Issue(5, labels: []));
        host.AddIssue(Issue(6, labels: []));
        host.SetIssueState(6, IssueState.Closed);
        host.FailIssueRead(5, "boom");

        var report = await PollerFor(Sample).PollOnceAsync(Ct);

        Assert.Equal(new IntakeReport(0, 0, 0, 1), report);
        Assert.Equal("queued", await _fixture.Scalar<string>("select status from tasks where slug = 'sample-issue-5'"));
        Assert.Equal("closed", await _fixture.Scalar<string>("select status from tasks where slug = 'sample-issue-6'"));
    }

    [Fact]
    public async Task Closed_issue_leaves_a_running_task_for_a_later_pass()
    {
        await EnqueueIssueTaskAsync(5);
        var claim = await _fixture.ClaimAsync();
        _fixture.Scenario.Host.AddIssue(Issue(5));
        _fixture.Scenario.Host.SetIssueState(5, IssueState.Closed);
        var poller = PollerFor(Sample);

        var first = await poller.PollOnceAsync(Ct);

        Assert.Equal(new IntakeReport(0, 0, 0, 0), first);
        Assert.Equal("running", await _fixture.Scalar<string>("select status from tasks"));

        await _fixture.Queue.TransitionAsync(claim.Lease, TaskState.Running, TaskState.NeedsHuman, "stopped", [], Ct);
        var second = await poller.PollOnceAsync(Ct);

        Assert.Equal(new IntakeReport(0, 0, 0, 1), second);
        Assert.Equal("closed", await _fixture.Scalar<string>("select status from tasks"));
    }

    [Fact]
    public async Task Issue_without_the_label_keeps_its_task()
    {
        await EnqueueIssueTaskAsync(5);
        _fixture.Scenario.Host.AddIssue(Issue(5, labels: []));

        var report = await PollerFor(Sample).PollOnceAsync(Ct);

        Assert.Equal(new IntakeReport(0, 0, 0, 0), report);
        Assert.Equal("queued", await _fixture.Scalar<string>("select status from tasks"));
    }

    [Fact]
    public async Task Reopened_issue_of_a_closed_task_gives_no_new_task()
    {
        var host = _fixture.Scenario.Host;
        host.AddIssue(Issue(5));
        var poller = PollerFor(Sample);
        await poller.PollOnceAsync(Ct);
        host.SetIssueState(5, IssueState.Closed);
        await poller.PollOnceAsync(Ct);
        Assert.Equal("closed", await _fixture.Scalar<string>("select status from tasks"));

        host.SetIssueState(5, IssueState.Open);
        var report = await poller.PollOnceAsync(Ct);

        Assert.Equal(new IntakeReport(1, 0, 0, 0), report);
        Assert.Equal(1, await _fixture.Scalar<int>("select count(*) from tasks"));
        Assert.Equal("closed", await _fixture.Scalar<string>("select status from tasks"));
    }

    [Fact]
    public async Task Failing_repository_does_not_stop_the_others()
    {
        var host = _fixture.Scenario.Host;
        host.Fail(nameof(host.ListOpenIssuesAsync), RepositoryId.Parse("test/broken"), "boom");
        host.AddIssue(Issue(5));

        var report = await PollerFor("test/broken", Sample).PollOnceAsync(Ct);

        Assert.Equal(new IntakeReport(1, 1, 0, 0), report);
        Assert.Equal("sample-issue-5", await _fixture.Scalar<string>("select slug from tasks"));
    }

    [Fact]
    public async Task Owner_is_read_once_per_process()
    {
        _fixture.Scenario.Host.AddIssue(Issue(5));
        var poller = PollerFor(Sample);

        await poller.PollOnceAsync(Ct);
        await poller.PollOnceAsync(Ct);

        Assert.Equal(1, _fixture.Scenario.Host.Calls("GetTokenUserAsync"));
    }

    private static IssueSnapshot Issue(
        int number,
        string title = Title,
        string body = ReadyBody,
        HostUser? author = null,
        IReadOnlyList<string>? labels = null,
        bool isPullRequest = false) =>
        new(number, title, body, IssueState.Open, author ?? new HostUser(1, "owner"), labels ?? [AgentLabels.Start], isPullRequest);

    private IssuePoller PollerFor(params string[] repositories) =>
        ActivatorUtilities.CreateInstance<IssuePoller>(
            _fixture.Scenario.Services,
            Options.Create(new IntakeOptions
            {
                Repositories = [.. repositories.Select(repository => new IntakeRepository { Repository = repository })],
            }));

    private Task EnqueueIssueTaskAsync(int number) =>
        _fixture.EnqueueIssueTaskAsync(number, $"# {Title}\n\n{ReadyBody}", [AgentLabels.Start]);
}
