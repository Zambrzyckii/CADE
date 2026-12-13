using System.Runtime.Versioning;
using System.Text.Json;
using Cade.Adapters.Local.Runs;
using Cade.Application.Sandbox;
using Cade.Domain.Runs;
using Cade.Domain.Secrets;
using LibGit2Sharp;

namespace Cade.Tests.Application;

[SupportedOSPlatform("linux")]
public sealed class RunScenarioTests
{
    private static readonly Uri FirstPullRequest = new("https://example.invalid/pr/1");

    [Fact]
    public async Task A_run_whose_agent_edits_the_readme_opens_a_pull_request_and_deletes_its_workspace()
    {
        await using var scenario = RunScenario.InProcess().AgentEditsTheReadme();

        var run = await scenario.RunTaskAsync(TestContext.Current.CancellationToken);

        Assert.Equal(RunOutcome.PullRequestOpened, run.Outcome);
        Assert.Equal(FirstPullRequest, run.PullRequest);
        Assert.Equal("update-readme-file-20261210080910", run.Record.RunId);
        Assert.Equal(WorkspaceState.Deleted, run.Workspace);
        Assert.True(scenario.GitDirectoriesAreEmpty);
        Assert.True(run.RemoteHasAgentBranch);
        var draft = Assert.Single(scenario.Host.Created);
        Assert.Equal(RunScenario.AgentBranchName, draft.Head.Value);
        Assert.Equal("main", draft.Base.Value);
        Assert.Equal(RunScenario.TaskTitle, draft.Title.Value);
        Assert.Equal([RunScenario.GitHubToken], scenario.Host.CreateTokens);

        using (var remote = new Repository(scenario.Remote.Path))
        {
            var commit = remote.Branches[RunScenario.AgentBranchName].Tip;
            Assert.Equal(remote.Branches["main"].Tip.Sha, Assert.Single(commit.Parents).Sha);
            Assert.Equal("Owner", commit.Author.Name);
            Assert.Equal("owner@example.invalid", commit.Author.Email);
            Assert.Equal(RunScenario.TaskTitle, commit.MessageShort);
        }

        var runDirectory = scenario.RunDirectoryOf(run);
        var recordFile = Path.Combine(runDirectory, RunDirectoryLayout.RecordFile);
        Assert.Equal(recordFile, scenario.SavedRecordLocation);
        Assert.Equal(
            RunRecordDocument.From(scenario.SavedRecord!),
            JsonSerializer.Deserialize<RunRecordDocument>(File.ReadAllText(recordFile), RunRecordDocument.JsonOptions));
        Assert.Equal(5, File.ReadAllLines(Path.Combine(runDirectory, RunDirectoryLayout.TranscriptFile)).Length);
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
        Assert.Equal([SandboxName.Prefix + run.Record.RunId], scenario.Sandbox!.Removed);
        Assert.Empty(scenario.Host.Created);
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
    public async Task A_run_for_a_branch_with_an_open_pull_request_reuses_it()
    {
        var open = new Uri("https://example.invalid/pr/42");
        await using var scenario = RunScenario.InProcess().AgentEditsTheReadme().PullRequestIsAlreadyOpen(open);

        var run = await scenario.RunTaskAsync(TestContext.Current.CancellationToken);

        Assert.Equal(RunOutcome.PullRequestOpened, run.Outcome);
        Assert.Equal(open, run.PullRequest);
        Assert.Equal(open, run.Record.PullRequest);
        Assert.Empty(scenario.Host.Created);
        Assert.True(run.RemoteHasAgentBranch);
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
        await using var scenario = RunScenario.InProcess().AgentEditsTheReadme().GitDirectoryCannotBeDeleted("device is busy");

        var run = await scenario.RunTaskAsync(TestContext.Current.CancellationToken);

        Assert.Equal(RunOutcome.PullRequestOpened, run.Outcome);
        Assert.Equal(FirstPullRequest, run.PullRequest);
        Assert.Equal("could not delete the git directory: device is busy", run.Record.Error);
        Assert.Equal(WorkspaceState.Deleted, run.Workspace);
        Assert.False(scenario.GitDirectoriesAreEmpty);
    }

    [Fact]
    public async Task A_run_whose_workspace_cannot_be_deleted_keeps_its_outcome_and_records_why()
    {
        await using var scenario = RunScenario.InProcess().AgentEditsTheReadme().WorkspaceCannotBeDeleted("device is busy");

        var run = await scenario.RunTaskAsync(TestContext.Current.CancellationToken);

        Assert.Equal(RunOutcome.PullRequestOpened, run.Outcome);
        Assert.Equal(FirstPullRequest, run.PullRequest);
        Assert.Equal(FirstPullRequest, run.Record.PullRequest);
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
        Assert.Equal([SandboxName.Prefix + run.Record.RunId], scenario.Sandbox.Removed);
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
        await using var scenario = RunScenario.InProcess().AgentEditsTheReadme().PullRequestLookupFails(timeout);

        var run = await scenario.RunTaskAsync(TestContext.Current.CancellationToken);

        Assert.Equal(RunOutcome.OrchestratorError, run.Outcome);
        Assert.Contains(timeout.Message, run.Record.Error);
    }
}
