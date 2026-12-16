using System.Runtime.Versioning;
using System.Text.Json;
using Cade.Adapters.Local.Runs;
using Cade.Domain.Repositories;
using Cade.Domain.Reviews;
using Cade.Domain.Runs;
using Docker.DotNet;
using Docker.DotNet.Models;
using LibGit2Sharp;

namespace Cade.Tests.Application;

[Trait("Category", "Docker")]
[SupportedOSPlatform("linux")]
public sealed class RunScenarioDockerTests
{
    [Fact]
    public async Task Fake_success_ends_with_a_commit_and_a_record()
    {
        await using var scenario = RunScenario.InDocker().AgentEditsTheReadme();

        var run = await scenario.RunTaskAsync(TestContext.Current.CancellationToken);

        Assert.Equal(RunOutcome.Committed, run.Outcome);
        Assert.Empty(scenario.Host.Created);
        Assert.False(run.RemoteHasAgentBranch);
        Assert.False(scenario.GitDirectoriesAreEmpty);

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
            JsonSerializer.Deserialize<RunRecordDocument>(File.ReadAllText(recordFile), RunRecordDocument.JsonOptions));
        Assert.Equal(5, File.ReadAllLines(Path.Combine(runDirectory, RunDirectoryLayout.TranscriptFile)).Length);
        Assert.Equal(WorkspaceState.Deleted, run.Workspace);
    }

    [Fact]
    public async Task Agent_without_changes_commits_nothing()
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
        Assert.Equal(WorkspaceState.Archived, run.Workspace);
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
        Assert.Equal(WorkspaceState.Archived, run.Workspace);
    }

    [Fact]
    public async Task A_review_run_in_docker_returns_the_verdict()
    {
        await using var scenario = RunScenario.InDocker();
        using var docker = new DockerClientBuilder().Build();

        var run = await scenario.RunAsync(
            scenario.ReviewRequest(CommitId.Parse(new string('a', 40)), "the diff", null), TestContext.Current.CancellationToken);

        Assert.Equal(RunOutcome.Reviewed, run.Outcome);
        Assert.Equal(ReviewApproval.Approve, run.Report.Record.Telemetry?.Verdict?.Approval);
        Assert.Equal(WorkspaceState.Deleted, run.Workspace);
        await Assert.ThrowsAsync<DockerContainerNotFoundException>(
            () => docker.Containers.InspectContainerAsync("cade-run-" + run.Record.RunId, TestContext.Current.CancellationToken));
        Assert.Empty(await docker.Networks.ListNetworksAsync(
            new NetworksListParameters
            {
                Filters = new Dictionary<string, IDictionary<string, bool>>
                {
                    ["name"] = new Dictionary<string, bool> { ["cade-run-" + run.Record.RunId] = true }
                }
            },
            TestContext.Current.CancellationToken));
    }
}
