using System.Diagnostics.CodeAnalysis;
using System.Runtime.Versioning;
using System.Text.RegularExpressions;
using Cade.Application.Composition;
using Cade.Application.Delivery;
using Cade.Application.Delivery.PullRequests;
using Cade.Application.Intake.Labels;
using Cade.Application.Intake.PostedComments;
using Cade.Application.Outbox;
using Cade.Application.Outbox.Comments;
using Cade.Application.Outbox.Dispatch;
using Cade.Application.Outbox.Issues;
using Cade.Application.Outbox.Labels;
using Cade.Application.Outbox.PullRequests;
using Cade.Application.Prompts;
using Cade.Application.Ports;
using Cade.Application.Ports.Repositories;
using Cade.Application.Ports.Runs;
using Cade.Application.Queue.Leases;
using Cade.Application.Tasks;
using Cade.Application.Tasks.Stages;
using Cade.Application.Verification.Changes;
using Cade.Domain.Errors;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;
using Cade.Domain.Runs.Record;
using Cade.Domain.Secrets;
using Cade.Domain.Tasks;
using Cade.Domain.Tasks.Lifecycle;
using Cade.Domain.Workspaces;
using LibGit2Sharp;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Cade.Tests.Application.Tasks;

[Trait("Category", "Postgres")]
[SupportedOSPlatform("linux")]
public sealed class TaskPipelineTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Fake_success_reaches_delivering_with_push_and_pull_request_actions()
    {
        await using var fixture = await PipelineFixture.CreateAsync(RunScenario.InProcess().AgentEditsTheReadme());
        var claim = await fixture.EnqueueAndClaimAsync("pipeline-success");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.Delivering, state);
        Assert.Equal("delivering", await fixture.Scalar<string>("select status from tasks"));
        Assert.Null(await fixture.Scalar<string>("select lease_owner from tasks"));
        var runId = PipelineFixture.RunIdOf("pipeline-success");
        var actions = await fixture.ActionsAsync();
        Assert.Equal([1, 2, 3, 4, 5], actions.Select(action => action.Seq));
        var push = Assert.IsType<PushBranchPayload>(actions[0].Payload);
        using (var gitDirectory = new Repository(fixture.Scenario.GitDirectoryOf(runId)))
        {
            Assert.Equal(gitDirectory.Branches["agent/pipeline-success"].Tip.Sha, push.Commit.Value);
        }

        Assert.Equal("agent/pipeline-success", push.Branch.Value);
        Assert.Equal(OutboxActionType.PushBranch, actions[0].Type);
        Assert.Equal(OutboxActionType.OpenPullRequest, actions[1].Type);
        var draft = Assert.IsType<OpenPullRequestPayload>(actions[1].Payload).Draft;
        Assert.Equal("agent/pipeline-success", draft.Head.Value);
        Assert.Equal("main", draft.Base.Value);
        Assert.Equal(RunScenario.TaskTitle, draft.Title.Value);
        Assert.StartsWith("## Task\n\nKind: chore.\n\n" + RunScenario.ValidTask.TrimEnd(), draft.Body);
        Assert.Contains("## What changed\n\n```text\nA fake-change.txt (+1 -0)\n```\n", draft.Body);
        Assert.Contains("| Kind | chore |", draft.Body);
        Assert.Contains(runId, draft.Body);
        Assert.Contains("| Runtime | ", draft.Body);
        Assert.Contains("| Checks | `passed: ok` |", draft.Body);
        Assert.Contains("| Review | approved, merge as is |", draft.Body);
        Assert.Contains("| Policy gate | change, no rule fired, level Ask |", draft.Body);
        Assert.Equal("implement,review", await fixture.Scalar<string>("select string_agg(kind, ',' order by kind) from runs"));
        Assert.Equal("committed", await fixture.Scalar<string>("select outcome from runs where kind = 'implement'"));
        Assert.Equal(WorkspaceState.Deleted, fixture.Scenario.WorkspaceStateOf(runId));
        Assert.False(fixture.Scenario.GitDirectoriesAreEmpty);
    }

    [Fact]
    public async Task Agent_without_changes_ends_in_needs_human()
    {
        await using var fixture = await PipelineFixture.CreateAsync(RunScenario.InProcess().AgentChangesNothing());
        var claim = await fixture.EnqueueAndClaimAsync("pipeline-nochange");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.NeedsHuman, state);
        Assert.Equal("agent made no changes", await fixture.Scalar<string>("select status_reason from tasks"));
        Assert.Empty(await fixture.ActionsAsync());
        Assert.Equal(WorkspaceState.Deleted, fixture.Scenario.WorkspaceStateOf(PipelineFixture.RunIdOf("pipeline-nochange")));
        Assert.True(fixture.Scenario.GitDirectoriesAreEmpty);
    }

    [Fact]
    public async Task Failed_agent_ends_in_needs_human_with_an_archived_workspace()
    {
        await using var fixture = await PipelineFixture.CreateAsync(RunScenario.InProcess().AgentFails());
        var claim = await fixture.EnqueueAndClaimAsync("pipeline-failed");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.NeedsHuman, state);
        Assert.StartsWith("agent failed", await fixture.Scalar<string>("select status_reason from tasks"));
        Assert.Equal(WorkspaceState.Archived, fixture.Scenario.WorkspaceStateOf(PipelineFixture.RunIdOf("pipeline-failed")));
        Assert.True(fixture.Scenario.GitDirectoriesAreEmpty);
        Assert.Equal("agent_failed", await fixture.Scalar<string>("select outcome from runs"));
    }

    [Fact]
    public async Task Hanging_agent_times_out_into_needs_human()
    {
        await using var fixture = await PipelineFixture.CreateAsync(RunScenario.InProcess().AgentNeverFinishes());
        var claim = await fixture.EnqueueAndClaimAsync("pipeline-hang");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.NeedsHuman, state);
        Assert.Equal("agent timed out", await fixture.Scalar<string>("select status_reason from tasks"));
        Assert.Equal(WorkspaceState.Archived, fixture.Scenario.WorkspaceStateOf(PipelineFixture.RunIdOf("pipeline-hang")));
    }

    [Fact]
    public async Task Commit_with_a_secret_ends_in_needs_human_without_actions()
    {
        await using var fixture = await PipelineFixture.CreateAsync(RunScenario.InProcess().AgentCommitsTheClaudeToken());
        var claim = await fixture.EnqueueAndClaimAsync("pipeline-leak");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.NeedsHuman, state);
        Assert.Equal(
            "secret found in commit: CLAUDE_CODE_OAUTH_TOKEN", await fixture.Scalar<string>("select status_reason from tasks"));
        Assert.DoesNotContain(RunScenario.ClaudeToken, await fixture.Scalar<string>("select to_jsonb(t)::text from tasks t"));
        Assert.DoesNotContain(RunScenario.ClaudeToken, await fixture.Scalar<string>("select to_jsonb(r)::text from runs r"));
        Assert.Empty(await fixture.ActionsAsync());
    }

    [Fact]
    public async Task Lost_lease_ends_the_attempt_without_writing_the_task()
    {
        await using var fixture = await PipelineFixture.CreateAsync(
            RunScenario.InProcess().AgentNeverFinishes(timeoutSeconds: 60));
        var claim = await fixture.EnqueueAndClaimAsync("pipeline-lost");
        using var cancellation = new CancellationTokenSource();

        var running = fixture.Pipeline.RunAsync(claim, cancellation.Token);
        await fixture.Scenario.Sandbox!.FirstLineSent.WaitAsync(TimeSpan.FromSeconds(30), Ct);
        await fixture.Execute("update tasks set attempt = attempt + 1, lease_owner = 'thief'");
        await cancellation.CancelAsync();
        var state = await running;

        Assert.Null(state);
        Assert.Equal("thief", await fixture.Scalar<string>("select lease_owner from tasks"));
        Assert.Equal("running", await fixture.Scalar<string>("select status from tasks"));
        Assert.Empty(await fixture.ActionsAsync());
    }

    [Fact]
    public async Task Cancelled_attempt_returns_the_task_to_queued()
    {
        await using var fixture = await PipelineFixture.CreateAsync(
            RunScenario.InProcess().AgentNeverFinishes(timeoutSeconds: 60));
        var claim = await fixture.EnqueueAndClaimAsync("pipeline-cancel");
        using var cancellation = new CancellationTokenSource();

        var running = fixture.Pipeline.RunAsync(claim, cancellation.Token);
        await fixture.Scenario.Sandbox!.FirstLineSent.WaitAsync(TimeSpan.FromSeconds(30), Ct);
        await cancellation.CancelAsync();
        var state = await running;

        Assert.Equal(TaskState.Queued, state);
        Assert.Equal("queued", await fixture.Scalar<string>("select status from tasks"));
        Assert.Equal(1, await fixture.Scalar<int>("select attempt from tasks"));
        Assert.Equal(4, await fixture.Scalar<int>("select max_attempt from tasks"));
        Assert.True(await fixture.Scalar<bool>("select available_at <= now() from tasks"));
        Assert.Equal(WorkspaceState.Archived, fixture.Scenario.WorkspaceStateOf(PipelineFixture.RunIdOf("pipeline-cancel")));
    }

    [Fact]
    public async Task Stop_on_the_last_attempt_requeues_instead_of_parking()
    {
        await using var fixture = await PipelineFixture.CreateAsync(
            RunScenario.InProcess().AgentNeverFinishes(timeoutSeconds: 60));
        await fixture.EnqueueAsync("pipeline-stop-last");
        await fixture.Execute("update tasks set max_attempt = 1");
        var claim = await fixture.ClaimAsync();
        using var cancellation = new CancellationTokenSource();

        var running = fixture.Pipeline.RunAsync(claim, cancellation.Token);
        await fixture.Scenario.Sandbox!.FirstLineSent.WaitAsync(TimeSpan.FromSeconds(30), Ct);
        await cancellation.CancelAsync();
        var state = await running;

        Assert.Equal(TaskState.Queued, state);
        Assert.Equal("queued", await fixture.Scalar<string>("select status from tasks"));
        Assert.Equal(2, await fixture.Scalar<int>("select max_attempt from tasks"));
        Assert.Equal("attempt cancelled", await fixture.Scalar<string>("select status_reason from tasks"));
    }

    [Fact]
    public async Task Stop_reported_by_a_later_step_spends_no_attempt()
    {
        using var stop = new CancellationTokenSource();
        await using var fixture = await PipelineFixture.CreateAsync(
            RunScenario.InProcess().AgentEditsTheReadme(),
            services =>
            {
                services.RemoveAll<ITaskStage>();
                services.AddSingleton<ITaskStage>(provider => ActivatorUtilities.CreateInstance<RunningStage>(provider));
                services.AddSingleton<ITaskStage>(new ResultStep(TaskState.Verifying, new StageResult.Cancelled(), stop));
            });
        var claim = await fixture.EnqueueAndClaimAsync("pipeline-stop-later");

        var state = await fixture.Pipeline.RunAsync(claim, stop.Token);

        Assert.True(stop.IsCancellationRequested);
        Assert.Equal(TaskState.Queued, state);
        Assert.Equal("queued", await fixture.Scalar<string>("select status from tasks"));
        Assert.Equal(4, await fixture.Scalar<int>("select max_attempt from tasks"));
        Assert.Equal("attempt cancelled", await fixture.Scalar<string>("select status_reason from tasks"));
        Assert.True(fixture.Scenario.GitDirectoriesAreEmpty);
    }

    [Fact]
    public async Task Cancelled_result_without_a_stop_still_counts()
    {
        await using var fixture = await PipelineFixture.CreateAsync(
            RunScenario.InProcess().AgentEditsTheReadme(),
            services =>
            {
                services.RemoveAll<ITaskStage>();
                services.AddSingleton<ITaskStage>(provider => ActivatorUtilities.CreateInstance<RunningStage>(provider));
                services.AddSingleton<ITaskStage>(new ResultStep(TaskState.Verifying, new StageResult.Cancelled()));
            });
        var claim = await fixture.EnqueueAndClaimAsync("pipeline-no-stop");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.Queued, state);
        Assert.Equal("queued", await fixture.Scalar<string>("select status from tasks"));
        Assert.Equal(3, await fixture.Scalar<int>("select max_attempt from tasks"));
        Assert.Equal("attempt cancelled", await fixture.Scalar<string>("select status_reason from tasks"));
    }

    [Fact]
    public async Task Transition_takes_its_path()
    {
        var action = new NewOutboxAction(
            OutboxActionType.AddLabels,
            new AddLabelsPayload(RepositoryId.Parse("test/sample"), IssueTarget.Issue(1), [WritableLabel.AwaitingOwner]));
        await using var fixture = await PipelineFixture.CreateAsync(
            RunScenario.InProcess(),
            services =>
            {
                services.RemoveAll<ITaskStage>();
                services.AddSingleton<ITaskStage>(
                    new ResultStep(TaskState.Running, new StageResult.Transition(TaskState.NeedsHuman, "handed over", [action])));
            });
        var claim = await fixture.EnqueueAndClaimAsync("pipeline-transition");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.NeedsHuman, state);
        Assert.Equal("needs_human", await fixture.Scalar<string>("select status from tasks"));
        Assert.Equal("handed over", await fixture.Scalar<string>("select status_reason from tasks"));
        Assert.Equal(OutboxActionType.AddLabels, Assert.Single(await fixture.ActionsAsync()).Type);
    }

    [Fact]
    public async Task Requeue_takes_its_path()
    {
        await using var fixture = await PipelineFixture.CreateAsync(
            RunScenario.InProcess(),
            services =>
            {
                services.RemoveAll<ITaskStage>();
                services.AddSingleton<ITaskStage>(
                    new ResultStep(
                        TaskState.Running, new StageResult.Requeue("try again", TimeSpan.FromSeconds(60), SpendsAttempt: true)));
            });
        var claim = await fixture.EnqueueAndClaimAsync("pipeline-requeue");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.Queued, state);
        Assert.Equal("queued", await fixture.Scalar<string>("select status from tasks"));
        Assert.Equal("try again", await fixture.Scalar<string>("select status_reason from tasks"));
        Assert.Equal(3, await fixture.Scalar<int>("select max_attempt from tasks"));
        Assert.True(await fixture.Scalar<bool>("select available_at > now() + interval '55 seconds' from tasks"));
    }

    [Fact]
    public async Task Deliver_takes_its_path()
    {
        await using var fixture = await PipelineFixture.CreateAsync(RunScenario.InProcess().AgentEditsTheReadme());
        var claim = await fixture.EnqueueAndClaimAsync("pipeline-deliver");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.Delivering, state);
        Assert.Equal("delivering", await fixture.Scalar<string>("select status from tasks"));
        Assert.Null(await fixture.Scalar<string>("select lease_owner from tasks"));
        var actions = await fixture.ActionsAsync();
        Assert.Equal(OutboxActionType.PushBranch, actions[0].Type);
        Assert.Equal(OutboxActionType.OpenPullRequest, actions[1].Type);
        Assert.False(fixture.Scenario.GitDirectoriesAreEmpty);
    }

    [Fact]
    public async Task Cancelled_takes_its_path()
    {
        using var stop = new CancellationTokenSource();
        await using var fixture = await PipelineFixture.CreateAsync(
            RunScenario.InProcess(),
            services =>
            {
                services.RemoveAll<ITaskStage>();
                services.AddSingleton<ITaskStage>(new ResultStep(TaskState.Running, new StageResult.Cancelled(), stop));
            });
        await fixture.EnqueueAsync("pipeline-cancelled");
        await fixture.Execute("update tasks set max_attempt = 1");
        var claim = await fixture.ClaimAsync();

        var state = await fixture.Pipeline.RunAsync(claim, stop.Token);

        Assert.Equal(TaskState.Queued, state);
        Assert.Equal("queued", await fixture.Scalar<string>("select status from tasks"));
        Assert.Equal(2, await fixture.Scalar<int>("select max_attempt from tasks"));
        Assert.Equal("attempt cancelled", await fixture.Scalar<string>("select status_reason from tasks"));
        Assert.True(await fixture.Scalar<bool>("select available_at <= now() from tasks"));
    }

    [Fact]
    public async Task Stop_does_not_spend_the_attempt()
    {
        using var stop = new CancellationTokenSource();
        await using var fixture = await PipelineFixture.CreateAsync(
            RunScenario.InProcess(),
            services =>
            {
                services.RemoveAll<ITaskStage>();
                services.AddSingleton<ITaskStage>(new StoppingStep(TaskState.Running, stop));
            });
        await fixture.EnqueueAsync("pipeline-stop-budget");
        await fixture.Execute("update tasks set max_attempt = 1");
        var claim = await fixture.ClaimAsync();

        var state = await fixture.Pipeline.RunAsync(claim, stop.Token);

        Assert.Equal(TaskState.Queued, state);
        Assert.Equal(1, await fixture.Scalar<int>("select attempt from tasks"));
        Assert.Equal(2, await fixture.Scalar<int>("select max_attempt from tasks"));
        Assert.Equal("attempt cancelled", await fixture.Scalar<string>("select status_reason from tasks"));
    }

    [Fact]
    public async Task Error_before_the_agent_requeues_with_a_delay()
    {
        await using var fixture = await PipelineFixture.CreateAsync(RunScenario.InProcess().WorkspaceCannotBeCreated("boom"));
        var claim = await fixture.EnqueueAndClaimAsync("pipeline-early");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.Queued, state);
        Assert.Equal(
            "orchestrator error before the agent: boom", await fixture.Scalar<string>("select status_reason from tasks"));
        Assert.True(await fixture.Scalar<bool>("select available_at > now() + interval '55 seconds' from tasks"));
        Assert.Equal("orchestrator_error", await fixture.Scalar<string>("select outcome from runs"));
    }

    [Fact]
    public async Task Error_before_the_agent_at_the_limit_goes_to_needs_human()
    {
        await using var fixture = await PipelineFixture.CreateAsync(RunScenario.InProcess().WorkspaceCannotBeCreated("boom"));
        await fixture.EnqueueAsync("pipeline-limit");
        await fixture.Execute("update tasks set max_attempt = 1");
        var claim = await fixture.ClaimAsync();

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.NeedsHuman, state);
        Assert.EndsWith(", no attempts left", await fixture.Scalar<string>("select status_reason from tasks"));
    }

    [Fact]
    public async Task Missing_project_harness_requeues_before_any_sandbox()
    {
        await using var fixture = await PipelineFixture.CreateAsync(RunScenario.InProcess().AgentEditsTheReadme());
        var claim = await fixture.EnqueueAndClaimAsync("pipeline-absent", "test/absent");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.Queued, state);
        Assert.StartsWith(
            "orchestrator error before the agent: ", await fixture.Scalar<string>("select status_reason from tasks"));
        Assert.Empty(fixture.Scenario.Sandbox!.Started);
        Assert.True(fixture.Scenario.RunsIsEmpty);
    }

    [Fact]
    public async Task Preparation_error_is_redacted_before_it_is_stored()
    {
        await using var fixture = await PipelineFixture.CreateAsync(RunScenario.InProcess().AgentEditsTheReadme());
        var claim = await fixture.EnqueueAndClaimAsync("pipeline-redacted", $"test/{RunScenario.GitHubToken}");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.Queued, state);
        var reason = await fixture.Scalar<string>("select status_reason from tasks");
        Assert.StartsWith("orchestrator error before the agent: ", reason);
        Assert.Contains("***", reason);
        Assert.DoesNotContain(RunScenario.GitHubToken, reason);
    }

    [Fact]
    public async Task Implement_with_an_oversized_prompt_requeues_with_a_delay()
    {
        var scenario = RunScenario.InProcess().AgentEditsTheReadme()
            .WithHarnessFile("prompts/task.md", SampleRun.TaskTemplate + new string('x', PromptTemplate.MaxPromptBytes));
        await using var fixture = await PipelineFixture.CreateAsync(scenario);
        var claim = await fixture.EnqueueAndClaimAsync("pipeline-oversized");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.Queued, state);
        var reason = await fixture.Scalar<string>("select status_reason from tasks");
        Assert.StartsWith(
            "orchestrator error before the agent: The rendered implement prompt has ", reason, StringComparison.Ordinal);
        Assert.EndsWith(" bytes, over the limit of 120000.", reason, StringComparison.Ordinal);
        Assert.True(await fixture.Scalar<bool>("select available_at > now() + interval '55 seconds' from tasks"));
        Assert.Empty(fixture.Scenario.Sandbox!.Started);
        Assert.True(fixture.Scenario.RunsIsEmpty);
    }

    [Fact]
    public async Task Review_with_an_oversized_prompt_needs_a_human()
    {
        var scenario = RunScenario.InProcess().AgentEditsTheReadme()
            .WithHarnessFile("prompts/review.md", SampleRun.ReviewTemplate + new string('x', PromptTemplate.MaxPromptBytes));
        await using var fixture = await PipelineFixture.CreateAsync(scenario);
        var claim = await fixture.EnqueueAndClaimAsync("review-oversized");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.NeedsHuman, state);
        var reason = await fixture.Scalar<string>("select status_reason from tasks");
        Assert.StartsWith(
            "orchestrator error before review 1: The rendered review prompt has ", reason, StringComparison.Ordinal);
        Assert.EndsWith(" bytes, over the limit of 120000.", reason, StringComparison.Ordinal);
        Assert.Equal(0, await fixture.Scalar<int>("select count(*)::int from runs where kind = 'review'"));
        Assert.Empty(await fixture.ActionsAsync());
    }

    [Fact]
    public async Task Fix_with_an_oversized_prompt_needs_a_human()
    {
        var scenario = RunScenario.InProcess().AgentEditsTheReadme()
            .WithHarnessFile("prompts/fix.md", SampleRun.FixTemplate + new string('x', PromptTemplate.MaxPromptBytes));
        scenario.Sandbox!.Check("ok", new ScriptedCheck(1, "error CS0103"));
        await using var fixture = await PipelineFixture.CreateAsync(scenario);
        var claim = await fixture.EnqueueAndClaimAsync("fix-oversized");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.NeedsHuman, state);
        var reason = await fixture.Scalar<string>("select status_reason from tasks");
        Assert.StartsWith(
            "orchestrator error before fix round 1: The rendered fix prompt has ", reason, StringComparison.Ordinal);
        Assert.EndsWith(" bytes, over the limit of 120000.", reason, StringComparison.Ordinal);
        Assert.Equal(0, await fixture.Scalar<int>("select count(*)::int from runs where kind = 'fix'"));
        Assert.Empty(await fixture.ActionsAsync());
    }

    [Fact]
    public async Task Stop_after_the_run_settled_still_writes_the_outcome()
    {
        using var stop = new CancellationTokenSource();
        await using var fixture = await PipelineFixture.CreateAsync(
            RunScenario.InProcess().AgentFails(),
            services => services.Decorate<IRunRecordStore>((_, inner) => new CancellingAfterSaveStore(inner, stop)));
        var claim = await fixture.EnqueueAndClaimAsync("pipeline-stop");

        var state = await fixture.Pipeline.RunAsync(claim, stop.Token);

        Assert.True(stop.IsCancellationRequested);
        Assert.Equal(TaskState.NeedsHuman, state);
        Assert.Equal("needs_human", await fixture.Scalar<string>("select status from tasks"));
        Assert.StartsWith("agent failed", await fixture.Scalar<string>("select status_reason from tasks"));
    }

    [Fact]
    public async Task Record_save_failure_after_the_agent_ends_in_needs_human()
    {
        await using var fixture = await PipelineFixture.CreateAsync(
            RunScenario.InProcess().AgentEditsTheReadme(),
            services => services.Decorate<IRunRecordStore>((_, inner) => new FailingAfterSaveStore(inner)));
        var claim = await fixture.EnqueueAndClaimAsync("pipeline-unsaved");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.NeedsHuman, state);
        Assert.Equal(
            "could not save the run record: disk full", await fixture.Scalar<string>("select status_reason from tasks"));
        Assert.True(fixture.Scenario.GitDirectoriesAreEmpty);
        Assert.Empty(await fixture.ActionsAsync());
    }

    [Fact]
    public async Task Step_error_after_the_agent_goes_to_needs_human_without_the_token_and_releases_the_git_directory()
    {
        await using var fixture = await PipelineFixture.CreateAsync(
            RunScenario.InProcess().AgentEditsTheReadme(),
            services =>
            {
                services.RemoveAll<ITaskStage>();
                services.AddSingleton<ITaskStage>(provider => ActivatorUtilities.CreateInstance<RunningStage>(provider));
                services.AddSingleton<ITaskStage>(
                    new FailingStep(TaskState.Verifying, $"checker rejected {RunScenario.GitHubToken}"));
            });
        var claim = await fixture.EnqueueAndClaimAsync("pipeline-step-error");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.NeedsHuman, state);
        Assert.Equal("orchestrator error: checker rejected ***", await fixture.Scalar<string>("select status_reason from tasks"));
        Assert.True(fixture.Scenario.GitDirectoriesAreEmpty);
        Assert.Empty(await fixture.ActionsAsync());
    }

    [Fact]
    public async Task Step_error_before_the_agent_requeues()
    {
        await using var fixture = await PipelineFixture.CreateAsync(
            RunScenario.InProcess(),
            services =>
            {
                services.RemoveAll<ITaskStage>();
                services.AddSingleton<ITaskStage>(new FailingStep(TaskState.Running, "no step can start"));
            });
        var claim = await fixture.EnqueueAndClaimAsync("pipeline-early-step");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.Queued, state);
        Assert.Equal(
            "orchestrator error before the agent: no step can start",
            await fixture.Scalar<string>("select status_reason from tasks"));
    }

    [Fact]
    public async Task Transient_failure_after_the_agent_requeues()
    {
        await using var fixture = await PipelineFixture.CreateAsync(
            RunScenario.InProcess().AgentEditsTheReadme(),
            services =>
            {
                services.RemoveAll<ITaskStage>();
                services.AddSingleton<ITaskStage>(provider => ActivatorUtilities.CreateInstance<RunningStage>(provider));
                services.AddSingleton<ITaskStage>(
                    new ThrowingStep(TaskState.Verifying, new TransientException("the verifier timed out")));
            });
        var claim = await fixture.EnqueueAndClaimAsync("pipeline-transient");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.Queued, state);
        Assert.Equal("queued", await fixture.Scalar<string>("select status from tasks"));
        Assert.Equal(
            "transient failure: the verifier timed out",
            await fixture.Scalar<string>("select status_reason from tasks"));
        Assert.True(await fixture.Scalar<bool>("select available_at > now() + interval '55 seconds' from tasks"));
        Assert.Equal(3, await fixture.Scalar<int>("select max_attempt from tasks"));
    }

    [Fact]
    public async Task Unavailable_before_the_agent_needs_a_human()
    {
        await using var fixture = await PipelineFixture.CreateAsync(
            RunScenario.InProcess(),
            services =>
            {
                services.RemoveAll<ITaskStage>();
                services.AddSingleton<ITaskStage>(
                    new ThrowingStep(TaskState.Running, new UnavailableException("the sandbox runtime is not reachable")));
            });
        var claim = await fixture.EnqueueAndClaimAsync("pipeline-unavailable");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.NeedsHuman, state);
        Assert.Equal("needs_human", await fixture.Scalar<string>("select status from tasks"));
        Assert.Equal("the sandbox runtime is not reachable", await fixture.Scalar<string>("select status_reason from tasks"));
        Assert.True(await fixture.Scalar<bool>("select attempt < max_attempt from tasks"));
    }

    [Theory]
    [InlineData(nameof(TransientException), TaskState.Queued, "transient failure: GitHub answered 503")]
    [InlineData(nameof(StateChangedException), TaskState.NeedsHuman, "pull request #7 was closed")]
    [InlineData(nameof(UnavailableException), TaskState.NeedsHuman, "the GitHub token was refused")]
    [InlineData(nameof(StoredDataException), TaskState.NeedsHuman, "The tasks row 7 cannot be read, its status is unknown.")]
    public async Task Environment_failure_takes_its_category_path(string category, TaskState next, string reason)
    {
        await using var fixture = await PipelineFixture.CreateAsync(
            RunScenario.InProcess(),
            services =>
            {
                services.RemoveAll<ITaskStage>();
                services.AddSingleton<ITaskStage>(new ThrowingStep(TaskState.Running, EnvironmentFailure(category)));
            });
        var claim = await fixture.EnqueueAndClaimAsync("pipeline-category");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(next, state);
        Assert.Equal(reason, await fixture.Scalar<string>("select status_reason from tasks"));
    }

    [Fact]
    public async Task Passing_ladder_and_approving_review_reach_delivering()
    {
        await using var fixture = await PipelineFixture.CreateAsync(RunScenario.InProcess().AgentEditsTheReadme());
        var claim = await fixture.EnqueueAndClaimAsync("ladder-pass");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.Delivering, state);
        Assert.Equal("committed", await fixture.Scalar<string>("select outcome from runs where kind = 'implement'"));
        Assert.Equal("reviewed", await fixture.Scalar<string>("select outcome from runs where kind = 'review'"));
        Assert.Equal(
            "true", await fixture.Scalar<string>("select result->'verification'->>'passed' from runs where kind = 'implement'"));
        static string Review(string key) => $"select result->'verdict'->>'{key}' from runs where kind = 'review'";
        Assert.Equal("approve", await fixture.Scalar<string>(Review("decision")));
        Assert.Equal("merge_as_is", await fixture.Scalar<string>(Review("recommendation")));
        Assert.NotNull(await fixture.Scalar<string>("select result->>'recordedAt' from runs where kind = 'review'"));
        var body = Assert.IsType<OpenPullRequestPayload>((await fixture.ActionsAsync())[1].Payload).Draft.Body;
        Assert.Contains("| Checks | `passed: ok` |", body);
        Assert.Contains("| Specification gate | `not configured for this project` |", body);
        Assert.Contains("| Review | approved, merge as is |", body);
        Assert.Contains("| Fix rounds | 0 |", body);
    }

    [Fact]
    public async Task Issue_task_delivers_a_body_that_closes_its_issue()
    {
        await using var fixture = await PipelineFixture.CreateAsync(RunScenario.InProcess().AgentEditsTheReadme());
        var claim = await ClaimIssueAsync(fixture, 12);

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.Delivering, state);
        var body = Assert.IsType<OpenPullRequestPayload>((await fixture.ActionsAsync())[1].Payload).Draft.Body;
        Assert.StartsWith("Closes #12\n\n## Task\n", body);
        Assert.Contains("The task is issue #12, with the answers and hints in its comments.", body);
        Assert.DoesNotContain("Change it.", body);
        Assert.Contains("## What changed\n\n```text\nA fake-change.txt (+1 -0)\n```\n", body);
    }

    [Fact]
    public async Task Failed_check_goes_through_a_fix_round_and_delivers()
    {
        var scenario = RunScenario.InProcess().AgentEditsTheReadme();
        scenario.Sandbox!.Then("fix-success").Check(
            "ok", new ScriptedCheck(1, "error CS0103"), new ScriptedCheck(0, "ok ok (0 s)"));
        await using var fixture = await PipelineFixture.CreateAsync(scenario);
        var claim = await fixture.EnqueueAndClaimAsync("ladder-fix");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.Delivering, state);
        var implement = PipelineFixture.RunIdOf("ladder-fix");
        var fixRun = PipelineFixture.FixRunIdOf("ladder-fix", 1);
        var push = Assert.IsType<PushBranchPayload>((await fixture.ActionsAsync())[0].Payload);
        using (var gitDirectory = new Repository(scenario.GitDirectoryOf(fixRun)))
        {
            var commit = gitDirectory.Branches["agent/ladder-fix"].Tip;
            Assert.Equal(commit.Sha, push.Commit.Value);
            var parent = commit.Parents.Single();
            Assert.NotNull(parent["fake-change.txt"]);
            Assert.Null(parent["fix-change.txt"]);
            Assert.Equal(parent.Sha, push.BaseCommit.Value);
            using var remote = new Repository(scenario.Remote.Path);
            Assert.Equal(remote.Branches["main"].Tip.Sha, parent.Parents.Single().Sha);
        }

        Assert.False(Directory.Exists(scenario.GitDirectoryOf(implement)));
        Assert.Equal(
            "false", await fixture.Scalar<string>("select result->'verification'->>'passed' from runs where kind = 'implement'"));
        Assert.Equal(
            "true", await fixture.Scalar<string>("select result->'verification'->>'passed' from runs where kind = 'fix'"));
        var fixSpec = scenario.Sandbox.StartedSpecs.Single(spec => spec.Name.Value.EndsWith("-fix-1", StringComparison.Ordinal));
        Assert.Contains("error CS0103", fixSpec.Command.Arguments[fixSpec.Command.Arguments.ToList().IndexOf("-p") + 1]);
        var body = Assert.IsType<OpenPullRequestPayload>((await fixture.ActionsAsync())[1].Payload).Draft.Body;
        Assert.Contains($"| Fix rounds | 1 ({fixRun}) |", body);
        using (var remote = new Repository(scenario.Remote.Path))
        {
            Assert.Matches($@"\| Base commit \| `?{remote.Branches["main"].Tip.Sha}`? \|", body);
        }
    }

    [Fact]
    public async Task Third_failure_ends_in_needs_human_with_a_failure_report()
    {
        var scenario = RunScenario.InProcess().AgentEditsTheReadme();
        scenario.Sandbox!.Then("fix-success").Check("ok", new ScriptedCheck(1, "error CS0103"));
        await using var fixture = await PipelineFixture.CreateAsync(scenario);
        var claim = await fixture.EnqueueAndClaimAsync("ladder-third");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.NeedsHuman, state);
        Assert.Equal(
            "verification failed after 2 fix rounds: Checks: failed: ok (exit 1)",
            await fixture.Scalar<string>("select status_reason from tasks"));
        Assert.Equal(2, await fixture.Scalar<int>("select count(*)::int from runs where kind = 'fix'"));
        Assert.Equal(
            3,
            scenario.Sandbox.VerifierSpecs.Select(spec => Regex.Match(spec.Name.Value, @"-verify-\d+").Value).Distinct().Count());
        Assert.Empty(await fixture.ActionsAsync());
        Assert.True(scenario.GitDirectoriesAreEmpty);
    }

    [Fact]
    public async Task Reviewer_request_for_changes_starts_a_fix_round()
    {
        var scenario = RunScenario.InProcess().AgentEditsTheReadme();
        scenario.Sandbox!.Then("fix-success").Then("review-changes").Then("review-approve");
        await using var fixture = await PipelineFixture.CreateAsync(scenario);
        var claim = await fixture.EnqueueAndClaimAsync("ladder-review");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.Delivering, state);
        var fixSpec = scenario.Sandbox.StartedSpecs.Single(spec => spec.Name.Value.EndsWith("-fix-1", StringComparison.Ordinal));
        Assert.Contains(
            "Add the missing test for the empty list",
            fixSpec.Command.Arguments[fixSpec.Command.Arguments.ToList().IndexOf("-p") + 1]);
        Assert.Equal(2, await fixture.Scalar<int>("select count(*)::int from runs where kind = 'review'"));
        Assert.Equal(
            "request_changes",
            await fixture.Scalar<string>("select result->'verdict'->>'decision' from runs where id like '%-review-1'"));
    }

    [Fact]
    public async Task Over_the_size_limit_twice_ends_with_a_split_suggestion()
    {
        var scenario = RunScenario.InProcess().WithRuntime(new ScriptedSandboxRuntime("two-files").Then("fix-success"));
        await using var fixture = (await PipelineFixture.CreateAsync(scenario)).WithVerifiers(
            SampleRun.VerifiersJson.Replace("\"productionFiles\": 6", "\"productionFiles\": 1", StringComparison.Ordinal));
        var claim = await fixture.EnqueueAndClaimAsync("ladder-size");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.NeedsHuman, state);
        Assert.StartsWith(
            "change is over the size limit after a fix round, split the task",
            await fixture.Scalar<string>("select status_reason from tasks"));
        Assert.Equal(1, await fixture.Scalar<int>("select count(*)::int from runs where kind = 'fix'"));
        Assert.Empty(await fixture.ActionsAsync());
    }

    [Fact]
    public async Task Binary_pending_file_fails_the_gate_and_gets_fix_rounds()
    {
        const string specification = "\"specification\": { \"scenarios\": [\"spec/**\"], \"driver\": [\"steps/**\"], \"pendingFile\": \"pending.txt\" }, \"integrity\"";
        var scenario = RunScenario.InProcess()
            .WithRuntime(new ScriptedSandboxRuntime("binary-pending").Then("fix-success"))
            .WithVerifiers(SampleRun.VerifiersJson.Replace("\"integrity\"", specification, StringComparison.Ordinal));
        await using var fixture = await PipelineFixture.CreateAsync(scenario);
        var claim = await fixture.EnqueueAndClaimAsync("ladder-binary");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.NeedsHuman, state);
        Assert.Equal(2, await fixture.Scalar<int>("select count(*)::int from runs where kind = 'fix'"));
        var reason = await fixture.Scalar<string>("select status_reason from tasks");
        Assert.StartsWith("verification failed after 2 fix rounds", reason, StringComparison.Ordinal);
        Assert.Contains("pending.txt is not a regular file at the head commit", reason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Integrity_rules_are_recorded_but_do_not_block()
    {
        var scenario = RunScenario.InProcess().WithRuntime(new ScriptedSandboxRuntime("delete-test"));
        await using var fixture = await PipelineFixture.CreateAsync(scenario);
        var claim = await fixture.EnqueueAndClaimAsync("ladder-integrity");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.Delivering, state);
        var body = Assert.IsType<OpenPullRequestPayload>((await fixture.ActionsAsync())[1].Payload).Draft.Body;
        Assert.Contains(
            "| Integrity | `rules fired: deleted-test-file (tests/a.test), fewer-assertions (1 removed, 0 added)` |", body);
        Assert.Equal(
            "deleted-test-file (tests/a.test)",
            await fixture.Scalar<string>(
                "select result->'verification'->'rungs'->1->'fired'->>0 from runs where kind = 'implement'"));
        Assert.Equal(
            "fewer-assertions (1 removed, 0 added)",
            await fixture.Scalar<string>(
                "select result->'verification'->'rungs'->1->'fired'->>1 from runs where kind = 'implement'"));
    }

    [Fact]
    public async Task Missing_verdict_ends_in_needs_human_without_a_fix_round()
    {
        var scenario = RunScenario.InProcess().AgentEditsTheReadme();
        scenario.Sandbox!.Then("review-none");
        await using var fixture = await PipelineFixture.CreateAsync(scenario);
        var claim = await fixture.EnqueueAndClaimAsync("ladder-none");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.NeedsHuman, state);
        Assert.StartsWith("review 1 failed", await fixture.Scalar<string>("select status_reason from tasks"));
        Assert.Equal(0, await fixture.Scalar<int>("select count(*)::int from runs where kind = 'fix'"));
        Assert.Empty(await fixture.ActionsAsync());
    }

    [Fact]
    public async Task Verifier_infrastructure_error_ends_in_needs_human()
    {
        var runtime = new ScriptedSandboxRuntime("success") { FailingCheck = "ok" };
        await using var fixture = await PipelineFixture.CreateAsync(RunScenario.InProcess().WithRuntime(runtime));
        var claim = await fixture.EnqueueAndClaimAsync("ladder-infra");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.NeedsHuman, state);
        Assert.StartsWith("orchestrator error", await fixture.Scalar<string>("select status_reason from tasks"));
        Assert.Empty(await fixture.ActionsAsync());
    }

    [Fact]
    public async Task Fix_run_that_cannot_save_its_record_leaves_no_git_directory()
    {
        var scenario = RunScenario.InProcess().AgentEditsTheReadme();
        scenario.Sandbox!.Then("fix-success").Check("ok", new ScriptedCheck(1, "error CS0103"));
        await using var fixture = await PipelineFixture.CreateAsync(
            scenario, services => services.Decorate<IRunRecordStore>((_, inner) => new FailingFixSaveStore(inner)));
        var claim = await fixture.EnqueueAndClaimAsync("ladder-unsaved-fix");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.NeedsHuman, state);
        Assert.Equal(
            "could not save the run record: disk full", await fixture.Scalar<string>("select status_reason from tasks"));
        Assert.True(scenario.GitDirectoriesAreEmpty);
        Assert.Empty(await fixture.ActionsAsync());
    }

    [Fact]
    public async Task Reason_from_a_follow_up_step_is_redacted_before_it_is_stored()
    {
        await using var fixture = await PipelineFixture.CreateAsync(
            RunScenario.InProcess().AgentEditsTheReadme(),
            services =>
            {
                services.RemoveAll<ITaskStage>();
                services.AddSingleton<ITaskStage>(provider => ActivatorUtilities.CreateInstance<RunningStage>(provider));
                services.AddSingleton<ITaskStage>(
                    new ResultStep(
                        TaskState.Verifying,
                        new StageResult.Transition(
                            TaskState.NeedsHuman,
                            $"reviewer requested changes after 2 fix rounds: rotate {RunScenario.GitHubToken}")));
            });
        var claim = await fixture.EnqueueAndClaimAsync("pipeline-reason");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.NeedsHuman, state);
        Assert.Equal(
            "reviewer requested changes after 2 fix rounds: rotate ***",
            await fixture.Scalar<string>("select status_reason from tasks"));
    }

    [Fact]
    public async Task Reviewer_reason_with_a_token_at_the_cut_is_redacted_before_it_is_cut_and_stored()
    {
        var scenario = RunScenario.InProcess().AgentEditsTheReadme();
        scenario.Sandbox!.Then("fix-success").Then("review-leak");
        scenario.Sandbox.LeakedSecret = RunScenario.GitHubToken;
        await using var fixture = await PipelineFixture.CreateAsync(scenario);
        var claim = await fixture.EnqueueAndClaimAsync("ladder-leak");
        var prefix = RunScenario.GitHubToken[..8];

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.NeedsHuman, state);
        var reason = await fixture.Scalar<string>("select status_reason from tasks");
        Assert.StartsWith("reviewer requested changes after 2 fix rounds: ", reason);
        Assert.Contains("***", reason);
        Assert.DoesNotContain(prefix, reason);
        var verdicts = await fixture.Scalar<string>(
            "select string_agg((result->'verdict')::text, ' ') from runs where kind = 'review'");
        Assert.Contains("***", verdicts);
        Assert.DoesNotContain(prefix, verdicts);
        foreach (var fixSpec in scenario.Sandbox.StartedSpecs
            .Where(spec => spec.Name.Value.Contains("-fix-", StringComparison.Ordinal)))
        {
            Assert.DoesNotContain(prefix, string.Join('\n', fixSpec.Command.Arguments));
        }
    }

    [Fact]
    public async Task Check_output_with_secrets_is_redacted_before_it_is_stored_and_used()
    {
        var token = "ghp_" + new string('Z', 30);
        var scenario = RunScenario.InProcess().AgentEditsTheReadme();
        scenario.Sandbox!.Then("fix-success").Check(
            "ok", new ScriptedCheck(1, $"error with {RunScenario.GitHubToken}", $"and {token}"));
        await using var fixture = await PipelineFixture.CreateAsync(scenario);
        var claim = await fixture.EnqueueAndClaimAsync("ladder-redact");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.NeedsHuman, state);
        var stored = await fixture.Scalar<string>(
            "select string_agg(result->'verification'->'rungs'->0->>'details', ' ') from runs");
        Assert.Contains("error with ***", stored);
        Assert.Contains("and ***", stored);
        Assert.DoesNotContain(RunScenario.GitHubToken, stored);
        Assert.DoesNotContain(token, stored);
        var fixSpecs = scenario.Sandbox.StartedSpecs
            .Where(spec => spec.Name.Value.Contains("-fix-", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(fixSpecs);
        foreach (var fixSpec in fixSpecs)
        {
            var prompt = fixSpec.Command.Arguments[fixSpec.Command.Arguments.ToList().IndexOf("-p") + 1];
            Assert.Contains("error with ***", prompt);
            Assert.DoesNotContain(RunScenario.GitHubToken, prompt);
            Assert.DoesNotContain(token, prompt);
        }
    }

    [Fact]
    public async Task Verification_report_is_replaced_when_the_secrets_cannot_be_loaded_for_it()
    {
        var scenario = RunScenario.InProcess().AgentEditsTheReadme();
        scenario.Sandbox!.Then("fix-success").Check("ok", new ScriptedCheck(1, "error CS0103"));
        await using var fixture = await PipelineFixture.CreateAsync(
            scenario,
            services =>
            {
                services.RemoveAll<ISecretStore>();
                services.AddSingleton<ISecretStore>(new UnreadableAfterVerifierSecretStore(scenario.Sandbox));
            });
        var claim = await fixture.EnqueueAndClaimAsync("ladder-withheld");

        await fixture.Pipeline.RunAsync(claim, Ct);

        var rung = "result->'verification'->'rungs'->0";
        Assert.Equal(
            "reason redacted because the secrets could not be loaded",
            await fixture.Scalar<string>($"select {rung}->>'summary' from runs where kind = 'implement'"));
        Assert.Equal(
            "reason redacted because the secrets could not be loaded",
            await fixture.Scalar<string>($"select {rung}->>'details' from runs where kind = 'implement'"));
    }

    [Fact]
    public async Task Stop_thrown_by_a_step_spends_no_attempt()
    {
        using var stop = new CancellationTokenSource();
        await using var fixture = await PipelineFixture.CreateAsync(
            RunScenario.InProcess().AgentEditsTheReadme(),
            services =>
            {
                services.RemoveAll<ITaskStage>();
                services.AddSingleton<ITaskStage>(provider => ActivatorUtilities.CreateInstance<RunningStage>(provider));
                services.AddSingleton<ITaskStage>(new StoppingStep(TaskState.Verifying, stop));
            });
        var claim = await fixture.EnqueueAndClaimAsync("pipeline-stop-thrown");

        var state = await fixture.Pipeline.RunAsync(claim, stop.Token);

        Assert.Equal(TaskState.Queued, state);
        Assert.Equal("queued", await fixture.Scalar<string>("select status from tasks"));
        Assert.Equal(4, await fixture.Scalar<int>("select max_attempt from tasks"));
        Assert.Equal("attempt cancelled", await fixture.Scalar<string>("select status_reason from tasks"));
    }

    [Fact]
    public async Task Step_reason_is_withheld_when_the_secrets_cannot_be_loaded()
    {
        await using var fixture = await PipelineFixture.CreateAsync(
            RunScenario.InProcess(),
            services =>
            {
                services.RemoveAll<ITaskStage>();
                services.AddSingleton<ITaskStage>(
                    new ResultStep(TaskState.Running, new StageResult.Transition(TaskState.NeedsHuman, "any reason")));
                services.RemoveAll<ISecretStore>();
                services.AddSingleton<ISecretStore>(new UnreadableSecretStore());
            });
        var claim = await fixture.EnqueueAndClaimAsync("pipeline-withheld");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.NeedsHuman, state);
        Assert.Equal(
            "reason redacted because the secrets could not be loaded",
            await fixture.Scalar<string>("select status_reason from tasks"));
    }

    [Fact]
    public async Task Stop_keeps_its_reason_when_the_secrets_cannot_be_loaded()
    {
        using var stop = new CancellationTokenSource();
        await using var fixture = await PipelineFixture.CreateAsync(
            RunScenario.InProcess(),
            services =>
            {
                services.RemoveAll<ITaskStage>();
                services.AddSingleton<ITaskStage>(new ResultStep(TaskState.Running, new StageResult.Cancelled(), stop));
                services.RemoveAll<ISecretStore>();
                services.AddSingleton<ISecretStore>(new UnreadableSecretStore());
            });
        var claim = await fixture.EnqueueAndClaimAsync("pipeline-stop-unreadable");

        var state = await fixture.Pipeline.RunAsync(claim, stop.Token);

        Assert.Equal(TaskState.Queued, state);
        Assert.Equal(4, await fixture.Scalar<int>("select max_attempt from tasks"));
        Assert.Equal("attempt cancelled", await fixture.Scalar<string>("select status_reason from tasks"));
    }

    [Fact]
    public async Task Unreadable_secrets_redact_the_reason()
    {
        await using var fixture = await PipelineFixture.CreateAsync(
            RunScenario.InProcess().AgentEditsTheReadme().WithSecrets(""));
        var claim = await fixture.EnqueueAndClaimAsync("pipeline-secrets-unreadable");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.Queued, state);
        Assert.Equal(
            "orchestrator error before the agent: reason redacted because the secrets could not be loaded",
            await fixture.Scalar<string>("select status_reason from tasks"));
        Assert.Empty(fixture.Scenario.Sandbox!.Started);
    }

    private const string Question = "Which database should the report read from?";

    private static async Task<Claim> ClaimIssueAsync(PipelineFixture fixture, int number)
    {
        await fixture.EnqueueIssueTaskAsync(number, RunScenario.ValidTask, []);
        return await fixture.ClaimAsync();
    }

    [Fact]
    public async Task Question_from_an_issue_task_waits_for_the_answer()
    {
        var scenario = RunScenario.InProcess().WithRuntime(new ScriptedSandboxRuntime("question"));
        await using var fixture = await PipelineFixture.CreateAsync(scenario);
        var claim = await ClaimIssueAsync(fixture, 7);

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.AwaitingAnswer, state);
        Assert.Equal("awaiting_answer", await fixture.Scalar<string>("select status from tasks"));
        Assert.Equal("agent asked a question", await fixture.Scalar<string>("select status_reason from tasks"));
        Assert.Null(await fixture.Scalar<string>("select lease_owner from tasks"));
        var actions = await fixture.ActionsAsync();
        Assert.Equal([OutboxActionType.PostComment, OutboxActionType.AddLabels], actions.Select(action => action.Type));
        var comment = Assert.IsType<PostCommentPayload>(actions[0].Payload);
        Assert.Equal(7, comment.Target.IssueNumber);
        Assert.Equal(QuestionComment.For(ScriptedSandboxRuntime.QuestionText.Trim()), comment.Body);
        var labels = Assert.IsType<AddLabelsPayload>(actions[1].Payload);
        Assert.Equal(7, labels.Target.IssueNumber);
        Assert.Equal([WritableLabel.AwaitingOwner], labels.Labels);
        var keys = await fixture.Strings("select idempotency_key from outbox_actions order by seq");
        Assert.Equal(
            [
                $"task/{claim.Lease.TaskKey}/attempt/1/post_comment/question",
                $"task/{claim.Lease.TaskKey}/attempt/1/add_labels/question",
            ],
            keys);
        Assert.Equal(
            ScriptedSandboxRuntime.QuestionText.Trim(),
            await fixture.Scalar<string>("select result->>'question' from runs where kind = 'implement'"));
        Assert.True(await fixture.Scalar<bool>("select result->>'askedAt' is not null from runs where kind = 'implement'"));
        Assert.Equal(0, await fixture.Scalar<int>("select count(*)::int from outbox_actions where type = 'push_branch'"));
        Assert.True(scenario.GitDirectoriesAreEmpty);
    }

    [Fact]
    public async Task Question_with_changes_still_waits_and_drops_the_commit()
    {
        var scenario = RunScenario.InProcess().WithRuntime(new ScriptedSandboxRuntime("question-with-change"));
        await using var fixture = await PipelineFixture.CreateAsync(scenario);
        var claim = await ClaimIssueAsync(fixture, 8);

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.AwaitingAnswer, state);
        Assert.Equal("committed", await fixture.Scalar<string>("select outcome from runs where kind = 'implement'"));
        Assert.Equal(
            [OutboxActionType.PostComment, OutboxActionType.AddLabels],
            (await fixture.ActionsAsync()).Select(action => action.Type));
        Assert.Equal(0, await fixture.Scalar<int>("select count(*)::int from runs where kind <> 'implement'"));
        Assert.True(scenario.GitDirectoriesAreEmpty);
        using var remote = new Repository(scenario.Remote.Path);
        Assert.Null(remote.Branches["agent/sample-issue-8"]);
    }

    [Fact]
    public async Task Question_from_a_file_task_needs_a_human()
    {
        var scenario = RunScenario.InProcess().WithRuntime(new ScriptedSandboxRuntime("question"));
        await using var fixture = await PipelineFixture.CreateAsync(scenario);
        var claim = await fixture.EnqueueAndClaimAsync("pipeline-ask");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.NeedsHuman, state);
        Assert.Equal($"agent asked a question: {Question}", await fixture.Scalar<string>("select status_reason from tasks"));
        Assert.Empty(await fixture.ActionsAsync());
        Assert.Equal(
            ScriptedSandboxRuntime.QuestionText.Trim(),
            await fixture.Scalar<string>("select result->>'question' from runs where kind = 'implement'"));
    }

    [Fact]
    public async Task Question_from_a_file_task_with_a_secret_needs_a_human()
    {
        var scenario = RunScenario.InProcess().WithRuntime(new ScriptedSandboxRuntime("question-secret"));
        await using var fixture = await PipelineFixture.CreateAsync(scenario);
        var claim = await fixture.EnqueueAndClaimAsync("pipeline-ask-secret");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.NeedsHuman, state);
        const string redacted = "Is *** the right token?";
        Assert.Equal($"agent asked a question: {redacted}", await fixture.Scalar<string>("select status_reason from tasks"));
        Assert.Equal(redacted, await fixture.Scalar<string>("select result->>'question' from runs where kind = 'implement'"));
        Assert.Empty(await fixture.ActionsAsync());
        Assert.DoesNotContain(RunScenario.ClaudeToken, await fixture.Scalar<string>("select to_jsonb(t)::text from tasks t"));
        Assert.DoesNotContain(RunScenario.ClaudeToken, await fixture.Scalar<string>("select to_jsonb(r)::text from runs r"));
    }

    [Fact]
    public async Task Long_first_line_of_a_question_is_cut_in_the_reason_of_a_file_task()
    {
        var scenario = RunScenario.InProcess().WithRuntime(new ScriptedSandboxRuntime("question-long"));
        await using var fixture = await PipelineFixture.CreateAsync(scenario);
        var claim = await fixture.EnqueueAndClaimAsync("pipeline-ask-long");

        await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(
            "agent asked a question: " + new string('q', 200), await fixture.Scalar<string>("select status_reason from tasks"));
    }

    [Fact]
    public async Task Question_with_a_secret_is_posted_redacted()
    {
        var scenario = RunScenario.InProcess().WithRuntime(new ScriptedSandboxRuntime("question-secret"));
        await using var fixture = await PipelineFixture.CreateAsync(scenario);
        var claim = await ClaimIssueAsync(fixture, 9);

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.AwaitingAnswer, state);
        Assert.Equal("agent asked a question", await fixture.Scalar<string>("select status_reason from tasks"));
        const string redacted = "Is *** the right token?";
        Assert.Equal(redacted, await fixture.Scalar<string>("select result->>'question' from runs where kind = 'implement'"));
        var actions = await fixture.ActionsAsync();
        Assert.Equal([OutboxActionType.PostComment, OutboxActionType.AddLabels], actions.Select(action => action.Type));
        Assert.Equal(QuestionComment.For(redacted), Assert.IsType<PostCommentPayload>(actions[0].Payload).Body);
        Assert.DoesNotContain(RunScenario.ClaudeToken, await fixture.Scalar<string>("select to_jsonb(t)::text from tasks t"));
        Assert.DoesNotContain(RunScenario.ClaudeToken, await fixture.Scalar<string>("select to_jsonb(r)::text from runs r"));
        Assert.True(scenario.GitDirectoriesAreEmpty);
    }

    [Fact]
    public async Task Question_with_the_marker_is_posted_withheld()
    {
        var scenario = RunScenario.InProcess().WithRuntime(new ScriptedSandboxRuntime("question-marker"));
        await using var fixture = await PipelineFixture.CreateAsync(scenario);
        var claim = await ClaimIssueAsync(fixture, 11);

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.AwaitingAnswer, state);
        Assert.Equal("agent asked a question", await fixture.Scalar<string>("select status_reason from tasks"));
        var actions = await fixture.ActionsAsync();
        Assert.Equal([OutboxActionType.PostComment, OutboxActionType.AddLabels], actions.Select(action => action.Type));
        var comment = Assert.IsType<PostCommentPayload>(actions[0].Payload).Body;
        Assert.Equal(
            "The agent stopped to ask a question before it finished the task.\n\n"
            + "The question could not be shown, it contains a CADE marker.\n\n"
            + "Reply in a comment on this issue. "
            + "Your reply starts a new attempt with the question and your answer added to the task.",
            comment);
        Assert.Null(CommentChecks.Check(comment, new SecretSet([])));
        Assert.Equal(1, await fixture.Scalar<int>("select count(*)::int from runs where result ? 'question'"));
    }

    [Fact]
    public async Task Question_with_a_foreign_token_is_stored_and_posted_redacted()
    {
        var scenario = RunScenario.InProcess().WithRuntime(new ScriptedSandboxRuntime("question-token"));
        await using var fixture = await PipelineFixture.CreateAsync(scenario);
        var claim = await ClaimIssueAsync(fixture, 12);

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.AwaitingAnswer, state);
        const string redacted = "Is *** the right token?\nSecond line.";
        Assert.Equal(redacted, await fixture.Scalar<string>("select result->>'question' from runs where kind = 'implement'"));
        var comment = Assert.IsType<PostCommentPayload>((await fixture.ActionsAsync())[0].Payload);
        Assert.Equal(QuestionComment.For(redacted), comment.Body);
        Assert.DoesNotContain(
            ScriptedSandboxRuntime.ForeignToken, await fixture.Scalar<string>("select to_jsonb(r)::text from runs r"));
        Assert.DoesNotContain(
            ScriptedSandboxRuntime.ForeignToken,
            await fixture.Scalar<string>("select payload::text from outbox_actions order by seq limit 1"));
    }

    [Fact]
    public async Task Failed_run_with_a_question_keeps_its_failure()
    {
        var scenario = RunScenario.InProcess().WithRuntime(new ScriptedSandboxRuntime("failed-question"));
        await using var fixture = await PipelineFixture.CreateAsync(scenario);
        var claim = await ClaimIssueAsync(fixture, 10);

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.NeedsHuman, state);
        Assert.StartsWith("agent failed", await fixture.Scalar<string>("select status_reason from tasks"));
        Assert.Empty(await fixture.ActionsAsync());
        Assert.Equal(0, await fixture.Scalar<int>("select count(*)::int from runs where result ? 'question'"));
    }

    private static string TextOutsideFences(string body)
    {
        var outside = new List<string>();
        var inside = false;
        foreach (var line in body.Split('\n'))
        {
            if (line.StartsWith("```", StringComparison.Ordinal))
            {
                inside = !inside;
            }
            else if (!inside)
            {
                outside.Add(line);
            }
        }

        return string.Join('\n', outside);
    }

    [Fact]
    public async Task Routine_delivery_labels_the_pull_request_and_records_the_proposal()
    {
        await using var fixture = await PipelineFixture.CreateAsync(RunScenario.InProcess().AgentEditsTheReadme());
        var claim = await fixture.EnqueueAndClaimAsync("gate-routine");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.Delivering, state);
        var actions = await fixture.ActionsAsync();
        Assert.Equal(
            [
                OutboxActionType.PushBranch, OutboxActionType.OpenPullRequest, OutboxActionType.AddLabels,
                OutboxActionType.RemoveLabels, OutboxActionType.PostComment,
            ],
            actions.Select(action => action.Type));
        var add = Assert.IsType<AddLabelsPayload>(actions[2].Payload);
        Assert.Equal("agent/gate-routine", add.Target.PullRequestHead!.Value);
        Assert.Equal([WritableLabel.Routine, WritableLabel.AwaitingOwner], add.Labels);
        var remove = Assert.IsType<RemoveLabelsPayload>(actions[3].Payload);
        Assert.Equal("agent/gate-routine", remove.Target.PullRequestHead!.Value);
        Assert.Equal([WritableLabel.NeedsDecision], remove.Labels);
        var comment = Assert.IsType<PostCommentPayload>(actions[4].Payload);
        Assert.Equal("agent/gate-routine", comment.Target.PullRequestHead!.Value);
        Assert.StartsWith(
            "CADE put this pull request in the category change.\n\nNo rule of the policy gate fired.", comment.Body);
        Assert.Contains("The reviewer proposes to merge it as is.", comment.Body);
        Assert.Equal(
            [
                $"task/{claim.Lease.TaskKey}/attempt/1/add_labels/gate",
                $"task/{claim.Lease.TaskKey}/attempt/1/remove_labels/gate",
                $"task/{claim.Lease.TaskKey}/attempt/1/post_comment/gate",
            ],
            (await fixture.Strings("select idempotency_key from outbox_actions where seq > 2 order by seq")));
        Assert.Equal(1, await fixture.Scalar<int>("select count(*)::int from decisions"));
        Assert.Equal(
            "merge,change,merge_as_is",
            await fixture.Scalar<string>("select action || ',' || category || ',' || proposal from decisions"));
        Assert.Equal(
            await fixture.Scalar<string>("select id from runs where kind = 'review'"),
            await fixture.Scalar<string>("select proposal_run_id from decisions"));
        Assert.True(await fixture.Scalar<bool>(
            "select d.proposed_at = (r.result->>'recordedAt')::timestamptz from decisions d join runs r on r.id = d.proposal_run_id"));
        var body = Assert.IsType<OpenPullRequestPayload>(actions[1].Payload).Draft.Body;
        Assert.Contains("| Policy gate | change, no rule fired, level Ask |", body);
    }

    [Fact]
    public async Task Fired_rule_labels_the_pull_request_as_needing_a_decision()
    {
        await using var fixture = await PipelineFixture.CreateAsync(
            RunScenario.InProcess().WithRuntime(new ScriptedSandboxRuntime("delete-test")));
        var claim = await fixture.EnqueueAndClaimAsync("gate-fired");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.Delivering, state);
        var actions = await fixture.ActionsAsync();
        Assert.Equal(
            [WritableLabel.NeedsDecision, WritableLabel.AwaitingOwner],
            Assert.IsType<AddLabelsPayload>(actions[2].Payload).Labels);
        Assert.Equal([WritableLabel.Routine], Assert.IsType<RemoveLabelsPayload>(actions[3].Payload).Labels);
        var comment = Assert.IsType<PostCommentPayload>(actions[4].Payload).Body;
        Assert.StartsWith("CADE put this pull request in the category deleted-files-or-public-api.", comment);
        Assert.Contains(
            "```text\ndeleted-files-or-public-api, files deleted: tests/a.test\n"
            + "weakened-tests, deleted-test-file (tests/a.test)\nweakened-tests, fewer-assertions (1 removed, 0 added)\n```",
            comment);
        Assert.DoesNotContain("tests/a.test", TextOutsideFences(comment));
        Assert.Equal("deleted-files-or-public-api", await fixture.Scalar<string>("select category from decisions"));
        var body = Assert.IsType<OpenPullRequestPayload>(actions[1].Payload).Draft.Body;
        Assert.Contains("| Policy gate | deleted-files-or-public-api, 3 rules fired, level Ask |", body);
    }

    [Fact]
    public async Task Workflow_change_is_held_and_never_pushed()
    {
        var scenario = RunScenario.InProcess().WithRuntime(new ScriptedSandboxRuntime("workflow"));
        await using var fixture = await PipelineFixture.CreateAsync(scenario);
        var claim = await ClaimIssueAsync(fixture, 9);

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        await AssertHeldAsync(fixture, scenario, state, 9);
        var comment = Assert.IsType<PostCommentPayload>((await fixture.ActionsAsync())[1].Payload).Body;
        Assert.Contains("```diff\n", comment);
        Assert.Contains("+name: ci", comment);
        Assert.DoesNotContain(".github/workflows/ci.yml", TextOutsideFences(comment));
    }

    private static async Task AssertHeldAsync(PipelineFixture fixture, RunScenario scenario, TaskState? state, int issue)
    {
        Assert.Equal(TaskState.AwaitingDecision, state);
        Assert.Equal("awaiting_decision", await fixture.Scalar<string>("select status from tasks"));
        Assert.Equal("workflow change held", await fixture.Scalar<string>("select status_reason from tasks"));
        var actions = await fixture.ActionsAsync();
        Assert.Equal([OutboxActionType.AddLabels, OutboxActionType.PostComment], actions.Select(action => action.Type));
        var labels = Assert.IsType<AddLabelsPayload>(actions[0].Payload);
        Assert.Equal(issue, labels.Target.IssueNumber);
        Assert.Equal([WritableLabel.NeedsDecision, WritableLabel.AwaitingOwner], labels.Labels);
        Assert.Equal(issue, Assert.IsType<PostCommentPayload>(actions[1].Payload).Target.IssueNumber);
        Assert.Equal(0, await fixture.Scalar<int>("select count(*)::int from decisions"));
        Assert.Equal(0, await fixture.Scalar<int>(
            "select count(*)::int from outbox_actions where type in ('push_branch', 'open_pull_request')"));
        Assert.True(scenario.GitDirectoriesAreEmpty);
    }

    [Fact]
    public async Task Held_workflow_patch_is_redacted_before_it_is_posted()
    {
        var scenario = RunScenario.InProcess().WithRuntime(new ScriptedSandboxRuntime("workflow-with-token"));
        await using var fixture = await PipelineFixture.CreateAsync(scenario);
        var claim = await ClaimIssueAsync(fixture, 13);

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        await AssertHeldAsync(fixture, scenario, state, 13);
        var comment = Assert.IsType<PostCommentPayload>((await fixture.ActionsAsync())[1].Payload).Body;
        Assert.DoesNotContain(ScriptedSandboxRuntime.ForeignToken, comment);
        Assert.Contains("TOKEN: ***", comment);
        Assert.DoesNotContain(
            ScriptedSandboxRuntime.ForeignToken,
            await fixture.Scalar<string>("select to_jsonb(o)::text from outbox_actions o where type = 'post_comment'"));
    }

    [Fact]
    public async Task Hold_comment_that_would_be_refused_shows_no_patch()
    {
        var scenario = RunScenario.InProcess().WithRuntime(new ScriptedSandboxRuntime("workflow-with-marker"));
        await using var fixture = await PipelineFixture.CreateAsync(scenario);
        var claim = await ClaimIssueAsync(fixture, 14);

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        await AssertHeldAsync(fixture, scenario, state, 14);
        var comment = Assert.IsType<PostCommentPayload>((await fixture.ActionsAsync())[1].Payload).Body;
        Assert.Equal(
            "CADE held this change back, because it changes GitHub Actions workflows, which CADE never pushes.\n\n"
            + "The patch could not be shown, it contains a CADE marker.\n\n"
            + "Close this issue to drop the task. To make the change, commit it yourself.",
            comment);
        Assert.Null(CommentChecks.Check(comment, new SecretSet([])));
    }

    [Fact]
    public async Task Hold_comment_shows_no_patch_when_the_secrets_cannot_be_loaded()
    {
        var scenario = RunScenario.InProcess().WithRuntime(new ScriptedSandboxRuntime("workflow"));
        var store = new SwitchableSecretStore();
        await using var fixture = await PipelineFixture.CreateAsync(
            scenario,
            services =>
            {
                services.RemoveAll<ISecretStore>();
                services.AddSingleton<ISecretStore>(store);
                services.Remove(services.Single(
                    descriptor => descriptor.ServiceType == typeof(ITaskStage)
                        && descriptor.ImplementationType == typeof(GatedStage)));
                services.AddSingleton<ITaskStage>(
                    provider => new UnreadingGateStep(ActivatorUtilities.CreateInstance<GatedStage>(provider), store));
            });
        var claim = await ClaimIssueAsync(fixture, 15);

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.AwaitingDecision, state);
        var actions = await fixture.ActionsAsync();
        Assert.Equal([OutboxActionType.AddLabels, OutboxActionType.PostComment], actions.Select(action => action.Type));
        Assert.Equal(
            WorkflowHoldComment.Withheld("the secrets could not be loaded"),
            Assert.IsType<PostCommentPayload>(actions[1].Payload).Body);
        Assert.Equal(0, await fixture.Scalar<int>(
            "select count(*)::int from outbox_actions where type in ('push_branch', 'open_pull_request')"));
    }

    [Fact]
    public async Task Unreadable_secrets_withhold_the_hold_comment()
    {
        var scenario = RunScenario.InProcess().WithRuntime(new ScriptedSandboxRuntime("workflow"));
        await using var fixture = await PipelineFixture.CreateAsync(
            scenario,
            services =>
            {
                services.Remove(services.Single(
                    descriptor => descriptor.ServiceType == typeof(ITaskStage)
                        && descriptor.ImplementationType == typeof(GatedStage)));
                services.AddSingleton<ITaskStage>(
                    provider => new SecretsEmptyingGateStep(ActivatorUtilities.CreateInstance<GatedStage>(provider), scenario));
            });
        var claim = await ClaimIssueAsync(fixture, 16);

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.AwaitingDecision, state);
        var actions = await fixture.ActionsAsync();
        Assert.Equal([OutboxActionType.AddLabels, OutboxActionType.PostComment], actions.Select(action => action.Type));
        Assert.Equal(
            WorkflowHoldComment.Withheld("the secrets could not be loaded"),
            Assert.IsType<PostCommentPayload>(actions[1].Payload).Body);
    }

    [Fact]
    public async Task Workflow_change_of_a_file_task_needs_a_human()
    {
        var scenario = RunScenario.InProcess().WithRuntime(new ScriptedSandboxRuntime("workflow"));
        await using var fixture = await PipelineFixture.CreateAsync(scenario);
        var claim = await fixture.EnqueueAndClaimAsync("gate-file-workflow");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.NeedsHuman, state);
        Assert.Equal(
            "the change touches workflow files, CADE never pushes them",
            await fixture.Scalar<string>("select status_reason from tasks"));
        Assert.Empty(await fixture.ActionsAsync());
        Assert.Equal(0, await fixture.Scalar<int>("select count(*)::int from decisions"));
        Assert.True(scenario.GitDirectoriesAreEmpty);
    }

    [Fact]
    public async Task Renamed_workflow_is_held_in_the_pipeline()
    {
        var scenario = RunScenario.InProcess().WithRuntime(new ScriptedSandboxRuntime("renamed-into-workflows"));
        await using var fixture = await PipelineFixture.CreateAsync(scenario);
        var claim = await ClaimIssueAsync(fixture, 10);

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        await AssertHeldAsync(fixture, scenario, state, 10);
        var comment = Assert.IsType<PostCommentPayload>((await fixture.ActionsAsync())[1].Payload).Body;
        Assert.DoesNotContain("tests/a.test", TextOutsideFences(comment));
    }

    [Fact]
    public async Task Fix_round_adding_a_workflow_is_held()
    {
        var scenario = RunScenario.InProcess().WithRuntime(
            new ScriptedSandboxRuntime("success").Then("fix-adds-workflow").Check(
                "ok", new ScriptedCheck(1, "error CS0103"), new ScriptedCheck(0, "ok ok (0 s)")));
        await using var fixture = await PipelineFixture.CreateAsync(scenario);
        var claim = await ClaimIssueAsync(fixture, 11);

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        await AssertHeldAsync(fixture, scenario, state, 11);
        Assert.Equal(1, await fixture.Scalar<int>("select count(*)::int from runs where kind = 'fix'"));
    }

    [Fact]
    public async Task Reviewing_step_keeps_the_review_run()
    {
        var scenario = RunScenario.InProcess().AgentEditsTheReadme();
        scenario.Sandbox!.Then("fix-success").Then("review-changes").Then("review-approve");
        await using var fixture = await PipelineFixture.CreateAsync(scenario);
        var claim = await fixture.EnqueueAndClaimAsync("gate-review-run");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.Delivering, state);
        Assert.Equal(2, await fixture.Scalar<int>("select count(*)::int from runs where kind = 'review'"));
        Assert.Equal(
            await fixture.Scalar<string>("select id from runs where kind = 'review' order by started_at desc, id desc limit 1"),
            await fixture.Scalar<string>("select proposal_run_id from decisions"));
        Assert.EndsWith("-review-2", await fixture.Scalar<string>("select proposal_run_id from decisions"));
    }

    [Fact]
    public async Task Reviewer_gets_the_package_lock_summary_read_at_base_and_head()
    {
        var scenario = RunScenario.InProcess().AgentChangesThePackageLock()
            .WithSeedFile("web/package-lock.json", ScriptedSandboxRuntime.PackageLockAtBase)
            .WithVerifiers(SampleRun.VerifiersJsonWithPackageLock);
        await using var fixture = await PipelineFixture.CreateAsync(scenario);
        var claim = await fixture.EnqueueAndClaimAsync("review-lock-summary");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.Delivering, state);
        var prompt = ReviewPromptOf(scenario);
        Assert.Contains(
            "Package lock web/package-lock.json:\nadded fresh 3.0.0\nremoved gone 2.0.0\nchanged left-pad 1.0.0 to 1.1.0", prompt,
            StringComparison.Ordinal);
        Assert.DoesNotContain("diff --git a/web/package-lock.json", prompt, StringComparison.Ordinal);
        Assert.DoesNotContain("lockfileVersion", prompt, StringComparison.Ordinal);
        Assert.DoesNotContain("Left out of this diff", prompt, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Package_lock_without_a_base_file_is_all_added()
    {
        var scenario = RunScenario.InProcess().AgentChangesThePackageLock().WithVerifiers(SampleRun.VerifiersJsonWithPackageLock);
        await using var fixture = await PipelineFixture.CreateAsync(scenario);
        var claim = await fixture.EnqueueAndClaimAsync("review-lock-new");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.Delivering, state);
        Assert.Contains(
            "Package lock web/package-lock.json:\nadded fresh 3.0.0\nadded left-pad 1.1.0", ReviewPromptOf(scenario),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task Broken_package_lock_gives_a_note_and_the_review_still_runs()
    {
        var scenario = RunScenario.InProcess().AgentBreaksThePackageLock().WithVerifiers(SampleRun.VerifiersJsonWithPackageLock);
        await using var fixture = await PipelineFixture.CreateAsync(scenario);
        var claim = await fixture.EnqueueAndClaimAsync("review-lock-broken");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.Delivering, state);
        Assert.Contains(
            "Package lock web/package-lock.json: could not be read, it is not valid JSON", ReviewPromptOf(scenario),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task Cut_review_diff_skips_the_reviewer_and_needs_a_human()
    {
        var scenario = RunScenario.InProcess().AgentChangesTheLockAndAddsALargeMigration()
            .WithVerifiers(SampleRun.VerifiersJsonWithMigrationsAndPackageLock);
        await using var fixture = await PipelineFixture.CreateAsync(scenario);
        var claim = await fixture.EnqueueAndClaimAsync("review-diff-cut");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.NeedsHuman, state);
        Assert.Equal(
            "the review diff is over 60000 bytes, CADE did not ask the reviewer",
            await fixture.Scalar<string>("select status_reason from tasks"));
        Assert.DoesNotContain(scenario.Sandbox!.StartedSpecs, spec => spec.Command.Arguments.Contains("--json-schema"));
        Assert.Equal(0, await fixture.Scalar<int>("select count(*)::int from runs where kind = 'review'"));
        Assert.Equal(0, await fixture.Scalar<int>("select count(*)::int from decisions"));
        Assert.Empty(await fixture.ActionsAsync());
    }

    [Fact]
    public async Task Invalid_policy_at_the_gate_needs_a_human()
    {
        var scenario = RunScenario.InProcess().AgentEditsTheReadme().WithHarnessFile(
            "projects/sample/policy.json", """{ "defaultCategory": "Bad Name" }""");
        await using var fixture = await PipelineFixture.CreateAsync(scenario);
        var claim = await fixture.EnqueueAndClaimAsync("gate-bad-policy");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.NeedsHuman, state);
        Assert.StartsWith(
            "orchestrator error before the policy gate: ", await fixture.Scalar<string>("select status_reason from tasks"),
            StringComparison.Ordinal);
        Assert.Empty(await fixture.ActionsAsync());
        Assert.Equal(0, await fixture.Scalar<int>("select count(*)::int from decisions"));
    }

    [Fact]
    public async Task Actions_on_a_requeue_are_refused()
    {
        var action = new NewOutboxAction(
            OutboxActionType.AddLabels,
            new AddLabelsPayload(RepositoryId.Parse("test/sample"), IssueTarget.Issue(1), [WritableLabel.AwaitingOwner]));
        await using var fixture = await PipelineFixture.CreateAsync(
            RunScenario.InProcess().AgentEditsTheReadme(),
            services =>
            {
                services.RemoveAll<ITaskStage>();
                services.AddSingleton<ITaskStage>(provider => ActivatorUtilities.CreateInstance<RunningStage>(provider));
                services.AddSingleton<ITaskStage>(
                    new BuildingStep(
                        TaskState.Verifying, () => new StageResult.Transition(TaskState.Queued, "try again", [action])));
            });
        var claim = await fixture.EnqueueAndClaimAsync("pipeline-requeue-actions");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.NeedsHuman, state);
        Assert.StartsWith("orchestrator error: ", await fixture.Scalar<string>("select status_reason from tasks"));
        Assert.Empty(await fixture.ActionsAsync());
    }

    [Fact]
    public async Task Actions_on_a_delivery_result_are_refused()
    {
        var action = new NewOutboxAction(
            OutboxActionType.AddLabels,
            new AddLabelsPayload(RepositoryId.Parse("test/sample"), IssueTarget.Issue(1), [WritableLabel.AwaitingOwner]));
        await using var fixture = await PipelineFixture.CreateAsync(
            RunScenario.InProcess().AgentEditsTheReadme(),
            services =>
            {
                services.RemoveAll<ITaskStage>();
                services.AddSingleton<ITaskStage>(provider => ActivatorUtilities.CreateInstance<RunningStage>(provider));
                services.AddSingleton<ITaskStage>(
                    new BuildingStep(
                        TaskState.Verifying, () => new StageResult.Transition(TaskState.Delivering, null, [action])));
            });
        var claim = await fixture.EnqueueAndClaimAsync("pipeline-delivery-actions");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.NeedsHuman, state);
        Assert.StartsWith("orchestrator error: ", await fixture.Scalar<string>("select status_reason from tasks"));
        Assert.Empty(await fixture.ActionsAsync());
    }

    private const string NoSuchCommit = "0123456789abcdef0123456789abcdef01234567";

    /// <summary>The mirror is fetched when the workspace is created, so a test may change the remote after this call.</summary>
    private static async Task<(Claim Claim, string Pushed)> ClaimContinuationAsync(
        PipelineFixture fixture, string slug, string mergeState = "open", string? command = "fix",
        string request = "Use a shorter name.",
        bool branchOnRemote = true, string? retried = null, bool operatorRetry = false)
    {
        var scenario = fixture.Scenario;
        _ = scenario.Services;
        var branch = AgentBranch.Parse("agent/" + slug);
        var pushed = branchOnRemote
            ? scenario.Remote.CommitToBranch(branch.Value, "pushed.txt", "first delivery", "First delivery")
            : NoSuchCommit;
        await fixture.EnqueueAsync(slug);
        await fixture.Execute(
            """
            update tasks
            set status = case when @operatorRetry then 'needs_human' else 'queued' end, attempt = 1, max_attempt = 4, pushed_sha = @pushed,
                pull_request_number = 7, pull_request_url = 'https://example.invalid/pr/7', merge_state = @mergeState,
                merge_changed_at = case when @mergeState = 'open' then null else now() - interval '1 hour' end,
                retried_at = case @retried when 'after' then now() when 'before' then now() - interval '2 hours' end
            where slug = @slug
            """,
            new { slug, pushed, mergeState, retried, operatorRetry });
        if (command is not null)
        {
            await fixture.Execute(
                """
                insert into owner_commands (comment_id, task_id, attempt, command, argument, commented_at)
                select 1, id, 1, @command, @request, now() from tasks where slug = @slug
                """,
                new { slug, command, request });
        }

        await fixture.Execute(
            """
            insert into decisions (task_id, action, category, proposal, proposed_at, decision, decided_at)
            select id, 'merge', 'change', 'merge_as_is', now() - interval '1 hour',
                   case when @mergeState = 'open' then null else 'closed' end,
                   case when @mergeState = 'open' then null else now() end
            from tasks where slug = @slug
            """,
            new { slug, mergeState });
        if (mergeState == "open")
        {
            scenario.Host.AddOpenPullRequest(7, branch, BranchName.Parse("main"));
        }

        if (operatorRetry)
        {
            await fixture.Queue.RetryAsync(TaskId.Parse(slug), Ct);
        }

        return (await fixture.ClaimAsync(), pushed);
    }

    private static async Task AssertFreshStartAsync(PipelineFixture fixture, string slug, string pushed, TaskState? state)
    {
        var scenario = fixture.Scenario;
        Assert.Equal(TaskState.Delivering, state);
        Assert.Equal("implement,review", await fixture.Scalar<string>("select string_agg(kind, ',' order by kind) from runs"));
        var actions = await fixture.ActionsAsync();
        var push = Assert.IsType<PushBranchPayload>(actions[0].Payload);
        Assert.Equal(PushMode.Force, push.Mode);
        Assert.IsType<OpenPullRequestPayload>(actions[1].Payload);
        using (var remote = new Repository(scenario.Remote.Path))
        {
            Assert.Equal(remote.Branches["main"].Tip.Sha, push.BaseCommit.Value);
        }

        Assert.NotEqual(pushed, push.BaseCommit.Value);
        var publisher = scenario.Services.GetRequiredService<PullRequestPublisher>();
        var draft = Assert.IsType<OpenPullRequestPayload>(actions[1].Payload).Draft;
        await publisher.OpenAsync(draft, scenario.Services.GetRequiredService<ISecretStore>().Read(), Ct);
        Assert.Single(scenario.Host.Created);
        Assert.Equal("closed,merge_as_is", string.Join(',', await fixture.Strings(
            "select coalesce(decision, proposal) from decisions order by id")));
        Assert.Equal(2, await fixture.Scalar<int>("select count(*)::int from decisions"));
        Assert.Contains("A fake-change.txt (+1 -0)", draft.Body, StringComparison.Ordinal);
        Assert.DoesNotContain("pushed.txt", draft.Body, StringComparison.Ordinal);
    }

    private static string AgentPromptOf(RunScenario scenario, string runSuffix)
    {
        var spec = scenario.Sandbox!.StartedSpecs.Single(
            started => started.Name.Value.EndsWith(runSuffix, StringComparison.Ordinal));
        var arguments = spec.Command.Arguments.ToList();
        return arguments[arguments.IndexOf("-p") + 1];
    }

    [Fact]
    public async Task Fix_command_continues_the_open_pull_request()
    {
        var scenario = RunScenario.InProcess().AgentEditsTheReadme();
        await using var fixture = await PipelineFixture.CreateAsync(scenario);
        var (claim, pushed) = await ClaimContinuationAsync(fixture, "continue-open");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.Delivering, state);
        var run = PipelineFixture.FixRunIdOf("continue-open", 1);
        Assert.Equal("fix,review", await fixture.Scalar<string>("select string_agg(kind, ',' order by kind) from runs"));
        Assert.Equal(run, await fixture.Scalar<string>("select id from runs where kind = 'fix'"));
        var actions = await fixture.ActionsAsync();
        var push = Assert.IsType<PushBranchPayload>(actions[0].Payload);
        Assert.Equal(PushMode.FastForward, push.Mode);
        var openPullRequest = Assert.IsType<UpdatePullRequestPayload>(actions[1].Payload);
        Assert.Equal(7, openPullRequest.Number);
        Assert.Equal(pushed, push.BaseCommit.Value);
        using (var gitDirectory = new Repository(scenario.GitDirectoryOf(run)))
        {
            var tip = gitDirectory.Branches["agent/continue-open"].Tip;
            Assert.Equal(tip.Sha, push.Commit.Value);
            Assert.Equal(pushed, Assert.Single(tip.Parents).Sha);
        }

        var prompt = AgentPromptOf(scenario, "-fix-1");
        Assert.Contains("> Use a shorter name.", prompt, StringComparison.Ordinal);
        Assert.Contains(QuestionOffer.Paragraph, prompt, StringComparison.Ordinal);
        Assert.Equal(
            [
                OutboxActionType.PushBranch, OutboxActionType.OpenPullRequest, OutboxActionType.AddLabels,
                OutboxActionType.RemoveLabels, OutboxActionType.PostComment,
            ],
            actions.Select(action => action.Type));
        var dispatcher = scenario.Services.GetRequiredService<OutboxDispatcher>();
        while (await dispatcher.DispatchOnceAsync(Ct))
        {
        }

        Assert.Equal("delivered", await fixture.Scalar<string>("select status from tasks"));
        Assert.Equal(push.Commit.Value, await fixture.Scalar<string>("select pushed_sha from tasks"));
        Assert.Equal("done", await fixture.Scalar<string>("select string_agg(distinct status, ',') from outbox_actions"));
        using (var remote = new Repository(scenario.Remote.Path))
        {
            var tip = remote.Branches["agent/continue-open"].Tip;
            Assert.Equal(push.Commit.Value, tip.Sha);
            Assert.Equal(pushed, Assert.Single(tip.Parents).Sha);
        }

        Assert.Empty(scenario.Host.Created);
        Assert.Equal(7, Assert.Single(scenario.Host.Updated).Ref.Number);
        Assert.Equal([AgentLabels.AwaitingOwner, AgentLabels.Routine], scenario.Host.LabelsOf(7).Order());
        Assert.DoesNotContain(
            "The reviewer proposes", Assert.IsType<PostCommentPayload>(actions[4].Payload).Body, StringComparison.Ordinal);
        Assert.Equal(1, await fixture.Scalar<int>("select count(*)::int from decisions"));
        Assert.True(await fixture.Scalar<bool>("select proposal_run_id is null and decision is null from decisions"));
    }

    [Fact]
    public async Task Continuation_ladder_compares_against_the_merge_base()
    {
        var scenario = RunScenario.InProcess().AgentEditsTheReadme();
        await using var fixture = await PipelineFixture.CreateAsync(scenario);
        var (claim, _) = await ClaimContinuationAsync(fixture, "continue-base");
        var owner = scenario.Remote.CommitToBranch("agent/continue-base", "owner.txt", "owner work", "Owner work");
        var forkedFrom = scenario.Remote.BranchTip("main");
        scenario.Remote.CommitToBranch("main", "later.txt", "main moved on", "Main moved on");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.Delivering, state);
        var actions = await fixture.ActionsAsync();
        Assert.Equal(owner, Assert.IsType<PushBranchPayload>(actions[0].Payload).BaseCommit.Value);
        var body = Assert.IsType<UpdatePullRequestPayload>(actions[1].Payload).Draft.Body;
        Assert.Contains("A fake-change.txt (+1 -0)", body, StringComparison.Ordinal);
        Assert.Contains("A owner.txt (+1 -0)", body, StringComparison.Ordinal);
        Assert.Contains("A pushed.txt (+1 -0)", body, StringComparison.Ordinal);
        Assert.DoesNotContain("later.txt", body, StringComparison.Ordinal);
        Assert.Matches($@"\| Base commit \| `?{forkedFrom}`? \|", body);
        var review = ReviewPromptOf(scenario);
        Assert.Contains("owner.txt", review, StringComparison.Ordinal);
        Assert.DoesNotContain("later.txt", review, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Continuation_size_limit_ignores_the_owners_commits()
    {
        var scenario = RunScenario.InProcess().AgentEditsTheReadme();
        await using var fixture = (await PipelineFixture.CreateAsync(scenario)).WithVerifiers(
            SampleRun.VerifiersJson.Replace("\"productionFiles\": 6", "\"productionFiles\": 1", StringComparison.Ordinal));
        var (claim, _) = await ClaimContinuationAsync(fixture, "continue-size");
        scenario.Remote.CommitToBranch("agent/continue-size", "owner-one.txt", "one", "Owner one");
        scenario.Remote.CommitToBranch("agent/continue-size", "owner-two.txt", "two", "Owner two");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.Delivering, state);
        Assert.Equal(
            "true", await fixture.Scalar<string>("select result->'verification'->>'passed' from runs where kind = 'fix'"));
        var body = Assert.IsType<UpdatePullRequestPayload>((await fixture.ActionsAsync())[1].Payload).Draft.Body;
        Assert.Contains("A owner-one.txt (+1 -0)", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Continuation_size_limit_still_counts_the_agents_own_change()
    {
        var scenario = RunScenario.InProcess().WithRuntime(new ScriptedSandboxRuntime("two-files").Then("fix-success"));
        await using var fixture = (await PipelineFixture.CreateAsync(scenario)).WithVerifiers(
            SampleRun.VerifiersJson.Replace("\"productionFiles\": 6", "\"productionFiles\": 1", StringComparison.Ordinal));
        var (claim, _) = await ClaimContinuationAsync(fixture, "continue-big");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.NeedsHuman, state);
        Assert.StartsWith(
            "change is over the size limit after a fix round, split the task",
            await fixture.Scalar<string>("select status_reason from tasks"));
        Assert.Empty(await fixture.ActionsAsync());
    }

    [Fact]
    public async Task Ladder_fix_round_of_a_continuation_is_fix_2()
    {
        var scenario = RunScenario.InProcess().AgentEditsTheReadme();
        scenario.Sandbox!.Then("fix-success").Check(
            "ok", new ScriptedCheck(1, "error CS0103"), new ScriptedCheck(0, "ok ok (0 s)"));
        await using var fixture = await PipelineFixture.CreateAsync(scenario);
        var (claim, _) = await ClaimContinuationAsync(fixture, "continue-round");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.Delivering, state);
        var second = PipelineFixture.FixRunIdOf("continue-round", 2);
        Assert.Equal(
            PipelineFixture.FixRunIdOf("continue-round", 1) + "," + second,
            await fixture.Scalar<string>("select string_agg(id, ',' order by id) from runs where kind = 'fix'"));
        var body = Assert.IsType<UpdatePullRequestPayload>((await fixture.ActionsAsync())[1].Payload).Draft.Body;
        Assert.Contains($"| Fix rounds | 1 ({second}) |", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Continuation_allows_two_ladder_fix_rounds()
    {
        var scenario = RunScenario.InProcess().AgentEditsTheReadme();
        scenario.Sandbox!.Then("fix-success").Check("ok", new ScriptedCheck(1, "error CS0103"));
        await using var fixture = await PipelineFixture.CreateAsync(scenario);
        var (claim, _) = await ClaimContinuationAsync(fixture, "continue-rounds");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.NeedsHuman, state);
        Assert.Equal(
            string.Join(',', Enumerable.Range(1, 3).Select(sequence => PipelineFixture.FixRunIdOf("continue-rounds", sequence))),
            await fixture.Scalar<string>("select string_agg(id, ',' order by id) from runs where kind = 'fix'"));
        Assert.Empty(await fixture.ActionsAsync());
    }

    [Fact]
    public async Task Pull_request_merged_during_the_fix_needs_a_human()
    {
        var scenario = RunScenario.InProcess().AgentEditsTheReadme();
        await using var fixture = await PipelineFixture.CreateAsync(scenario);
        var (claim, _) = await ClaimContinuationAsync(fixture, "continue-merged");
        await fixture.Execute("update tasks set merge_state = 'merged'");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.NeedsHuman, state);
        Assert.Equal(
            "pull request #7 was merged while CADE worked on it",
            await fixture.Scalar<string>("select status_reason from tasks"));
        Assert.Empty(await fixture.ActionsAsync());
        Assert.Equal(1, await fixture.Scalar<int>("select count(*)::int from decisions"));
    }

    [Fact]
    public async Task Pull_request_closed_during_the_fix_needs_a_human()
    {
        var scenario = RunScenario.InProcess().AgentEditsTheReadme();
        await using var fixture = await PipelineFixture.CreateAsync(scenario);
        var (claim, _) = await ClaimContinuationAsync(fixture, "continue-closing");
        await fixture.Execute("update tasks set merge_state = 'closed'");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.NeedsHuman, state);
        Assert.Equal(
            "pull request #7 was closed while CADE worked on it",
            await fixture.Scalar<string>("select status_reason from tasks"));
        Assert.Empty(await fixture.ActionsAsync());
    }

    [Fact]
    public async Task Merged_pull_request_before_the_start_needs_a_human_without_an_agent()
    {
        var scenario = RunScenario.InProcess().AgentEditsTheReadme();
        await using var fixture = await PipelineFixture.CreateAsync(scenario);
        var (claim, _) = await ClaimContinuationAsync(fixture, "continue-early-merge", mergeState: "merged");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.NeedsHuman, state);
        Assert.Equal(
            "pull request #7 was merged before CADE continued it",
            await fixture.Scalar<string>("select status_reason from tasks"));
        Assert.Empty(scenario.Sandbox!.Started);
        Assert.Equal(0, await fixture.Scalar<int>("select count(*)::int from runs"));
        Assert.Empty(await fixture.ActionsAsync());
    }

    [Theory]
    [InlineData("fix", null)]
    [InlineData("fix", "before")]
    [InlineData("answer", null)]
    public async Task Closed_pull_request_before_the_start_needs_a_human(string command, string? retried)
    {
        var scenario = RunScenario.InProcess().AgentEditsTheReadme();
        await using var fixture = await PipelineFixture.CreateAsync(scenario);
        var (claim, _) = await ClaimContinuationAsync(
            fixture, "continue-early-close", mergeState: "closed", command: command, retried: retried);

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.NeedsHuman, state);
        Assert.Equal(
            "pull request #7 was closed before CADE continued it",
            await fixture.Scalar<string>("select status_reason from tasks"));
        Assert.Empty(scenario.Sandbox!.Started);
        Assert.Equal(0, await fixture.Scalar<int>("select count(*)::int from runs"));
    }

    [Fact]
    public async Task Retry_after_a_closed_pull_request_starts_from_the_base_branch()
    {
        var scenario = RunScenario.InProcess().AgentEditsTheReadme();
        await using var fixture = await PipelineFixture.CreateAsync(scenario);
        var (claim, pushed) = await ClaimContinuationAsync(
            fixture, "continue-fresh", mergeState: "closed", command: "retry", request: "", retried: "after");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        await AssertFreshStartAsync(fixture, "continue-fresh", pushed, state);
    }

    [Fact]
    public async Task Operator_retry_after_a_closed_pull_request_starts_from_the_base_branch()
    {
        var scenario = RunScenario.InProcess().AgentEditsTheReadme();
        await using var fixture = await PipelineFixture.CreateAsync(scenario);
        var (claim, pushed) = await ClaimContinuationAsync(
            fixture, "continue-operator", mergeState: "closed", command: null, operatorRetry: true);

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        await AssertFreshStartAsync(fixture, "continue-operator", pushed, state);
    }

    [Fact]
    public async Task Answer_after_a_fresh_start_continues_the_fresh_attempt()
    {
        var scenario = RunScenario.InProcess().AgentEditsTheReadme();
        await using var fixture = await PipelineFixture.CreateAsync(scenario);
        var (claim, pushed) = await ClaimContinuationAsync(
            fixture, "continue-answered", mergeState: "closed", command: "answer", request: "Option two.", retried: "after");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        await AssertFreshStartAsync(fixture, "continue-answered", pushed, state);
    }

    [Fact]
    public async Task Missing_branch_of_an_open_pull_request_needs_a_human_without_a_retry()
    {
        var scenario = RunScenario.InProcess().AgentEditsTheReadme();
        await using var fixture = await PipelineFixture.CreateAsync(scenario);
        var (claim, _) = await ClaimContinuationAsync(fixture, "continue-gone");
        using (var remote = new Repository(scenario.Remote.Path))
        {
            remote.Branches.Remove("agent/continue-gone");
        }

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.NeedsHuman, state);
        Assert.Equal(
            "The branch agent/continue-gone does not exist on the remote.",
            await fixture.Scalar<string>("select status_reason from tasks"));
        Assert.Empty(scenario.Sandbox!.Started);
        Assert.Equal("branch_moved", await fixture.Scalar<string>("select outcome from runs"));
        Assert.True(scenario.GitDirectoriesAreEmpty);
    }

    [Fact]
    public async Task Rewritten_branch_of_an_open_pull_request_needs_a_human_naming_the_commit()
    {
        var scenario = RunScenario.InProcess().AgentEditsTheReadme();
        await using var fixture = await PipelineFixture.CreateAsync(scenario);
        var (claim, pushed) = await ClaimContinuationAsync(fixture, "continue-rewritten");
        using (var remote = new Repository(scenario.Remote.Path))
        {
            scenario.Remote.CommitToBranch(
                "agent/continue-rewritten", "other.txt", "rewritten", "Rewritten", from: remote.Branches["main"].Tip.Sha);
        }

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.NeedsHuman, state);
        Assert.Equal(
            $"The branch agent/continue-rewritten no longer holds the last pushed commit {pushed}.",
            await fixture.Scalar<string>("select status_reason from tasks"));
        Assert.Empty(scenario.Sandbox!.Started);
        Assert.Empty(await fixture.ActionsAsync());
    }

    [Fact]
    public async Task Moved_branch_records_branch_moved()
    {
        var scenario = RunScenario.InProcess().AgentEditsTheReadme();
        await using var fixture = await PipelineFixture.CreateAsync(scenario);
        var (claim, pushed) = await ClaimContinuationAsync(fixture, "continue-moved");
        using (var remote = new Repository(scenario.Remote.Path))
        {
            scenario.Remote.CommitToBranch(
                "agent/continue-moved", "other.txt", "moved", "Moved", from: remote.Branches["main"].Tip.Sha);
        }

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.NeedsHuman, state);
        Assert.Equal("needs_human", await fixture.Scalar<string>("select status from tasks"));
        Assert.Equal(
            $"The branch agent/continue-moved no longer holds the last pushed commit {pushed}.",
            await fixture.Scalar<string>("select status_reason from tasks"));
        Assert.Equal("branch_moved", await fixture.Scalar<string>("select outcome from runs"));
    }

    [Fact]
    public async Task Other_workspace_failure_of_a_continuation_still_retries()
    {
        var scenario = RunScenario.InProcess().AgentEditsTheReadme().WorkspaceCannotBeCreated("disk is full");
        await using var fixture = await PipelineFixture.CreateAsync(scenario);
        var (claim, _) = await ClaimContinuationAsync(fixture, "continue-retry");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.Queued, state);
        Assert.StartsWith(
            "orchestrator error before the agent: ", await fixture.Scalar<string>("select status_reason from tasks"));
    }

    [Fact]
    public async Task Continuation_that_lost_the_last_pushed_commit_needs_a_human_naming_both_commits()
    {
        var scenario = RunScenario.InProcess().AgentEditsTheReadme();
        await using var fixture = await PipelineFixture.CreateAsync(
            scenario, services => services.Decorate<IWorkspaceGit>((_, inner) => new NotAncestorGit(inner)));
        var (claim, pushed) = await ClaimContinuationAsync(fixture, "continue-lost");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.NeedsHuman, state);
        Assert.Matches(
            $"^the branch no longer holds the last pushed commit {pushed}, the run ended at [0-9a-f]{{40}}$",
            await fixture.Scalar<string>("select status_reason from tasks"));
        Assert.Empty(await fixture.ActionsAsync());
    }

    [Fact]
    public async Task Question_in_a_continuation_takes_the_same_path_as_in_a_first_run()
    {
        var scenario = RunScenario.InProcess().WithRuntime(new ScriptedSandboxRuntime("question"));
        await using var fixture = await PipelineFixture.CreateAsync(scenario);
        var (claim, _) = await ClaimContinuationAsync(fixture, "continue-ask");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.NeedsHuman, state);
        Assert.Equal(
            "agent asked a question: Which database should the report read from?",
            await fixture.Scalar<string>("select status_reason from tasks"));
        Assert.Equal(
            ScriptedSandboxRuntime.QuestionText.Trim(),
            await fixture.Scalar<string>(
                "select result->>'question' from runs where id = @run",
                new { run = PipelineFixture.FixRunIdOf("continue-ask", 1) }));
        Assert.Empty(await fixture.ActionsAsync());
    }

    [Fact]
    public async Task Continuation_without_changes_needs_a_human()
    {
        var scenario = RunScenario.InProcess().WithRuntime(new ScriptedSandboxRuntime("nochange"));
        await using var fixture = await PipelineFixture.CreateAsync(scenario);
        var (claim, _) = await ClaimContinuationAsync(fixture, "continue-nothing");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.NeedsHuman, state);
        Assert.Equal("agent made no changes", await fixture.Scalar<string>("select status_reason from tasks"));
        Assert.True(scenario.GitDirectoriesAreEmpty);
        Assert.Empty(await fixture.ActionsAsync());
    }

    [Fact]
    public async Task Owner_workflow_commit_does_not_hold_a_continuation()
    {
        var scenario = RunScenario.InProcess().AgentEditsTheReadme();
        await using var fixture = await PipelineFixture.CreateAsync(scenario);
        var (claim, _) = await ClaimContinuationAsync(fixture, "continue-owner-ci");
        scenario.Remote.CommitToBranch(
            "agent/continue-owner-ci", ".github/workflows/ci.yml", "name: ci\n", "Owner changes the workflow");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.Delivering, state);
        var actions = await fixture.ActionsAsync();
        Assert.Equal(OutboxActionType.PushBranch, actions[0].Type);
        var comment = Assert.IsType<PostCommentPayload>(actions[4].Payload).Body;
        Assert.StartsWith("CADE put this pull request in the category workflows-or-ci.", comment, StringComparison.Ordinal);
        Assert.DoesNotContain("Patch of the workflow files", comment, StringComparison.Ordinal);
        Assert.Equal(1, await fixture.Scalar<int>("select count(*)::int from decisions"));
    }

    [Fact]
    public async Task Continuation_that_adds_a_workflow_is_held()
    {
        var scenario = RunScenario.InProcess().WithRuntime(new ScriptedSandboxRuntime("workflow"));
        await using var fixture = await PipelineFixture.CreateAsync(scenario);
        var (claim, _) = await ClaimContinuationAsync(fixture, "continue-agent-ci");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.NeedsHuman, state);
        Assert.Equal(
            "the change touches workflow files, CADE never pushes them",
            await fixture.Scalar<string>("select status_reason from tasks"));
        Assert.Empty(await fixture.ActionsAsync());
    }

    private static EnvironmentException EnvironmentFailure(string category) => category switch
    {
        nameof(TransientException) => new TransientException("GitHub answered 503"),
        nameof(StateChangedException) => new StateChangedException("pull request #7 was closed"),
        nameof(UnavailableException) => new UnavailableException("the GitHub token was refused"),
        nameof(StoredDataException) => new StoredDataException("tasks", "7", "its status is unknown"),
        _ => throw new ArgumentOutOfRangeException(nameof(category), category, null),
    };

    private sealed class NotAncestorGit(IWorkspaceGit inner) : IWorkspaceGit
    {
        public CommitId? CommitChanges(Workspace workspace, TaskTitle message, CommitAuthor author, DateTimeOffset when) =>
            inner.CommitChanges(workspace, message, author, when);

        public SecretNeedle? FindSecret(Workspace workspace, CommitId commit, IReadOnlyList<SecretNeedle> needles) =>
            inner.FindSecret(workspace, commit, needles);

        public Task PushBranchAsync(
            Workspace workspace, CommitId commit, RemoteTarget target, PushMode mode, CancellationToken ct) =>
            inner.PushBranchAsync(workspace, commit, target, mode, ct);

        public CommitId MergeBase(Workspace workspace, BranchName baseBranch) => inner.MergeBase(workspace, baseBranch);

        public bool IsAncestor(Workspace workspace, CommitId ancestor, CommitId descendant) => false;

        public ChangeSet Compare(Workspace workspace, CommitId from, CommitId to) => inner.Compare(workspace, from, to);

        public FileAtCommit ReadFile(Workspace workspace, CommitId commit, string path) =>
            inner.ReadFile(workspace, commit, path);
    }

    private sealed class CancellingAfterSaveStore(IRunRecordStore inner, CancellationTokenSource stop) : IRunRecordStore
    {
        public async Task<string> SaveAsync(RunRecord record, CancellationToken ct)
        {
            var location = await inner.SaveAsync(record, ct);
            await stop.CancelAsync();
            return location;
        }
    }

    private sealed class FailingAfterSaveStore(IRunRecordStore inner) : IRunRecordStore
    {
        public async Task<string> SaveAsync(RunRecord record, CancellationToken ct)
        {
            await inner.SaveAsync(record, ct);
            throw new IOException("disk full");
        }
    }

    private sealed class FailingStep(TaskState handles, string message) : ITaskStage
    {
        public TaskState State => handles;

        public Task<StageResult> RunAsync(Attempt attempt, CancellationToken ct) =>
            Task.FromException<StageResult>(new InvalidOperationException(message));
    }

    private sealed class ThrowingStep(TaskState handles, Exception exception) : ITaskStage
    {
        public TaskState State => handles;

        public Task<StageResult> RunAsync(Attempt attempt, CancellationToken ct) => Task.FromException<StageResult>(exception);
    }

    private sealed class FailingFixSaveStore(IRunRecordStore inner) : IRunRecordStore
    {
        public async Task<string> SaveAsync(RunRecord record, CancellationToken ct)
        {
            var location = await inner.SaveAsync(record, ct);
            return record.Identity.Kind == RunKind.Fix ? throw new IOException("disk full") : location;
        }
    }

    private sealed class ResultStep(TaskState handles, StageResult result, CancellationTokenSource? stop = null) : ITaskStage
    {
        public TaskState State => handles;

        public Task<StageResult> RunAsync(Attempt attempt, CancellationToken ct)
        {
            stop?.Cancel();
            return Task.FromResult(result);
        }
    }

    /// <summary>
    /// Builds its result while it runs, so an exception of that build reaches the pipeline like one of a real stage.
    /// </summary>
    private sealed class BuildingStep(TaskState handles, Func<StageResult> build) : ITaskStage
    {
        public TaskState State => handles;

        public Task<StageResult> RunAsync(Attempt attempt, CancellationToken ct) => Task.FromResult(build());
    }

    private sealed class StoppingStep(TaskState handles, CancellationTokenSource stop) : ITaskStage
    {
        public TaskState State => handles;

        public async Task<StageResult> RunAsync(Attempt attempt, CancellationToken ct)
        {
            await stop.CancelAsync();
            throw new OperationCanceledException(stop.Token);
        }
    }

    private sealed class UnreadableAfterVerifierSecretStore(ScriptedSandboxRuntime sandbox) : ISecretStore
    {
        public SecretSet Read() => sandbox.VerifierSpecs.Count > 0
            ? throw new IOException("secrets file is gone")
            : new SecretSet(
                [
                    new Secret(SecretKey.Parse("CLAUDE_CODE_OAUTH_TOKEN"), RunScenario.ClaudeToken),
                    new Secret(SecretKey.Parse("CADE_GITHUB_TOKEN"), RunScenario.GitHubToken)
                ]);

        public bool TryRead([NotNullWhen(true)] out SecretSet? loaded, [NotNullWhen(false)] out string? failure)
        {
            try
            {
                loaded = Read();
                failure = null;
                return true;
            }
            catch (IOException exception)
            {
                loaded = null;
                failure = exception.Message;
                return false;
            }
        }
    }

    private static string ReviewPromptOf(RunScenario scenario)
    {
        var review = scenario.Sandbox!.StartedSpecs.Single(spec => spec.Command.Arguments.Contains("--json-schema"));
        var arguments = review.Command.Arguments.ToList();
        return arguments[arguments.IndexOf("-p") + 1];
    }

    private sealed class SwitchableSecretStore : ISecretStore
    {
        public bool Unreadable { get; set; }

        public SecretSet Read() => Unreadable
            ? throw new IOException("secrets file is gone")
            : new SecretSet(
                [
                    new Secret(SecretKey.Parse("CLAUDE_CODE_OAUTH_TOKEN"), RunScenario.ClaudeToken),
                    new Secret(SecretKey.Parse("CADE_GITHUB_TOKEN"), RunScenario.GitHubToken)
                ]);

        public bool TryRead([NotNullWhen(true)] out SecretSet? loaded, [NotNullWhen(false)] out string? failure)
        {
            try
            {
                loaded = Read();
                failure = null;
                return true;
            }
            catch (IOException exception)
            {
                loaded = null;
                failure = exception.Message;
                return false;
            }
        }
    }

    private sealed class UnreadingGateStep(ITaskStage inner, SwitchableSecretStore store) : ITaskStage
    {
        public TaskState State => inner.State;

        public Task<StageResult> RunAsync(Attempt attempt, CancellationToken ct)
        {
            store.Unreadable = true;
            return inner.RunAsync(attempt, ct);
        }
    }

    private sealed class SecretsEmptyingGateStep(ITaskStage inner, RunScenario scenario) : ITaskStage
    {
        public TaskState State => inner.State;

        public Task<StageResult> RunAsync(Attempt attempt, CancellationToken ct)
        {
            scenario.WithSecrets("");
            return inner.RunAsync(attempt, ct);
        }
    }

    private sealed class UnreadableSecretStore : ISecretStore
    {
        public SecretSet Read() => throw new IOException("secrets file is gone");

        public bool TryRead([NotNullWhen(true)] out SecretSet? loaded, [NotNullWhen(false)] out string? failure)
        {
            loaded = null;
            failure = "secrets file is gone";
            return false;
        }
    }
}
