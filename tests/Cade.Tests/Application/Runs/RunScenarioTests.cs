using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.Versioning;
using Cade.Adapters.Local.Runs;
using Cade.Adapters.OpenTelemetry;
using Cade.Adapters.OpenTelemetry.SpanExport;
using Cade.Application.Agents;
using Cade.Application.Agents.RoleSettings;
using Cade.Application.Ports;
using Cade.Application.Ports.Runs;
using Cade.Application.Runs.Events;
using Cade.Application.Sandbox;
using Cade.Application.Sandbox.Environments;
using Cade.Application.Telemetry;
using Cade.Domain.Repositories;
using Cade.Domain.Reviews;
using Cade.Domain.Runs;
using Cade.Domain.Runs.AgentDocuments;
using Cade.Domain.Secrets;
using Cade.Domain.Tasks;
using LibGit2Sharp;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OpenTelemetry.Trace;

namespace Cade.Tests.Application.Runs;

[SupportedOSPlatform("linux")]
public sealed class RunScenarioTests
{
    private const string SampleSidecars = """
        {
          "sidecars": [
            {
              "name": "db",
              "image": "postgres:17.11",
              "environment": { "POSTGRES_PASSWORD": "{password}" },
              "ready": ["pg_isready"],
              "tmpfs": ["/var/lib/postgresql/data"],
              "memoryBytes": 536870912,
              "cpus": 1,
              "connection": { "variable": "SAMPLE_DATABASE", "value": "Host=db;Password={password}" }
            }
          ]
        }
        """;

    [Fact]
    public async Task A_run_whose_agent_edits_the_readme_commits_it_and_keeps_its_git_directory()
    {
        await using var scenario = RunScenario.InProcess().AgentEditsTheReadme();

        var run = await scenario.RunTaskAsync(TestContext.Current.CancellationToken);

        Assert.Equal(RunOutcome.Committed, run.Outcome);
        Assert.Equal("update-readme-file-20261210080910", run.Record.RunId);
        Assert.Equal(WorkspaceState.Deleted, run.Workspace);
        Assert.False(scenario.GitDirectoriesAreEmpty);
        Assert.False(run.RemoteHasAgentBranch);
        Assert.Empty(scenario.Host.Created);

        using (var gitDirectory = new Repository(scenario.GitDirectoryOf(run.Record.RunId)))
        {
            var commit = gitDirectory.Branches[RunScenario.AgentBranchName].Tip;
            Assert.Equal(run.Record.BaseCommit, Assert.Single(commit.Parents).Sha);
            Assert.Equal("Owner", commit.Author.Name);
            Assert.Equal("owner@example.invalid", commit.Author.Email);
            Assert.Equal(RunScenario.TaskTitle, commit.MessageShort);
        }

        var runDirectory = scenario.RunDirectoryOf(run);
        var recordFile = Path.Combine(runDirectory, RunDirectoryLayout.RecordFile);
        Assert.Equal(recordFile, scenario.SavedRecordLocation);
        Assert.Equal(
            RunRecordDocument.From(scenario.SavedRecord!),
            RunRecordDocument.Parse(File.ReadAllText(recordFile)));
        Assert.Equal(5, File.ReadAllLines(Path.Combine(runDirectory, RunDirectoryLayout.TranscriptFile)).Length);
    }

    [Fact]
    public async Task Run_events_change_no_outcome()
    {
        await using var failing = RunScenario.InProcess().AgentWorksSlowly()
            .WithRunEvents(new RecordingRunEvents(_ => true));
        var port = new RecordingRunEvents();
        await using var recording = RunScenario.InProcess().AgentWorksSlowly().WithRunEvents(port);

        var unpublished = await failing.RunTaskAsync(TestContext.Current.CancellationToken);
        await recording.RunTaskAsync(TestContext.Current.CancellationToken);

        Assert.Equal(RunOutcome.Committed, unpublished.Outcome);
        Assert.Equal(2, unpublished.Report.Record.Telemetry?.ToolCalls);
        Assert.Equal(
            [
                typeof(RunEventContent.TaskRunStarted), typeof(RunEventContent.Said), typeof(RunEventContent.ToolCall),
                typeof(RunEventContent.ToolReturn), typeof(RunEventContent.Said), typeof(RunEventContent.ToolCall),
                typeof(RunEventContent.ToolReturn), typeof(RunEventContent.Said), typeof(RunEventContent.Finished)
            ],
            port.Published.Select(runEvent => runEvent.Content.GetType()));
        Assert.Equal(Enumerable.Range(1, 9), port.Published.Select(runEvent => runEvent.Sequence));
        Assert.All(
            port.Published,
            runEvent =>
            {
                var content = runEvent.Content.ToString();
                Assert.DoesNotContain(RunScenario.ClaudeToken, content, StringComparison.Ordinal);
                Assert.DoesNotContain(ScriptedSandboxRuntime.MadeUpToken, content, StringComparison.Ordinal);
            });
    }

