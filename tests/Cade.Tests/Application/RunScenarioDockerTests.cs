using System.Runtime.Versioning;
using System.Text.Json;
using Cade.Adapters.Local.Runs;
using Cade.Domain.Runs;
using LibGit2Sharp;

namespace Cade.Tests.Application;

[Trait("Category", "Docker")]
[SupportedOSPlatform("linux")]
public sealed class RunScenarioDockerTests
{
    [Fact]
    public async Task Fake_success_ends_with_a_pull_request_and_a_record()
    {
        await using var scenario = RunScenario.InDocker().AgentEditsTheReadme();

        var run = await scenario.RunTaskAsync(TestContext.Current.CancellationToken);

        Assert.Equal(RunOutcome.PullRequestOpened, run.Outcome);
        Assert.Equal(new Uri("https://example.invalid/pr/1"), run.PullRequest);
        var draft = Assert.Single(scenario.Host.Created);
        Assert.Equal(RunScenario.AgentBranchName, draft.Head.Value);
        Assert.Equal("main", draft.Base.Value);
        Assert.Equal(RunScenario.TaskTitle, draft.Title.Value);
        Assert.Equal([RunScenario.GitHubToken], scenario.Host.CreateTokens);

        using (var source = new Repository(scenario.Remote.Path))
        {
            var commit = source.Branches[RunScenario.AgentBranchName].Tip;
            Assert.Equal(source.Branches["main"].Tip.Sha, Assert.Single(commit.Parents).Sha);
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
        Assert.Equal(WorkspaceState.Deleted, run.Workspace);
    }

    [Fact]
    public async Task Agent_without_changes_opens_no_pull_request()
    {
        await using var scenario = RunScenario.InDocker().AgentChangesNothing();

        var run = await scenario.RunTaskAsync(TestContext.Current.CancellationToken);

        Assert.Equal(RunOutcome.NoChanges, run.Outcome);
        Assert.Empty(scenario.Host.Created);
        Assert.False(run.RemoteHasAgentBranch);
        Assert.Equal(WorkspaceState.Deleted, run.Workspace);
    }

    [Fact]
    public async Task Failed_agent_keeps_workspace_and_records_AgentFailed()
    {
        await using var scenario = RunScenario.InDocker().AgentFails();

        var run = await scenario.RunTaskAsync(TestContext.Current.CancellationToken);

        Assert.Equal(RunOutcome.AgentFailed, run.Outcome);
        Assert.Equal(1, run.Record.ExitCode);
        Assert.Empty(scenario.Host.Created);
        Assert.Equal(WorkspaceState.KeptWithGitHidden, run.Workspace);
        Assert.True(File.Exists(Path.Combine(scenario.RunDirectoryOf(run), RunDirectoryLayout.RecordFile)));
    }

    [Fact]
    public async Task Commit_with_a_secret_is_not_pushed()
    {
        await using var scenario = RunScenario.InDocker().AgentCommitsTheClaudeToken();

        var run = await scenario.RunTaskAsync(TestContext.Current.CancellationToken);

        Assert.Equal(RunOutcome.SecretDetected, run.Outcome);
        var error = Assert.Single(scenario.SavedRecord!.Result.Errors);
        Assert.Contains("CLAUDE_CODE_OAUTH_TOKEN", error);
        Assert.DoesNotContain(RunScenario.ClaudeToken, error);
        Assert.Empty(scenario.Host.Created);
        Assert.False(run.RemoteHasAgentBranch);
        Assert.Equal(WorkspaceState.KeptWithGitHidden, run.Workspace);
    }
}
