using System.Runtime.Versioning;
using Cade.Application.Composition;
using Cade.Application.Outbox;
using Cade.Application.Ports;
using Cade.Application.Tasks;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;
using LibGit2Sharp;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Cade.Tests.Application;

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
        Assert.Equal([1, 2], actions.Select(action => action.Seq));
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
        Assert.StartsWith(RunScenario.ValidTask.TrimEnd(), draft.Body);
        Assert.Contains(runId, draft.Body);
        Assert.Contains("| Runtime | ", draft.Body);
        Assert.Contains("| Verification | not run in this version |", draft.Body);
        Assert.Contains("| Review | not run in this version |", draft.Body);
        Assert.Contains("| Policy gate | not run in this version |", draft.Body);
        Assert.Equal("implement", await fixture.Scalar<string>("select kind from runs"));
        Assert.Equal("committed", await fixture.Scalar<string>("select outcome from runs"));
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
        await using var fixture = await PipelineFixture.CreateAsync(RunScenario.InProcess().AgentNeverFinishes(timeoutSeconds: 60));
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
        await using var fixture = await PipelineFixture.CreateAsync(RunScenario.InProcess().AgentNeverFinishes(timeoutSeconds: 60));
        var claim = await fixture.EnqueueAndClaimAsync("pipeline-cancel");
        using var cancellation = new CancellationTokenSource();

        var running = fixture.Pipeline.RunAsync(claim, cancellation.Token);
        await fixture.Scenario.Sandbox!.FirstLineSent.WaitAsync(TimeSpan.FromSeconds(30), Ct);
        await cancellation.CancelAsync();
        var state = await running;

        Assert.Equal(TaskState.Queued, state);
        Assert.Equal("queued", await fixture.Scalar<string>("select status from tasks"));
        Assert.Equal(1, await fixture.Scalar<int>("select attempt from tasks"));
        Assert.True(await fixture.Scalar<bool>("select available_at <= now() from tasks"));
        Assert.Equal(WorkspaceState.Archived, fixture.Scenario.WorkspaceStateOf(PipelineFixture.RunIdOf("pipeline-cancel")));
    }

    [Fact]
    public async Task Error_before_the_agent_requeues_with_a_delay()
    {
        await using var fixture = await PipelineFixture.CreateAsync(RunScenario.InProcess().WorkspaceCannotBeCreated("boom"));
        var claim = await fixture.EnqueueAndClaimAsync("pipeline-early");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.Queued, state);
        Assert.Equal("orchestrator error before the agent: boom", await fixture.Scalar<string>("select status_reason from tasks"));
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
                services.RemoveAll<ITaskStep>();
                services.AddSingleton<ITaskStep>(provider => ActivatorUtilities.CreateInstance<ImplementStep>(provider));
                services.AddSingleton<ITaskStep>(new FailingStep(TaskState.Verifying, $"checker rejected {RunScenario.GitHubToken}"));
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
                services.RemoveAll<ITaskStep>();
                services.AddSingleton<ITaskStep>(new FailingStep(TaskState.Running, "no step can start"));
            });
        var claim = await fixture.EnqueueAndClaimAsync("pipeline-early-step");

        var state = await fixture.Pipeline.RunAsync(claim, Ct);

        Assert.Equal(TaskState.Queued, state);
        Assert.Equal("orchestrator error before the agent: no step can start", await fixture.Scalar<string>("select status_reason from tasks"));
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

    private sealed class FailingStep(TaskState handles, string message) : ITaskStep
    {
        public TaskState Handles => handles;

        public Task<TaskStepResult> RunAsync(Attempt attempt, CancellationToken ct) =>
            Task.FromException<TaskStepResult>(new InvalidOperationException(message));
    }
}