    [Fact]
    public async Task A_run_starts_its_sandbox_on_its_own_network_and_removes_it()
    {
        await using var scenario = RunScenario.InProcess().AgentEditsTheReadme();

        var run = await scenario.RunTaskAsync(TestContext.Current.CancellationToken);

        var spec = Assert.Single(scenario.Sandbox!.StartedSpecs);
        Assert.Equal("update-readme-file-20261210080910", run.Record.RunId);
        Assert.Equal(RunNetworkName.For(RunId.For(TaskId.Parse("update-readme-file"), RunScenario.Now)), spec.Network);
        Assert.Equal(SandboxRole.Agent, spec.Role);
        Assert.Equal(
            [
                "create-network cade-run-" + run.Record.RunId,
                "start cade-run-" + run.Record.RunId,
                "remove cade-run-" + run.Record.RunId,
                "remove-network cade-run-" + run.Record.RunId
            ],
            scenario.Sandbox.Events);
    }

    [Fact]
    public async Task A_run_mounts_its_handoff_folder_and_keeps_what_the_agent_wrote()
    {
        await using var scenario = RunScenario.InProcess().AgentEditsTheReadme();

        var run = await scenario.RunTaskAsync(TestContext.Current.CancellationToken);

        var spec = Assert.Single(scenario.Sandbox!.StartedSpecs);
        Assert.Equal(Path.Combine(scenario.RunDirectoryOf(run), "handoff"), spec.Handoff?.Value);
        var id = RunId.For(TaskId.Parse(RunScenario.TaskName), RunScenario.Now);
        Assert.Equal(ScriptedSandboxRuntime.HandoffText, scenario.Services.GetRequiredService<IHandoffStore>().Read(id));
    }

    [Fact]
    public async Task A_run_without_sidecars_starts_none()
    {
        await using var scenario = RunScenario.InProcess().AgentEditsTheReadme();

        await scenario.RunTaskAsync(TestContext.Current.CancellationToken);

        Assert.DoesNotContain(scenario.Sandbox!.Events, e => e.StartsWith("start-sidecar", StringComparison.Ordinal));
        Assert.Empty(scenario.Sandbox.StartedSidecars);
    }

