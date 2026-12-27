using System.Runtime.Versioning;
using Cade.Application.Intake;
using Cade.Application.Intake.Commands;
using Cade.Application.Intake.Failures;
using Cade.Application.Intake.FiledIssues;
using Cade.Application.Intake.Labels;
using Cade.Application.Intake.OwnerComments;
using Cade.Application.Intake.PostedComments;
using Cade.Application.Outbox;
using Cade.Application.Outbox.Commands;
using Cade.Application.Outbox.Comments;
using Cade.Application.Outbox.Issues;
using Cade.Application.Outbox.Labels;
using Cade.Application.Ports;
using Cade.Domain.Errors;
using Cade.Domain.Issues;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;
using Cade.Domain.Tasks.Lifecycle;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cade.Tests.Application.Intake;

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
        Assert.Equal([WritableLabel.NeedsSpec], label.Labels);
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
        Assert.Equal([WritableLabel.NeedsSpec], removal.Labels);
        await poller.PollOnceAsync(Ct);
        await poller.PollOnceAsync(Ct);
        var after = await _fixture.ActionsAsync();
        Assert.Equal(4, after.Count);
        Assert.Equal(
            "clear-needs-spec",
            (await _fixture.Strings("select idempotency_key from outbox_actions order by id"))[3].Split('/')[^1]);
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

    private const string Since = "2026-12-14 10:00:00+00";
    private static readonly long SinceEpoch =
        DateTimeOffset.Parse(Since, System.Globalization.CultureInfo.InvariantCulture).ToUnixTimeSeconds();

    private Task SetTaskAsync(string status, int attempt = 1, string stateSince = Since, string? reason = null) =>
        _fixture.Execute(
            "update tasks set status = @status, attempt = @attempt, state_since = @stateSince::timestamptz, status_reason = @reason where slug = 'sample-issue-5'",
            new { status, attempt, stateSince, reason });

    private Task InsertRunAsync(string slug, string run, int attempt, string result) =>
        _fixture.Execute(
            """
            insert into runs (id, task_id, attempt, kind, base_branch, repo_commit, repo_dirty, harness_tree, harness_dirty,
                agent_cli, agent_version, model, image_id, runtime, tool_calls, started_at, duration_ms, outcome, record_path,
                result)
            select @run, id, @attempt, 'implement', 'main', 'a1', false, 'h1', false, 'Claude Code', '2.1.340', 'm', 'i',
                'docker', 0, now(), 0, 'committed', 'p', @result::jsonb
            from tasks where slug = @slug
            """,
            new { slug, run, attempt, result });

    private async Task<long> TaskIdAsync() => await _fixture.Scalar<long>("select id from tasks where slug = 'sample-issue-5'");

    [Fact]
    public async Task Needs_human_task_gets_one_failure_report_per_attempt()
    {
        var host = _fixture.Scenario.Host;
        host.AddIssue(Issue(5));
        await EnqueueIssueTaskAsync(5);
        await SetTaskAsync("needs_human", attempt: 1, reason: "checks failed");
        var poller = PollerFor(Sample);
        var id = await TaskIdAsync();

        await poller.PollOnceAsync(Ct);
        await poller.PollOnceAsync(Ct);

        Assert.Equal(
            [$"task/{id}/attempt/1/post_comment/failure-report-{SinceEpoch}"],
            await _fixture.Strings("select idempotency_key from outbox_actions where type = 'post_comment'"));
        var comment = Assert.IsType<PostCommentPayload>(
            (await _fixture.ActionsAsync()).Single(action => action.Type == OutboxActionType.PostComment).Payload);
        Assert.Equal(IssueTarget.Issue(5), comment.Target);
        Assert.Contains("CADE stopped working on this task and needs you.", comment.Body);
        Assert.Contains("```text\nchecks failed\n```", comment.Body);
        Assert.Equal(
            [$"task/{id}/attempt/1/add_labels/failure-report-{SinceEpoch}"],
            await _fixture.Strings("select idempotency_key from outbox_actions where type = 'add_labels' and idempotency_key like '%failure-report%'"));

        await SetTaskAsync("needs_human", attempt: 2, stateSince: "2026-12-14 11:00:00+00", reason: "checks failed again");
        await poller.PollOnceAsync(Ct);
        await poller.PollOnceAsync(Ct);

        var keys = await _fixture.Strings("select idempotency_key from outbox_actions where type = 'post_comment' order by seq");
        Assert.Equal(2, keys.Count);
        Assert.Equal($"task/{id}/attempt/2/post_comment/failure-report-{SinceEpoch + 3600}", keys[1]);
    }

    [Fact]
    public async Task Failure_report_follows_a_closed_dependency()
    {
        _fixture.Scenario.Host.AddIssue(Issue(5));
        await EnqueueIssueTaskAsync(5);
        await SetTaskAsync("needs_human", attempt: 0, reason: "dependency sample-issue-3 was closed without merge");

        await PollerFor(Sample).PollOnceAsync(Ct);

        var comment = Assert.IsType<PostCommentPayload>(
            (await _fixture.ActionsAsync()).Single(action => action.Type == OutboxActionType.PostComment).Payload);
        Assert.Contains("```text\ndependency sample-issue-3 was closed without merge\n```", comment.Body);
        Assert.DoesNotContain("Runs of this attempt", comment.Body);
        Assert.Equal(
            [$"task/{await TaskIdAsync()}/attempt/0/post_comment/failure-report-{SinceEpoch}"],
            await _fixture.Strings("select idempotency_key from outbox_actions where type = 'post_comment'"));
    }

    [Fact]
    public async Task Failure_report_carries_the_evidence_of_the_attempt()
    {
        _fixture.Scenario.Host.AddIssue(Issue(5));
        await EnqueueIssueTaskAsync(5);
        await SetTaskAsync("needs_human", attempt: 1, reason: "checks failed");
        await InsertRunAsync(
            "sample-issue-5", "sample-issue-5-20261214090000", 1,
            """{"verification":{"verifierRun":null,"passed":false,"rungs":[{"rung":"Verification","status":"failed","summary":"failed: tests (exit 1)","details":"boom","fired":[]}]}}""");

        await PollerFor(Sample).PollOnceAsync(Ct);

        var comment = Assert.IsType<PostCommentPayload>(
            (await _fixture.ActionsAsync()).Single(action => action.Type == OutboxActionType.PostComment).Payload);
        Assert.Contains("### Checks that failed\nChecks\n```text\nfailed: tests (exit 1)\nboom\n```", comment.Body);
        Assert.Contains("`sample-issue-5-20261214090000`", comment.Body);
    }

    [Fact]
    public async Task Failure_report_is_written_even_when_the_issue_is_not_listed()
    {
        await EnqueueIssueTaskAsync(5);
        await SetTaskAsync("needs_human", reason: "checks failed");
        _fixture.Scenario.Host.AddIssue(Issue(5, labels: []));

        await PollerFor(Sample).PollOnceAsync(Ct);

        Assert.Equal(1, await _fixture.Scalar<int>("select count(*) from outbox_actions where type = 'post_comment'"));
    }

    [Fact]
    public async Task Waiting_task_gets_its_label_back()
    {
        _fixture.Scenario.Host.AddIssue(Issue(5));
        await EnqueueIssueTaskAsync(5);
        await SetTaskAsync("awaiting_answer");

        await PollerFor(Sample).PollOnceAsync(Ct);

        var action = Assert.Single(await _fixture.ActionsAsync());
        var payload = Assert.IsType<AddLabelsPayload>(action.Payload);
        Assert.Equal(IssueTarget.Issue(5), payload.Target);
        Assert.Equal([WritableLabel.AwaitingOwner], payload.Labels);
        Assert.Equal(
            $"task/{await TaskIdAsync()}/attempt/1/add_labels/restore-{SinceEpoch}",
            await _fixture.Scalar<string>("select idempotency_key from outbox_actions"));
    }

    [Theory]
    [InlineData("awaiting_decision")]
    [InlineData("awaiting_answer")]
    public async Task Every_waiting_state_gets_its_label_back(string status)
    {
        _fixture.Scenario.Host.AddIssue(Issue(5));
        await EnqueueIssueTaskAsync(5);
        await SetTaskAsync(status);

        await PollerFor(Sample).PollOnceAsync(Ct);

        Assert.IsType<AddLabelsPayload>(Assert.Single(await _fixture.ActionsAsync()).Payload);
    }

    [Fact]
    public async Task Waiting_task_that_has_its_label_gets_no_action()
    {
        _fixture.Scenario.Host.AddIssue(Issue(5, labels: [AgentLabels.Start, AgentLabels.AwaitingOwner]));
        await EnqueueIssueTaskAsync(5);
        await SetTaskAsync("awaiting_answer");

        await PollerFor(Sample).PollOnceAsync(Ct);

        Assert.Empty(await _fixture.ActionsAsync());
    }

    [Fact]
    public async Task Needs_human_task_gets_the_label_back_after_its_report()
    {
        var host = _fixture.Scenario.Host;
        host.AddIssue(Issue(5));
        await EnqueueIssueTaskAsync(5);
        await SetTaskAsync("needs_human", reason: "checks failed");
        var poller = PollerFor(Sample);
        await poller.PollOnceAsync(Ct);
        Assert.Equal(0, await _fixture.Scalar<int>("select count(*) from outbox_actions where idempotency_key like '%restore%'"));

        await poller.PollOnceAsync(Ct);

        Assert.Equal(1, await _fixture.Scalar<int>(
            "select count(*) from outbox_actions where idempotency_key like '%/add_labels/restore-%'"));
    }

    [Fact]
    public async Task Task_that_does_not_wait_loses_the_label()
    {
        _fixture.Scenario.Host.AddIssue(Issue(5, labels: [AgentLabels.Start, AgentLabels.AwaitingOwner]));
        await EnqueueIssueTaskAsync(5);
        await SetTaskAsync("queued");

        await PollerFor(Sample).PollOnceAsync(Ct);

        var action = Assert.Single(await _fixture.ActionsAsync());
        var payload = Assert.IsType<RemoveLabelsPayload>(action.Payload);
        Assert.Equal(IssueTarget.Issue(5), payload.Target);
        Assert.Equal([WritableLabel.AwaitingOwner], payload.Labels);
        Assert.Equal(
            $"task/{await TaskIdAsync()}/attempt/1/remove_labels/clear-{SinceEpoch}",
            await _fixture.Scalar<string>("select idempotency_key from outbox_actions"));
    }

    [Fact]
    public async Task Delivered_task_loses_the_issue_label()
    {
        _fixture.Scenario.Host.AddIssue(Issue(5, labels: [AgentLabels.Start, AgentLabels.AwaitingOwner]));
        await EnqueueIssueTaskAsync(5);
        await SetTaskAsync("delivered");

        await PollerFor(Sample).PollOnceAsync(Ct);

        Assert.IsType<RemoveLabelsPayload>(Assert.Single(await _fixture.ActionsAsync()).Payload);
    }

    [Theory]
    [InlineData("running")]
    [InlineData("verifying")]
    [InlineData("reviewing")]
    [InlineData("fixing")]
    [InlineData("gated")]
    [InlineData("delivering")]
    public async Task Task_in_a_leased_state_or_delivering_is_not_repaired(string status)
    {
        _fixture.Scenario.Host.AddIssue(Issue(5, labels: [AgentLabels.Start, AgentLabels.AwaitingOwner, AgentLabels.NeedsSpec]));
        await EnqueueIssueTaskAsync(5);
        await SetTaskAsync(status);

        await PollerFor(Sample).PollOnceAsync(Ct);

        Assert.Empty(await _fixture.ActionsAsync());
    }

    [Fact]
    public async Task Issue_with_a_task_loses_needs_spec()
    {
        _fixture.Scenario.Host.AddIssue(Issue(5, labels: [AgentLabels.Start, AgentLabels.NeedsSpec]));
        await EnqueueIssueTaskAsync(5);

        await PollerFor(Sample).PollOnceAsync(Ct);
        await PollerFor(Sample).PollOnceAsync(Ct);

        var action = Assert.Single(await _fixture.ActionsAsync());
        var payload = Assert.IsType<RemoveLabelsPayload>(action.Payload);
        Assert.Equal([WritableLabel.NeedsSpec], payload.Labels);
        Assert.Equal(
            $"task/{await TaskIdAsync()}/attempt/0/remove_labels/clear-needs-spec",
            await _fixture.Scalar<string>("select idempotency_key from outbox_actions"));
    }

    [Fact]
    public async Task Repair_runs_once_per_waiting_period()
    {
        _fixture.Scenario.Host.AddIssue(Issue(5));
        await EnqueueIssueTaskAsync(5);
        await SetTaskAsync("awaiting_answer");
        var poller = PollerFor(Sample);

        await poller.PollOnceAsync(Ct);
        await poller.PollOnceAsync(Ct);

        Assert.Single(await _fixture.ActionsAsync());

        await SetTaskAsync("awaiting_answer", attempt: 1, stateSince: "2026-12-14 12:00:00+00");
        await poller.PollOnceAsync(Ct);

        Assert.Equal(2, (await _fixture.ActionsAsync()).Count);
    }

    [Fact]
    public async Task Repair_leaves_a_task_whose_issue_is_not_listed()
    {
        _fixture.Scenario.Host.AddIssue(Issue(5, labels: [AgentLabels.AwaitingOwner]));
        await EnqueueIssueTaskAsync(5);
        await SetTaskAsync("queued");

        await PollerFor(Sample).PollOnceAsync(Ct);

        Assert.Empty(await _fixture.ActionsAsync());
    }

    [Fact]
    public async Task Failure_report_with_unreadable_evidence_falls_back_to_the_reason()
    {
        var host = _fixture.Scenario.Host;
        host.AddIssue(Issue(5));
        host.AddIssue(Issue(6));
        await EnqueueIssueTaskAsync(5);
        await EnqueueIssueTaskAsync(6);
        await _fixture.Execute(
            "update tasks set status = 'needs_human', attempt = 1, state_since = '2026-12-14 10:00:00+00', status_reason = 'checks failed'");
        await InsertRunAsync(
            "sample-issue-5", "sample-issue-5-20261214090000", 1,
            """{"verdict":{"decision":"request_changes","reasons":[],"recommendation":"needs_owner","findings":[]}}""");
        var poller = PollerFor(Sample);

        var report = await poller.PollOnceAsync(Ct);
        await poller.PollOnceAsync(Ct);

        Assert.Equal(2, report.Issues);
        Assert.Equal(
            ["sample-issue-5", "sample-issue-6"],
            await _fixture.Strings(
                "select t.slug from outbox_actions a join tasks t on t.id = a.task_id where a.type = 'post_comment' order by t.slug"));
        Assert.Equal(
            ["sample-issue-5", "sample-issue-6"],
            await _fixture.Strings(
                "select t.slug from outbox_actions a join tasks t on t.id = a.task_id where a.idempotency_key like '%/add_labels/failure-report-%' order by t.slug"));
        var comment = Assert.IsType<PostCommentPayload>(
            (await _fixture.ActionsAsync()).First(action => action.Type == OutboxActionType.PostComment).Payload);
        Assert.Contains("```text\nchecks failed\n```", comment.Body);
        Assert.DoesNotContain("Runs of this attempt", comment.Body);
        Assert.DoesNotContain("### Reviewer", comment.Body);
    }

    [Fact]
    public async Task Corrupt_stored_evidence_falls_back_to_the_state_reason()
    {
        _fixture.Scenario.Host.AddIssue(Issue(5));
        await EnqueueIssueTaskAsync(5);
        await SetTaskAsync("needs_human", attempt: 1, reason: "checks failed");
        await InsertRunAsync(
            "sample-issue-5", "sample-issue-5-20261214090000", 1,
            """
            {"verification":{"verifierRun":"sample-issue-5-manual","passed":false,
             "rungs":[{"rung":"Checks","status":"failed","summary":"failed: tests (exit 1)","details":"boom","fired":[]}]}}
            """);

        await PollerFor(Sample).PollOnceAsync(Ct);

        var comment = Assert.IsType<PostCommentPayload>(
            (await _fixture.ActionsAsync()).Single(action => action.Type == OutboxActionType.PostComment).Payload);
        Assert.Contains("```text\nchecks failed\n```", comment.Body);
        Assert.DoesNotContain("### Checks that failed", comment.Body);
        Assert.DoesNotContain("Runs of this attempt", comment.Body);
    }

    private static readonly DateTimeOffset WaitingSince = DateTimeOffset.Parse(
        Since, System.Globalization.CultureInfo.InvariantCulture);
    private static readonly HostUser OwnerUser = new(1, "owner");

    private static IssueCommentSnapshot Comment(long id, string body, double minutesAfter = 5, HostUser? author = null) =>
        new(id, author ?? OwnerUser, body, WaitingSince.AddMinutes(minutesAfter));

    private async Task WaitingAsync(string status, int attempt = 1)
    {
        _fixture.Scenario.Host.AddIssue(Issue(5));
        await EnqueueIssueTaskAsync(5);
        await SetTaskAsync(status, attempt);
    }

    private async Task DeliveredAsync(int pullRequest = 7, string mergeState = "open")
    {
        await WaitingAsync("delivered");
        await _fixture.Execute(
            "update tasks set pull_request_number = @pullRequest, pull_request_url = @url, pushed_sha = @sha, merge_state = @mergeState where slug = 'sample-issue-5'",
            new
            {
                pullRequest,
                url = $"https://example.invalid/pr/{pullRequest}",
                sha = "0123456789abcdef0123456789abcdef01234567",
                mergeState,
            });
    }

    private Task<IReadOnlyList<string>> CommandKeysAsync() =>
        _fixture.Strings("select idempotency_key from outbox_actions where idempotency_key ~ '/(command|ignored)-' order by id");

    private async Task<IReadOnlyList<StoredActionView>> CommandActionsAsync()
    {
        var all = await _fixture.ActionsAsync();
        var keys = await _fixture.Strings("select idempotency_key from outbox_actions order by seq");
        return [.. all.Zip(keys, (action, key) => new StoredActionView(key, action.Type, action.Payload))
            .Where(action => action.Key.Contains("/command-", StringComparison.Ordinal)
                || action.Key.Contains("/ignored-", StringComparison.Ordinal))];
    }

    [Fact]
    public async Task Owner_answer_requeues_with_the_question_and_answer()
    {
        await WaitingAsync("awaiting_answer");
        await InsertRunAsync("sample-issue-5", "sample-issue-5-20261214090000", 1, """{"question":"Which API?"}""");
        _fixture.Scenario.Host.AddComment(5, Comment(11, "  Use the new API.\n"));

        await PollerFor(Sample).PollOnceAsync(Ct);

        Assert.Equal("queued", await _fixture.Scalar<string>("select status from tasks"));
        Assert.Equal(4, await _fixture.Scalar<int>("select max_attempt - attempt + 1 from tasks"));
        Assert.EndsWith(
            "\n## Question from the agent\n> Which API?\n\n## Answer from the owner (comment 11)\n> Use the new API.\n",
            await _fixture.Scalar<string>("select spec from tasks"),
            StringComparison.Ordinal);
        Assert.Equal(
            1, await _fixture.Scalar<int>("select count(*) from owner_commands where command = 'answer' and comment_id = 11"));
        var id = await TaskIdAsync();
        var actions = await CommandActionsAsync();
        Assert.Equal(
            [$"task/{id}/attempt/1/post_comment/command-11", $"task/{id}/attempt/1/remove_labels/command-11"],
            actions.Select(action => action.Key).Order());
        var removal = Assert.IsType<RemoveLabelsPayload>(
            actions.Single(action => action.Type == OutboxActionType.RemoveLabels).Payload);
        Assert.Equal(IssueTarget.Issue(5), removal.Target);
        Assert.Equal([WritableLabel.AwaitingOwner], removal.Labels);
        var reply = Assert.IsType<PostCommentPayload>(
            actions.Single(action => action.Type == OutboxActionType.PostComment).Payload);
        Assert.Equal(IssueTarget.Issue(5), reply.Target);
        Assert.Equal(CommandReplies.AnswerTaken, reply.Body);
    }

    [Fact]
    public async Task Answer_without_a_recorded_question_says_so()
    {
        await WaitingAsync("awaiting_answer");
        _fixture.Scenario.Host.AddComment(5, Comment(11, "Use the new API."));

        await PollerFor(Sample).PollOnceAsync(Ct);

        Assert.EndsWith(
            "\n## Question from the agent\n> The question was not recorded.\n\n## Answer from the owner (comment 11)\n> Use the new API.\n",
            await _fixture.Scalar<string>("select spec from tasks"),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task Comment_older_than_the_waiting_state_is_not_an_answer()
    {
        await WaitingAsync("awaiting_answer");
        _fixture.Scenario.Host.AddComment(5, Comment(11, "Use the new API.", minutesAfter: -30));

        await PollerFor(Sample).PollOnceAsync(Ct);

        Assert.Equal("awaiting_answer", await _fixture.Scalar<string>("select status from tasks"));
        Assert.Equal(0, await _fixture.Scalar<int>("select count(*) from owner_commands"));
        Assert.Empty(await CommandKeysAsync());
        Assert.Equal(1, _fixture.Scenario.Host.Calls("ListCommentsAsync"));
    }

    [Fact]
    public async Task Comment_created_at_the_state_change_is_not_an_answer()
    {
        await WaitingAsync("needs_human");
        _fixture.Scenario.Host.AddComment(5, Comment(11, "/retry now", minutesAfter: 0));

        await PollerFor(Sample).PollOnceAsync(Ct);

        Assert.Equal("needs_human", await _fixture.Scalar<string>("select status from tasks"));
        Assert.Equal(0, await _fixture.Scalar<int>("select count(*) from owner_commands"));
        Assert.Empty(await CommandKeysAsync());
    }

    [Fact]
    public async Task Comments_are_listed_from_a_minute_before_the_waiting_state()
    {
        await WaitingAsync("awaiting_answer");

        await PollerFor(Sample).PollOnceAsync(Ct);

        Assert.Equal(WaitingSince.AddMinutes(-1), _fixture.Scenario.Host.LastCommentsSince);
    }

    [Fact]
    public async Task Comment_by_another_user_is_ignored()
    {
        await WaitingAsync("awaiting_answer");
        _fixture.Scenario.Host.AddComment(5, Comment(11, "Use the new API.", author: new HostUser(2, "owner")));
        _fixture.Scenario.Host.AddComment(5, Comment(12, "/retry", author: new HostUser(2, "owner")));

        await PollerFor(Sample).PollOnceAsync(Ct);

        Assert.Equal("awaiting_answer", await _fixture.Scalar<string>("select status from tasks"));
        Assert.Equal(0, await _fixture.Scalar<int>("select count(*) from owner_commands"));
        Assert.Empty(await CommandKeysAsync());
    }

    [Fact]
    public async Task Comment_with_the_cade_marker_is_ignored()
    {
        await WaitingAsync("awaiting_answer");
        _fixture.Scenario.Host.AddComment(5, Comment(11, "Use the new API.\n\n<!-- cade key=task/1/attempt/1/post_comment -->"));

        await PollerFor(Sample).PollOnceAsync(Ct);

        Assert.Equal("awaiting_answer", await _fixture.Scalar<string>("select status from tasks"));
        Assert.Equal(0, await _fixture.Scalar<int>("select count(*) from owner_commands"));
        Assert.Empty(await CommandKeysAsync());
    }

    private async Task<string> PanelCommandAsync(string text, int attempt)
    {
        var purpose = OutboxPurpose.For("form", "first");
        var key = OutboxKeys.For(new TaskKey(await TaskIdAsync()), attempt, OutboxActionType.PostCommand, purpose);

        return $"{text}\n\n{CommandMarker.ForKey(key)}";
    }

    [Fact]
    public async Task A_command_of_the_panel_is_applied_without_its_marker()
    {
        await WaitingAsync("awaiting_answer", attempt: 2);
        var command = await PanelCommandAsync("Use the second file.", attempt: 2);
        _fixture.Scenario.Host.AddComment(5, Comment(11, command));

        await PollerFor(Sample).PollOnceAsync(Ct);

        Assert.Equal("queued", await _fixture.Scalar<string>("select status from tasks"));
        Assert.Equal("Use the second file.", await _fixture.Scalar<string>("select argument from owner_commands"));
        var spec = await _fixture.Scalar<string>("select spec from tasks");
        Assert.EndsWith(
            "\n## Answer from the owner (comment 11)\n> Use the second file.\n", spec, StringComparison.Ordinal);
        Assert.DoesNotContain("<!-- cade", spec);
    }

    [Fact]
    public async Task A_command_of_an_older_attempt_is_skipped()
    {
        await WaitingAsync("awaiting_answer", attempt: 2);
        var command = await PanelCommandAsync("Use the second file.", attempt: 1);
        _fixture.Scenario.Host.AddComment(5, Comment(11, command));

        await PollerFor(Sample).PollOnceAsync(Ct);

        Assert.Equal("awaiting_answer", await _fixture.Scalar<string>("select status from tasks"));
        Assert.Equal(0, await _fixture.Scalar<int>("select count(*) from owner_commands"));
        Assert.Empty(await CommandKeysAsync());
    }

    [Fact]
    public async Task Retry_command_requeues_with_its_hint()
    {
        await WaitingAsync("needs_human");
        _fixture.Scenario.Host.AddComment(5, Comment(12, "/retry use the new API"));

        await PollerFor(Sample).PollOnceAsync(Ct);

        Assert.Equal("queued", await _fixture.Scalar<string>("select status from tasks"));
        Assert.EndsWith(
            "\n## Retry hint from the owner (comment 12)\n> use the new API\n",
            await _fixture.Scalar<string>("select spec from tasks"),
            StringComparison.Ordinal);
        Assert.Equal(1, await _fixture.Scalar<int>("select count(*) from owner_commands where command = 'retry'"));
        var actions = await CommandActionsAsync();
        var reply = Assert.IsType<PostCommentPayload>(
            actions.Single(action => action.Type == OutboxActionType.PostComment).Payload);
        Assert.Equal(CommandReplies.RetryTaken, reply.Body);
        Assert.Equal(IssueTarget.Issue(5), reply.Target);
        Assert.Contains(
            actions,
            action => action.Type == OutboxActionType.RemoveLabels
                && action.Key.EndsWith("/command-12", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Retry_without_a_hint_adds_nothing_to_the_spec()
    {
        await WaitingAsync("needs_human");
        var before = await _fixture.Scalar<string>("select spec from tasks");
        _fixture.Scenario.Host.AddComment(5, Comment(12, "/retry"));

        await PollerFor(Sample).PollOnceAsync(Ct);

        Assert.Equal("queued", await _fixture.Scalar<string>("select status from tasks"));
        Assert.Equal(before, await _fixture.Scalar<string>("select spec from tasks"));
    }

    [Fact]
    public async Task Broken_harness_still_applies_commands()
    {
        await WaitingAsync("needs_human");
        _fixture.Scenario.Host.AddComment(5, Comment(12, "/retry use the new API"));
        _fixture.Scenario.Host.AddIssue(Issue(6));
        await EnqueueIssueTaskAsync(7);
        _fixture.Scenario.Host.AddIssue(Issue(8));
        await EnqueueIssueTaskAsync(8);
        await _fixture.Execute(
            "update tasks set status = 'awaiting_answer', state_since = @since::timestamptz where slug = 'sample-issue-8'",
            new { since = Since });
        _fixture.Scenario.WithHarnessFile(
            relativePath: "projects/sample/policy.json", content: """{ "defaultCategory": "Code" }""");

        var report = await PollerFor(Sample).PollOnceAsync(Ct);

        Assert.Equal(new IntakeReport(Issues: 0, Enqueued: 0, NotReady: 0, Closed: 1), report);
        Assert.Equal("queued", await _fixture.Scalar<string>("select status from tasks where slug = 'sample-issue-5'"));
        Assert.Equal(1, await _fixture.Scalar<int>("select count(*) from owner_commands where command = 'retry'"));
        Assert.Equal(3, await _fixture.Scalar<int>("select count(*) from tasks"));
        Assert.Equal(0, await _fixture.Scalar<int>("select count(*) from issues where number = 6"));
        Assert.Equal("closed", await _fixture.Scalar<string>("select status from tasks where slug = 'sample-issue-7'"));
        var keys = await _fixture.Strings("select idempotency_key from outbox_actions");
        Assert.Contains($"task/{await TaskIdAsync()}/attempt/1/post_comment/failure-report-{SinceEpoch}", keys);
        var repaired = await _fixture.Scalar<long>("select id from tasks where slug = 'sample-issue-8'");
        Assert.Contains($"task/{repaired}/attempt/0/add_labels/restore-{SinceEpoch}", keys);
    }

    // A dangling link passes the File.Exists check of the harness, so File.ReadAllText throws an IOException.
    [Fact]
    public async Task Unreadable_harness_file_skips_every_job_of_the_repository()
    {
        await WaitingAsync("needs_human");
        _fixture.Scenario.Host.AddComment(5, Comment(12, "/retry use the new API"));
        _fixture.Scenario.Host.AddIssue(Issue(6));
        await EnqueueIssueTaskAsync(7);
        _fixture.Scenario.Host.AddIssue(Issue(8));
        await EnqueueIssueTaskAsync(8);
        await _fixture.Execute(
            "update tasks set status = 'awaiting_answer', state_since = @since::timestamptz where slug = 'sample-issue-8'",
            new { since = Since });
        var harness = _fixture.Scenario.Services.GetRequiredService<IHarness>();
        var project = Path.Combine(harness.Location.Value, "projects", "sample");
        File.Delete(Path.Combine(project, "policy.json"));
        File.CreateSymbolicLink(Path.Combine(project, "policy.json"), Path.Combine(project, "absent.json"));
        var logs = new CapturingLoggerProvider();
        _fixture.Scenario.Services.GetRequiredService<ILoggerFactory>().AddProvider(logs);

        var report = await PollerFor(Sample).PollOnceAsync(Ct);

        var preflight = ActivatorUtilities.CreateInstance<HarnessPreflight>(_fixture.Scenario.Services);
        var thrown = Assert.ThrowsAny<IOException>(() => preflight.Check(RepositoryId.Parse(Sample)));
        Assert.IsNotType<InvalidInputException>(thrown);
        Assert.Equal(new IntakeReport(Issues: 0, Enqueued: 0, NotReady: 0, Closed: 0), report);
        Assert.Equal(0, await _fixture.Scalar<int>("select count(*) from issues where number = 6"));
        Assert.Equal(3, await _fixture.Scalar<int>("select count(*) from tasks"));
        Assert.Equal("needs_human", await _fixture.Scalar<string>("select status from tasks where slug = 'sample-issue-5'"));
        Assert.Equal("queued", await _fixture.Scalar<string>("select status from tasks where slug = 'sample-issue-7'"));
        Assert.Equal(0, await _fixture.Scalar<int>("select count(*) from owner_commands"));
        Assert.Empty(await _fixture.ActionsAsync());
        var failed = $"Intake of test/sample failed: {thrown.Message}";
        Assert.Single(logs.Entries, entry => entry.Message.Contains(failed, StringComparison.Ordinal));
        Assert.DoesNotContain(logs.Entries, entry => entry.Message.Contains("harness file problem", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Fix_command_on_the_pull_request_requeues_a_delivered_task()
    {
        await DeliveredAsync(pullRequest: 7);
        _fixture.Scenario.Host.AddComment(7, Comment(13, "/fix shorten it"));

        await PollerFor(Sample).PollOnceAsync(Ct);

        Assert.Equal("queued", await _fixture.Scalar<string>("select status from tasks"));
        Assert.EndsWith(
            "\n## Changes requested by the owner (comment 13)\n> shorten it\n",
            await _fixture.Scalar<string>("select spec from tasks"),
            StringComparison.Ordinal);
        Assert.Equal(1, await _fixture.Scalar<int>("select count(*) from owner_commands where command = 'fix'"));
        var actions = await CommandActionsAsync();
        var removal = Assert.IsType<RemoveLabelsPayload>(
            actions.Single(action => action.Type == OutboxActionType.RemoveLabels).Payload);
        Assert.Equal(IssueTarget.Issue(7), removal.Target);
        Assert.Equal([WritableLabel.AwaitingOwner], removal.Labels);
        var reply = Assert.IsType<PostCommentPayload>(
            actions.Single(action => action.Type == OutboxActionType.PostComment).Payload);
        Assert.Equal(IssueTarget.Issue(7), reply.Target);
        Assert.Equal(CommandReplies.FixTaken, reply.Body);
        Assert.Equal(1, _fixture.Scenario.Host.Calls("ListCommentsAsync"));
    }

    [Fact]
    public async Task Fix_command_on_the_issue_gets_one_reply_and_changes_nothing()
    {
        await WaitingAsync("needs_human");
        _fixture.Scenario.Host.AddComment(5, Comment(14, "/fix shorten it"));
        var poller = PollerFor(Sample);

        await poller.PollOnceAsync(Ct);
        await poller.PollOnceAsync(Ct);

        Assert.Equal("needs_human", await _fixture.Scalar<string>("select status from tasks"));
        Assert.Equal(0, await _fixture.Scalar<int>("select count(*) from owner_commands"));
        var action = Assert.Single(await CommandActionsAsync());
        var reply = Assert.IsType<PostCommentPayload>(action.Payload);
        Assert.Equal(IssueTarget.Issue(5), reply.Target);
        Assert.Equal(CommandReplies.Ignored("/fix works on CADE's pull request while it is open"), reply.Body);
        Assert.EndsWith("/post_comment/ignored-14", action.Key, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Retry_on_the_pull_request_gets_one_reply_there()
    {
        await DeliveredAsync(pullRequest: 7);
        _fixture.Scenario.Host.AddComment(7, Comment(15, "/retry"));

        await PollerFor(Sample).PollOnceAsync(Ct);

        Assert.Equal("delivered", await _fixture.Scalar<string>("select status from tasks"));
        var reply = Assert.IsType<PostCommentPayload>(Assert.Single(await CommandActionsAsync()).Payload);
        Assert.Equal(IssueTarget.Issue(7), reply.Target);
        Assert.Equal(CommandReplies.Ignored("/retry works on the issue of a task that needs you"), reply.Body);
    }

    [Fact]
    public async Task Retry_while_waiting_for_an_answer_gets_one_reply()
    {
        await WaitingAsync("awaiting_answer");
        _fixture.Scenario.Host.AddComment(5, Comment(16, "/retry"));

        await PollerFor(Sample).PollOnceAsync(Ct);

        Assert.Equal("awaiting_answer", await _fixture.Scalar<string>("select status from tasks"));
        var reply = Assert.IsType<PostCommentPayload>(Assert.Single(await CommandActionsAsync()).Payload);
        Assert.Equal(CommandReplies.Ignored("/retry works on the issue of a task that needs you"), reply.Body);
    }

    [Fact]
    public async Task Unknown_command_gets_one_reply()
    {
        await WaitingAsync("awaiting_answer");
        _fixture.Scenario.Host.AddComment(5, Comment(17, "/merge now"));
        var poller = PollerFor(Sample);

        await poller.PollOnceAsync(Ct);
        await poller.PollOnceAsync(Ct);

        Assert.Equal("awaiting_answer", await _fixture.Scalar<string>("select status from tasks"));
        var reply = Assert.IsType<PostCommentPayload>(Assert.Single(await CommandActionsAsync()).Payload);
        Assert.Equal(
            CommandReplies.Ignored("`/merge` is not a command CADE knows, it knows /retry, /fix, /approve and /reject"),
            reply.Body);
    }

    [Fact]
    public async Task Invalid_fix_gets_one_reply_on_the_pull_request()
    {
        await DeliveredAsync(pullRequest: 7);
        _fixture.Scenario.Host.AddComment(7, Comment(18, "/fix"));

        await PollerFor(Sample).PollOnceAsync(Ct);

        Assert.Equal("delivered", await _fixture.Scalar<string>("select status from tasks"));
        var reply = Assert.IsType<PostCommentPayload>(Assert.Single(await CommandActionsAsync()).Payload);
        Assert.Equal(IssueTarget.Issue(7), reply.Target);
        Assert.Equal(CommandReplies.Ignored("/fix needs a description of the change"), reply.Body);
    }

    [Fact]
    public async Task Unknown_command_word_is_posted_as_inline_code()
    {
        await WaitingAsync("awaiting_answer");
        _fixture.Scenario.Host.AddComment(5, Comment(17, "/![x](https://example.invalid/p.png)"));

        await PollerFor(Sample).PollOnceAsync(Ct);

        var reply = Assert.IsType<PostCommentPayload>(Assert.Single(await CommandActionsAsync()).Payload);
        Assert.StartsWith(
            "CADE ignored this comment, `/![x](https://example.invalid/p.png)` is not a command",
            reply.Body,
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task Unknown_command_word_with_backticks_cannot_close_its_code_span()
    {
        await WaitingAsync("awaiting_answer");
        _fixture.Scenario.Host.AddComment(5, Comment(17, "/x`![a](https://host/?d=1)` tail"));

        await PollerFor(Sample).PollOnceAsync(Ct);

        var reply = Assert.IsType<PostCommentPayload>(Assert.Single(await CommandActionsAsync()).Payload);
        Assert.Equal(
            "CADE ignored this comment, `` /x`![a](https://host/?d=1)` `` is not a command CADE knows, "
            + "it knows /retry, /fix, /approve and /reject",
            reply.Body);
    }

    [Fact]
    public async Task Oversize_plain_comment_gets_no_reply_on_a_failed_task()
    {
        await WaitingAsync("needs_human");
        _fixture.Scenario.Host.AddComment(5, Comment(19, new string('a', OwnerComment.MaxTextBytes + 1)));

        await PollerFor(Sample).PollOnceAsync(Ct);

        Assert.Empty(await CommandKeysAsync());
    }

    [Fact]
    public async Task Oversize_plain_comment_gets_no_reply_on_the_pull_request()
    {
        await DeliveredAsync(pullRequest: 7);
        _fixture.Scenario.Host.AddComment(7, Comment(19, new string('a', OwnerComment.MaxTextBytes + 1)));

        await PollerFor(Sample).PollOnceAsync(Ct);

        Assert.Empty(await CommandKeysAsync());
    }

    [Fact]
    public async Task Oversize_answer_gets_one_reply()
    {
        await WaitingAsync("awaiting_answer");
        _fixture.Scenario.Host.AddComment(5, Comment(19, new string('a', OwnerComment.MaxTextBytes + 1)));

        await PollerFor(Sample).PollOnceAsync(Ct);

        var reply = Assert.IsType<PostCommentPayload>(Assert.Single(await CommandActionsAsync()).Payload);
        Assert.Equal(CommandReplies.Ignored("the comment is over 8 KiB"), reply.Body);
        Assert.Equal("awaiting_answer", await _fixture.Scalar<string>("select status from tasks"));
    }

    [Fact]
    public async Task Oversize_command_gets_one_reply_in_every_listening_state()
    {
        await WaitingAsync("needs_human");
        _fixture.Scenario.Host.AddComment(5, Comment(19, "/retry " + new string('a', OwnerComment.MaxTextBytes)));

        await PollerFor(Sample).PollOnceAsync(Ct);

        var reply = Assert.IsType<PostCommentPayload>(Assert.Single(await CommandActionsAsync()).Payload);
        Assert.Equal(CommandReplies.Ignored("the comment is over 8 KiB"), reply.Body);
    }

    [Fact]
    public async Task Closing_remark_on_a_closed_issue_gets_no_reply()
    {
        var host = _fixture.Scenario.Host;
        await WaitingAsync("awaiting_answer");
        host.SetIssueState(5, IssueState.Closed);
        host.AddComment(5, Comment(11, "Closing this, never mind."));

        var report = await PollerFor(Sample).PollOnceAsync(Ct);

        Assert.Equal(new IntakeReport(0, 0, 0, 1), report);
        Assert.Equal("closed", await _fixture.Scalar<string>("select status from tasks"));
        Assert.Equal(0, host.Calls("ListCommentsAsync"));
        Assert.Empty(await CommandKeysAsync());
    }

    [Fact]
    public async Task Task_whose_issue_lost_the_label_keeps_listening()
    {
        var host = _fixture.Scenario.Host;
        await WaitingAsync("awaiting_answer");
        host.AddIssue(Issue(5, labels: []));
        host.AddComment(5, Comment(11, "Use the new API."));

        await PollerFor(Sample).PollOnceAsync(Ct);

        Assert.Equal("queued", await _fixture.Scalar<string>("select status from tasks"));
    }

    [Fact]
    public async Task Plain_comment_on_a_failed_task_gets_no_reply()
    {
        await WaitingAsync("needs_human");
        _fixture.Scenario.Host.AddComment(5, Comment(19, "Thanks, I will look at it."));

        await PollerFor(Sample).PollOnceAsync(Ct);

        Assert.Equal("needs_human", await _fixture.Scalar<string>("select status from tasks"));
        Assert.Empty(await CommandKeysAsync());
    }

    [Fact]
    public async Task Plain_comment_on_the_pull_request_gets_no_reply()
    {
        await DeliveredAsync(pullRequest: 7);
        _fixture.Scenario.Host.AddComment(7, Comment(19, "Looks fine so far."));

        await PollerFor(Sample).PollOnceAsync(Ct);

        Assert.Equal("delivered", await _fixture.Scalar<string>("select status from tasks"));
        Assert.Empty(await CommandKeysAsync());
    }

    [Fact]
    public async Task Only_the_first_command_of_a_pass_acts()
    {
        await WaitingAsync("needs_human");
        _fixture.Scenario.Host.AddComment(5, Comment(21, "/retry first hint", minutesAfter: 5));
        _fixture.Scenario.Host.AddComment(5, Comment(22, "/retry second hint", minutesAfter: 6));

        await PollerFor(Sample).PollOnceAsync(Ct);

        Assert.Equal("queued", await _fixture.Scalar<string>("select status from tasks"));
        var spec = await _fixture.Scalar<string>("select spec from tasks");
        Assert.Contains("first hint", spec, StringComparison.Ordinal);
        Assert.DoesNotContain("second hint", spec, StringComparison.Ordinal);
        Assert.Equal(21L, await _fixture.Scalar<long>("select comment_id from owner_commands"));
        Assert.All(await CommandActionsAsync(), action => Assert.EndsWith("/command-21", action.Key, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Comments_are_taken_oldest_first()
    {
        await WaitingAsync("needs_human");
        _fixture.Scenario.Host.AddComment(5, Comment(31, "/retry later hint", minutesAfter: 9));
        _fixture.Scenario.Host.AddComment(5, Comment(30, "/retry earlier hint", minutesAfter: 2));

        await PollerFor(Sample).PollOnceAsync(Ct);

        Assert.Equal(30L, await _fixture.Scalar<long>("select comment_id from owner_commands"));
    }

    [Fact]
    public async Task Edited_comment_acts_once()
    {
        var host = _fixture.Scenario.Host;
        await WaitingAsync("needs_human");
        host.AddComment(5, Comment(12, "/retry use the new API"));
        var poller = PollerFor(Sample);
        await poller.PollOnceAsync(Ct);
        var spec = await _fixture.Scalar<string>("select spec from tasks");
        var actions = await CommandActionsAsync();

        await SetTaskAsync("needs_human");
        await poller.PollOnceAsync(Ct);

        Assert.Equal("needs_human", await _fixture.Scalar<string>("select status from tasks"));
        Assert.Equal(1, await _fixture.Scalar<int>("select count(*) from owner_commands"));
        Assert.Equal(spec, await _fixture.Scalar<string>("select spec from tasks"));
        Assert.Equal(actions.Count, (await CommandActionsAsync()).Count);
        Assert.Equal(2, host.Calls("ListCommentsAsync"));
    }

    [Fact]
    public async Task Command_on_a_task_that_moved_on_gets_a_reply_with_its_state()
    {
        var host = _fixture.Scenario.Host;
        await WaitingAsync("awaiting_answer");
        host.AddComment(5, Comment(11, "Use the new API."));
        host.BeforeListComments = () => _fixture.Execute("update tasks set status = 'queued', state_since = now()");

        await PollerFor(Sample).PollOnceAsync(Ct);

        Assert.Equal("queued", await _fixture.Scalar<string>("select status from tasks"));
        Assert.Equal(0, await _fixture.Scalar<int>("select count(*) from owner_commands"));
        var reply = Assert.IsType<PostCommentPayload>(Assert.Single(await CommandActionsAsync()).Payload);
        Assert.Equal(CommandReplies.Ignored("the task is now queued"), reply.Body);
    }

    [Fact]
    public async Task Command_on_a_task_that_started_another_attempt_is_not_applied()
    {
        var host = _fixture.Scenario.Host;
        await WaitingAsync("needs_human");
        host.AddComment(5, Comment(12, "/retry"));
        host.BeforeListComments = () => _fixture.Execute("update tasks set attempt = attempt + 1");

        await PollerFor(Sample).PollOnceAsync(Ct);

        Assert.Equal("needs_human", await _fixture.Scalar<string>("select status from tasks"));
        Assert.Equal(0, await _fixture.Scalar<int>("select count(*) from owner_commands"));
        var reply = Assert.IsType<PostCommentPayload>(Assert.Single(await CommandActionsAsync()).Payload);
        Assert.Equal(CommandReplies.Ignored("the task is now needs_human"), reply.Body);
    }

    [Theory]
    [InlineData("queued")]
    [InlineData("delivering")]
    [InlineData("closed")]
    public async Task Task_that_does_not_listen_costs_no_comment_request(string status)
    {
        await WaitingAsync(status);
        _fixture.Scenario.Host.AddComment(5, Comment(11, "/retry"));

        await PollerFor(Sample).PollOnceAsync(Ct);

        Assert.Equal(0, _fixture.Scenario.Host.Calls("ListCommentsAsync"));
        Assert.Empty(await CommandKeysAsync());
    }

    [Theory]
    [InlineData("merged")]
    [InlineData("closed")]
    public async Task Delivered_task_with_a_finished_pull_request_is_not_listened_to(string mergeState)
    {
        await DeliveredAsync(pullRequest: 7, mergeState: mergeState);
        _fixture.Scenario.Host.AddComment(7, Comment(13, "/fix shorten it"));

        await PollerFor(Sample).PollOnceAsync(Ct);

        Assert.Equal("delivered", await _fixture.Scalar<string>("select status from tasks"));
        Assert.Equal(0, _fixture.Scenario.Host.Calls("ListCommentsAsync"));
        Assert.Empty(await CommandKeysAsync());
    }

    [Fact]
    public async Task Failing_comment_list_does_not_stop_the_next_task()
    {
        var host = _fixture.Scenario.Host;
        host.AddIssue(Issue(5));
        host.AddIssue(Issue(6));
        await EnqueueIssueTaskAsync(5);
        await EnqueueIssueTaskAsync(6);
        await _fixture.Execute(
            "update tasks set status = 'awaiting_answer', attempt = 1, state_since = @since::timestamptz", new { since = Since });
        host.AddComment(6, Comment(11, "Use the new API."));
        var lists = 0;
        host.BeforeListComments = () =>
            lists++ == 0 ? Task.FromException(new InvalidOperationException("boom")) : Task.CompletedTask;

        await PollerFor(Sample).PollOnceAsync(Ct);

        Assert.Equal(1, host.Calls("ListCommentsAsync"));
        Assert.Equal("awaiting_answer", await _fixture.Scalar<string>("select status from tasks where slug = 'sample-issue-5'"));
        Assert.Equal("queued", await _fixture.Scalar<string>("select status from tasks where slug = 'sample-issue-6'"));
    }

    private static IssueSnapshot Issue(
        int number,
        string title = Title,
        string body = ReadyBody,
        HostUser? author = null,
        IReadOnlyList<string>? labels = null,
        bool isPullRequest = false) =>
        new(
            number,
            title,
            body,
            IssueState.Open,
            author ?? new HostUser(1, "owner"),
            labels ?? [AgentLabels.Start],
            isPullRequest);

    private IssuePoller PollerFor(params string[] repositories)
    {
        var services = _fixture.Scenario.Services;
        var failureReports = ActivatorUtilities.CreateInstance<FailureReports>(services);
        var preflight = ActivatorUtilities.CreateInstance<HarnessPreflight>(services);
        return ActivatorUtilities.CreateInstance<IssuePoller>(
            services,
            Options.Create(new IntakeOptions
            {
                Repositories = [.. repositories.Select(repository => new IntakeRepository { Repository = repository })],
            }),
            ActivatorUtilities.CreateInstance<IssueIngest>(services, preflight),
            ActivatorUtilities.CreateInstance<IssueClosures>(services),
            ActivatorUtilities.CreateInstance<FindingVerdicts>(services),
            failureReports,
            ActivatorUtilities.CreateInstance<LabelRepairs>(services, failureReports),
            ActivatorUtilities.CreateInstance<OwnerCommands>(services, failureReports));
    }

    private Task EnqueueIssueTaskAsync(int number) =>
        _fixture.EnqueueIssueTaskAsync(number, $"# {Title}\n\n{ReadyBody}", [AgentLabels.Start]);
}