    [Fact]
    public async Task A_run_with_a_sidecar_starts_it_before_the_sandbox_and_passes_its_variable()
    {
        await using var scenario = RunScenario.InProcess().AgentEditsTheReadme()
            .WithHarnessFile("projects/sample/sidecars.json", SampleSidecars);

        var run = await scenario.RunTaskAsync(TestContext.Current.CancellationToken);

        var runId = run.Record.RunId;
        Assert.Equal(
            [
                "create-network cade-run-" + runId,
                "start-sidecar cade-run-" + runId + "-sidecar-db",
                "start cade-run-" + runId,
                "remove cade-run-" + runId,
                "remove cade-run-" + runId + "-sidecar-db",
                "remove-network cade-run-" + runId
            ],
            scenario.Sandbox!.Events);
        var environment = Assert.Single(scenario.Sandbox.StartedSpecs).Command.Environment;
        Assert.Equal("sample", environment["CADE_PROJECT"]);
        Assert.StartsWith("Host=db;Password=", environment["SAMPLE_DATABASE"], StringComparison.Ordinal);
        Assert.DoesNotContain("{password}", environment["SAMPLE_DATABASE"], StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_run_whose_agent_changes_nothing_ends_with_NoChanges_and_deletes_its_workspace()
    {
        await using var scenario = RunScenario.InProcess().AgentChangesNothing();

        var run = await scenario.RunTaskAsync(TestContext.Current.CancellationToken);

        Assert.Equal(RunOutcome.NoChanges, run.Outcome);
        Assert.Equal(WorkspaceState.Deleted, run.Workspace);
        Assert.Empty(scenario.Host.Created);
        Assert.False(run.RemoteHasAgentBranch);
    }

    [Fact]
    public async Task A_run_whose_agent_fails_ends_with_AgentFailed_and_archives_its_workspace()
    {
        await using var scenario = RunScenario.InProcess().AgentFails();

        var run = await scenario.RunTaskAsync(TestContext.Current.CancellationToken);

        Assert.Equal(RunOutcome.AgentFailed, run.Outcome);
        Assert.Equal(1, run.Record.ExitCode);
        Assert.Equal(WorkspaceState.Archived, run.Workspace);
        Assert.True(scenario.GitDirectoriesAreEmpty);
        Assert.Empty(scenario.Host.Created);
        Assert.False(run.RemoteHasAgentBranch);
    }

    [Fact]
    public async Task A_run_whose_agent_never_finishes_ends_with_TimedOut()
    {
        await using var scenario = RunScenario.InProcess().AgentNeverFinishes();

        var run = await scenario.RunTaskAsync(TestContext.Current.CancellationToken);

        Assert.Equal(RunOutcome.TimedOut, run.Outcome);
        Assert.Null(run.Record.ExitCode);
        Assert.Equal(WorkspaceState.Archived, run.Workspace);
        Assert.Equal([RunResources.Prefix + run.Record.RunId], scenario.Sandbox!.Removed);
        Assert.Empty(scenario.Host.Created);
    }

    [Fact]
    public async Task A_run_takes_the_five_values_of_the_newest_row()
    {
        var store = new FakeRoleSettingsStore();
        store.Add(
            AgentRole.Writer,
            new RoleValues(Model: "claude-opus-5-6", Effort: "max", MaxTurns: 7, MaxBudgetUsd: 5.5m, TimeoutSeconds: 1));
        await using var scenario = RunScenario.InProcess().AgentNeverFinishes(timeoutSeconds: 600)
            .ConfigureServices(services => services.Replace(ServiceDescriptor.Singleton<IRoleSettingsStore>(store)));
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        limit.CancelAfter(TimeSpan.FromSeconds(30));

        var run = await scenario.RunTaskAsync(limit.Token);

        Assert.Equal(RunOutcome.TimedOut, run.Outcome);
        var spec = Assert.Single(scenario.Sandbox!.StartedSpecs);
        Assert.Equal("claude-opus-5-6", ValueOf(spec, "--model"));
        Assert.Equal("max", ValueOf(spec, "--effort"));
        Assert.Equal("7", ValueOf(spec, "--max-turns"));
        Assert.Equal("5.5", ValueOf(spec, "--max-budget-usd"));
    }

    [Fact]
    public async Task A_row_that_breaks_the_rule_leaves_the_values_of_the_file()
    {
        var store = new FakeRoleSettingsStore();
        store.Add(
            AgentRole.Writer,
            new RoleValues(Model: "made-up", Effort: "max", MaxTurns: 7, MaxBudgetUsd: 5.5m, TimeoutSeconds: 600));
        await using var scenario = RunScenario.InProcess().AgentChangesNothing()
            .ConfigureServices(services => services.Replace(ServiceDescriptor.Singleton<IRoleSettingsStore>(store)));

        await scenario.RunTaskAsync(TestContext.Current.CancellationToken);

        var spec = Assert.Single(scenario.Sandbox!.StartedSpecs);
        Assert.Equal("claude-sonnet-5-5", ValueOf(spec, "--model"));
        Assert.Equal("30", ValueOf(spec, "--max-turns"));
        Assert.Equal("2", ValueOf(spec, "--max-budget-usd"));
    }

    [Fact]
    public async Task A_run_whose_agent_commits_a_token_pushes_nothing()
    {
        await using var scenario = RunScenario.InProcess().AgentCommitsTheClaudeToken();

        var run = await scenario.RunTaskAsync(TestContext.Current.CancellationToken);

        Assert.Equal(RunOutcome.SecretDetected, run.Outcome);
        Assert.Equal("secret found in commit: CLAUDE_CODE_OAUTH_TOKEN", run.Record.Error);
        Assert.Empty(scenario.Host.Created);
        Assert.False(run.RemoteHasAgentBranch);
        Assert.Equal(WorkspaceState.Archived, run.Workspace);
    }

    [Fact]
    public async Task Spans_hold_no_token()
    {
        var records = new ConcurrentQueue<SpanRecord>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == Spans.SourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            ActivityStopped = span => records.Enqueue(SpanRecords.Of(span)),
        };
        ActivitySource.AddActivityListener(listener);
        await using var leaking = RunScenario.InProcess().AgentCommitsTheClaudeToken();
        await using var failing = RunScenario.InProcess()
            .WorkspaceCannotBeCreated($"could not reach the remote with {RunScenario.GitHubToken}");

        var first = await leaking.RunTaskAsync(TestContext.Current.CancellationToken);
        await failing.RunTaskAsync(TestContext.Current.CancellationToken);

        Assert.Contains(records, record => record.Texts.GetValueOrDefault("cade.run.id") == first.Record.RunId);
        var written = records.SelectMany(TextsOf).ToList();
        Assert.DoesNotContain(written, text => text.Contains(RunScenario.ClaudeToken, StringComparison.Ordinal));
        Assert.DoesNotContain(written, text => text.Contains(RunScenario.GitHubToken, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_failing_span_store_changes_no_outcome()
    {
        var ct = TestContext.Current.CancellationToken;
        using var called = new ManualResetEventSlim();
        var store = new ScriptedSpanStore((_, _) =>
        {
            called.Set();
            return Task.FromException(new InvalidOperationException("The store is away."));
        });
        var events = new RecordingRunEvents(published =>
        {
            if (published.Content is RunEventContent.Said)
            {
                called.Wait(TimeSpan.FromSeconds(2), ct);
            }

            return false;
        });
        await using var plain = RunScenario.InProcess().AgentEditsTheReadme();
        await using var failing = RunScenario.InProcess().AgentEditsTheReadme()
            .WithRunEvents(events)
            .ConfigureServices(services => AddSpanStore(services, store));

        var expected = await plain.RunTaskAsync(ct);
        var tracing = failing.Services.GetRequiredService<TracerProvider>();

        var ended = new TaskCompletionSource();
        var flushing = FlushUntilAsync(tracing, ended.Task);
        ScenarioResult run;
        bool storeCalledDuringTheRun;
        try
        {
            run = await failing.RunTaskAsync(ct);
            storeCalledDuringTheRun = store.Batches.Count > 0;
        }
        finally
        {
            ended.SetResult();
            await flushing;
        }

        tracing.ForceFlush();

        Assert.True(storeCalledDuringTheRun);
        Assert.Equal(expected.Outcome, run.Outcome);
        Assert.Equal(CommitCountOf(plain, expected), CommitCountOf(failing, run));
    }

    [Fact]
    public async Task A_run_whose_workspace_cannot_be_created_records_the_error_without_the_token()
    {
        await using var scenario = RunScenario.InProcess()
            .WorkspaceCannotBeCreated($"could not reach the remote with {RunScenario.GitHubToken}");

        var run = await scenario.RunTaskAsync(TestContext.Current.CancellationToken);

        Assert.Equal(RunOutcome.OrchestratorError, run.Outcome);
        Assert.Equal($"could not reach the remote with {SecretSet.RedactionMarker}", run.Record.Error);
        Assert.Equal(WorkspaceState.Deleted, run.Workspace);
    }

    [Fact]
    public async Task A_run_that_fails_after_it_started_still_writes_its_record()
    {
        await using var scenario = RunScenario.InProcess().WorkspaceCannotBeCreated("boom");

        var run = await scenario.RunTaskAsync(TestContext.Current.CancellationToken);

        Assert.True(File.Exists(Path.Combine(scenario.RunDirectoryOf(run), RunDirectoryLayout.RecordFile)));
        Assert.Equal(RunOutcome.OrchestratorError, run.Outcome);
        Assert.Equal("", run.Record.BaseCommit);
    }

    [Fact]
    public async Task A_run_whose_workspace_cannot_be_archived_records_why()
    {
        await using var scenario = RunScenario.InProcess().AgentCommitsTheClaudeToken().WorkspaceCannotBeArchived("disk says no");

        var run = await scenario.RunTaskAsync(TestContext.Current.CancellationToken);

        Assert.Equal(RunOutcome.SecretDetected, run.Outcome);
        Assert.Equal(
            "secret found in commit: CLAUDE_CODE_OAUTH_TOKEN. Also could not archive the workspace: disk says no",
            run.Record.Error);
        Assert.Equal(WorkspaceState.StillOnDisk, run.Workspace);
    }

    [Fact]
    public async Task A_run_whose_git_directory_cannot_be_deleted_keeps_its_outcome_and_records_why()
    {
        await using var scenario = RunScenario.InProcess().AgentChangesNothing().GitDirectoryCannotBeDeleted("device is busy");

        var run = await scenario.RunTaskAsync(TestContext.Current.CancellationToken);

        Assert.Equal(RunOutcome.NoChanges, run.Outcome);
        Assert.Equal("could not delete the git directory: device is busy", run.Record.Error);
        Assert.Equal(WorkspaceState.Deleted, run.Workspace);
        Assert.False(scenario.GitDirectoriesAreEmpty);
    }

    [Fact]
    public async Task A_run_whose_workspace_cannot_be_deleted_keeps_its_outcome_and_records_why()
    {
        await using var scenario = RunScenario.InProcess().AgentEditsTheReadme().WorkspaceCannotBeDeleted("device is busy");

        var run = await scenario.RunTaskAsync(TestContext.Current.CancellationToken);

        Assert.Equal(RunOutcome.Committed, run.Outcome);
        Assert.Equal("could not delete the workspace: device is busy", run.Record.Error);
        Assert.Equal(WorkspaceState.Archived, run.Workspace);
    }

    [Fact]
    public async Task A_cancelled_run_removes_its_sandbox_and_archives_its_workspace()
    {
        await using var scenario = RunScenario.InProcess().AgentNeverFinishes(timeoutSeconds: 60);
        using var cancellation = new CancellationTokenSource();

        var running = scenario.RunTaskAsync(cancellation.Token);
        await scenario.Sandbox!.FirstLineSent.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        await cancellation.CancelAsync();
        var run = await running;

        Assert.Equal(RunOutcome.Cancelled, run.Outcome);
        Assert.Equal([RunResources.Prefix + run.Record.RunId], scenario.Sandbox.Removed);
        Assert.Equal(WorkspaceState.Archived, run.Workspace);
        Assert.Empty(scenario.Host.Created);
    }

    [Fact]
    public async Task A_run_cancelled_between_steps_starts_no_further_step()
    {
        await using var scenario = RunScenario.InProcess().AgentEditsTheReadme().CancelledAfterTheWorkspaceIsCreated();

        var run = await scenario.RunTaskAsync(TestContext.Current.CancellationToken);

        Assert.Equal(RunOutcome.Cancelled, run.Outcome);
        Assert.Null(run.Record.Error);
        Assert.Empty(scenario.Sandbox!.Started);
        Assert.Empty(scenario.Sandbox.Removed);
        Assert.Equal(WorkspaceState.Archived, run.Workspace);
        Assert.Empty(scenario.Host.Created);
        Assert.False(run.RemoteHasAgentBranch);
    }

    [Fact]
    public async Task A_cancel_exception_without_a_cancel_request_is_an_orchestrator_error()
    {
        var timeout = new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout.");
        await using var scenario = RunScenario.InProcess().WithRuntime(new StartFailsRuntime(timeout));

        var run = await scenario.RunTaskAsync(TestContext.Current.CancellationToken);

        Assert.Equal(RunOutcome.OrchestratorError, run.Outcome);
        Assert.Contains(timeout.Message, run.Record.Error);
    }

    [Fact]
    public async Task A_fix_run_commits_on_top_of_the_earlier_commit()
    {
        await using var scenario = RunScenario.InProcess().AgentEditsTheReadme();
        scenario.Sandbox!.Then("fix-success");
        var first = await scenario.RunTaskAsync(TestContext.Current.CancellationToken);
        var earlier = first.Report.Commit!;

        var fix = await scenario.RunAsync(
            scenario.FixRequest(first, "the build failed", ScriptedSandboxRuntime.HandoffText),
            TestContext.Current.CancellationToken);

        Assert.Equal(RunOutcome.Committed, fix.Outcome);
        Assert.Equal(RunKind.Fix, fix.Record.Kind);
        Assert.Equal(first.Record.RunId + "-fix-1", fix.Record.RunId);
        Assert.Equal(earlier.Value, fix.Record.BaseCommit);
        Assert.Equal(WorkspaceState.Deleted, fix.Workspace);
        using (var gitDirectory = new Repository(scenario.GitDirectoryOf(fix.Record.RunId)))
        {
            var commit = gitDirectory.Branches[RunScenario.AgentBranchName].Tip;
            Assert.Equal(earlier.Value, Assert.Single(commit.Parents).Sha);
            Assert.NotNull(commit["fix-change.txt"]);
            Assert.NotNull(commit["fake-change.txt"]);
        }

        Assert.True(Directory.Exists(scenario.GitDirectoryOf(first.Record.RunId)));
    }

    [Fact]
    public async Task A_fix_run_prompt_holds_the_failure_and_the_handoff()
    {
        await using var scenario = RunScenario.InProcess().AgentEditsTheReadme();
        scenario.Sandbox!.Then("fix-success");
        var first = await scenario.RunTaskAsync(TestContext.Current.CancellationToken);

        await scenario.RunAsync(
            scenario.FixRequest(first, "the build failed", "earlier handoff text"), TestContext.Current.CancellationToken);

        var fixSpec = scenario.Sandbox.StartedSpecs[1];
        var prompt = fixSpec.Command.Arguments[fixSpec.Command.Arguments.ToList().IndexOf("-p") + 1];
        Assert.EndsWith(" FIX the build failed HANDOFF earlier handoff text", prompt, StringComparison.Ordinal);
        Assert.Equal(Path.Combine(scenario.RunDirectoryOf(first.Record.RunId + "-fix-1"), "handoff"), fixSpec.Handoff?.Value);
    }

    [Fact]
    public async Task Fix_and_review_prompts_hold_the_handoff_without_the_token()
    {
        await using var scenario = RunScenario.InProcess().AgentEditsTheReadme();
        scenario.Sandbox!.Then("fix-success").Then("review-approve");
        var first = await scenario.RunTaskAsync(TestContext.Current.CancellationToken);
        var handoff = $"env dump {RunScenario.ClaudeToken} end";

        await scenario.RunAsync(scenario.FixRequest(first, "the build failed", handoff), TestContext.Current.CancellationToken);
        await scenario.RunAsync(
            scenario.ReviewRequest(CommitId.Parse(SampleRun.BaseCommit), "the diff", handoff),
            TestContext.Current.CancellationToken);

        foreach (var spec in scenario.Sandbox.StartedSpecs.Skip(1))
        {
            var arguments = spec.Command.Arguments.ToList();
            var prompt = arguments[arguments.IndexOf("-p") + 1];
            Assert.Contains($"env dump {SecretSet.RedactionMarker} end", prompt, StringComparison.Ordinal);
            Assert.DoesNotContain(RunScenario.ClaudeToken, prompt, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task A_review_run_returns_the_verdict_without_a_workspace()
    {
        await using var scenario = RunScenario.InProcess().AgentEditsTheReadme()
            .WithHarnessFile("projects/sample/sidecars.json", SampleSidecars);
        scenario.Sandbox!.Then("review-approve");

        var review = await scenario.RunAsync(
            scenario.ReviewRequest(CommitId.Parse(SampleRun.BaseCommit), "the diff", null),
            TestContext.Current.CancellationToken);

        Assert.Equal(RunOutcome.Reviewed, review.Outcome);
        Assert.Equal(RunKind.Review, review.Record.Kind);
        Assert.Equal("update-readme-file-20261210080910-review-1", review.Record.RunId);
        Assert.Equal(ReviewApproval.Approve, review.Report.Record.Telemetry?.Verdict?.Approval);
        var spec = Assert.Single(scenario.Sandbox.StartedSpecs);
        Assert.Null(spec.Workspace);
        Assert.Null(spec.Handoff);
        Assert.Empty(scenario.Sandbox.StartedSidecars);
        Assert.DoesNotContain(scenario.Sandbox.Events, e => e.StartsWith("start-sidecar", StringComparison.Ordinal));
        var arguments = spec.Command.Arguments.ToList();
        Assert.Contains("--json-schema", arguments);
        Assert.Equal("claude-sonnet-5-5", arguments[arguments.IndexOf("--model") + 1]);
        Assert.Equal("15", arguments[arguments.IndexOf("--max-turns") + 1]);
        Assert.Equal("1", arguments[arguments.IndexOf("--max-budget-usd") + 1]);
        Assert.Equal(WorkspaceState.Deleted, review.Workspace);
        Assert.True(scenario.GitDirectoriesAreEmpty);
        Assert.Null(review.Report.Workspace);
    }

    [Fact]
    public async Task A_review_run_without_a_verdict_is_an_agent_failure()
    {
        await using var scenario = RunScenario.InProcess().AgentEditsTheReadme();
        scenario.Sandbox!.Then("review-none");

        var review = await scenario.RunAsync(
            scenario.ReviewRequest(CommitId.Parse(SampleRun.BaseCommit), "the diff", null),
            TestContext.Current.CancellationToken);

        Assert.Equal(RunOutcome.AgentFailed, review.Outcome);
        Assert.Contains("the reviewer returned no verdict", scenario.SavedRecord!.Result.Errors);
        Assert.Null(review.Report.Record.Telemetry?.Verdict);
    }

    [Fact]
    public async Task A_review_run_that_asks_for_changes_returns_that_verdict()
    {
        await using var scenario = RunScenario.InProcess().AgentEditsTheReadme();
        scenario.Sandbox!.Then("review-changes");

        var review = await scenario.RunAsync(
            scenario.ReviewRequest(CommitId.Parse(SampleRun.BaseCommit), "the diff", null),
            TestContext.Current.CancellationToken);

        Assert.Equal(RunOutcome.Reviewed, review.Outcome);
        Assert.Equal(ReviewApproval.RequestChanges, review.Report.Record.Telemetry?.Verdict?.Approval);
    }

    [Fact]
    public async Task A_document_of_the_agent_is_kept_with_its_picture()
    {
        await using var scenario = RunScenario.InProcess().AgentWritesADocument();

        var run = await scenario.RunTaskAsync(TestContext.Current.CancellationToken);

        AssertCommitsTheFakeChangeAlone(scenario, run);
        Assert.Equal(AgentDocumentOutcome.Kept, run.Record.Document);
        var copy = Path.Combine(scenario.RunDirectoryOf(run), RunDirectoryLayout.DocumentFolder);
        var text = File.ReadAllText(Path.Combine(copy, "document.md"));
        Assert.StartsWith("# Paging for the list", text, StringComparison.Ordinal);
        var fixture = Path.Combine(RepositoryRoot.Path, "tests", "Cade.Tests", "FakeClaude", "paging.png");
        Assert.Equal(File.ReadAllBytes(fixture), File.ReadAllBytes(Path.Combine(copy, "pictures", "paging.png")));
    }

    [Fact]
    public async Task A_token_in_a_document_is_not_copied()
    {
        await using var scenario = RunScenario.InProcess().AgentWritesADocumentWithTokens();

        var run = await scenario.RunTaskAsync(TestContext.Current.CancellationToken);

        Assert.Equal(AgentDocumentOutcome.Kept, run.Record.Document);
        var runDirectory = scenario.RunDirectoryOf(run);
        var written = File.ReadAllText(Path.Combine(runDirectory, RunDirectoryLayout.HandoffFolder, "document.md"));
        Assert.Contains(RunScenario.ClaudeToken, written, StringComparison.Ordinal);
        Assert.Contains(ScriptedSandboxRuntime.MadeUpToken, written, StringComparison.Ordinal);
        var copied = File.ReadAllText(Path.Combine(runDirectory, RunDirectoryLayout.DocumentFolder, "document.md"));
        Assert.DoesNotContain(RunScenario.ClaudeToken, copied, StringComparison.Ordinal);
        Assert.DoesNotContain(ScriptedSandboxRuntime.MadeUpToken, copied, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_refused_document_leaves_the_run_as_it_was()
    {
        await using var large = RunScenario.InProcess().AgentWritesALargeDocument();
        await using var otherKind = RunScenario.InProcess().AgentWritesADocumentWithAnotherFile();
        await using var linked = RunScenario.InProcess().AgentWritesADocumentWithALink();

        await AssertRefusedAsync(large, AgentDocumentOutcome.TextTooLarge);
        await AssertRefusedAsync(otherKind, AgentDocumentOutcome.NotAPicture);
        await AssertRefusedAsync(linked, AgentDocumentOutcome.Linked);
    }

    [Fact]
    public async Task A_run_without_a_document_records_none()
    {
        await using var scenario = RunScenario.InProcess().AgentEditsTheReadme();

        var run = await scenario.RunTaskAsync(TestContext.Current.CancellationToken);

        Assert.Null(run.Record.Document);
        Assert.False(Directory.Exists(Path.Combine(scenario.RunDirectoryOf(run), RunDirectoryLayout.DocumentFolder)));
    }

    private static string ValueOf(SandboxSpec spec, string flag) =>
        spec.Command.Arguments[spec.Command.Arguments.ToList().IndexOf(flag) + 1];

    private static void AddSpanStore(IServiceCollection services, ISpanStore store)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Cade:Spans:RetentionDays"] = "1" })
            .Build();

        services.AddOpenTelemetryExport(configuration);
        services.AddSingleton(store);
    }

    private static Task FlushUntilAsync(TracerProvider tracing, Task ended) =>
        Task.Run(async () =>
        {
            while (!ended.IsCompleted)
            {
                tracing.ForceFlush();
                await Task.Delay(TimeSpan.FromMilliseconds(1));
            }
        });

    private static IEnumerable<string> TextsOf(SpanRecord record) =>
        [record.Name, .. record.Texts.Values, .. record.Marks.Select(mark => mark.Name)];

    private static int CommitCountOf(RunScenario scenario, ScenarioResult run)
    {
        using var gitDirectory = new Repository(scenario.GitDirectoryOf(run.Record.RunId));
        return gitDirectory.Branches[RunScenario.AgentBranchName].Commits.Count();
    }

    private static async Task AssertRefusedAsync(RunScenario scenario, AgentDocumentOutcome reason)
    {
        var run = await scenario.RunTaskAsync(TestContext.Current.CancellationToken);

        AssertCommitsTheFakeChangeAlone(scenario, run);
        Assert.Equal(reason, run.Record.Document);
        Assert.False(Directory.Exists(Path.Combine(scenario.RunDirectoryOf(run), RunDirectoryLayout.DocumentFolder)));
    }

    private static void AssertCommitsTheFakeChangeAlone(RunScenario scenario, ScenarioResult run)
    {
        Assert.Equal(RunOutcome.Committed, run.Outcome);
        Assert.Equal(WorkspaceState.Deleted, run.Workspace);

        using var gitDirectory = new Repository(scenario.GitDirectoryOf(run.Record.RunId));
        var commit = gitDirectory.Branches[RunScenario.AgentBranchName].Tip;
        var parent = Assert.Single(commit.Parents);
        Assert.Equal(run.Record.BaseCommit, parent.Sha);
        Assert.Equal(RunScenario.TaskTitle, commit.MessageShort);
        var change = Assert.Single(gitDirectory.Diff.Compare<TreeChanges>(parent.Tree, commit.Tree));
        Assert.Equal("fake-change.txt", change.Path);
    }
}
