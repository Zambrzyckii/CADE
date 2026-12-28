using System.Runtime.Versioning;
using Cade.Adapters.Local.Runs;
using Cade.Application.Ports.Runs;
using Cade.Domain.Repositories;
using Cade.Domain.Reviews;
using Cade.Domain.Runs;
using Cade.Domain.Runs.AgentDocuments;
using Docker.DotNet;
using Docker.DotNet.Models;
using LibGit2Sharp;
using Microsoft.Extensions.DependencyInjection;

namespace Cade.Tests.Application.Runs;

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
            RunRecordDocument.Parse(File.ReadAllText(recordFile)));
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

    [Fact]
    public async Task A_line_of_the_task_picks_the_scenario()
    {
        const string task =
            "# Update the readme file\n\n## Goal\nChange it.\ncade-fake-script: question\n\n"
            + "## Acceptance criteria\n- Done.\n\n## Kind\nchore\n";
        await using var scenario = RunScenario.InDocker().WithTaskText(task);

        var run = await scenario.RunTaskAsync(TestContext.Current.CancellationToken);

        Assert.Equal(RunOutcome.NoChanges, run.Outcome);
        var handoffs = scenario.Services.GetRequiredService<IHandoffStore>();
        Assert.Equal(ScriptedSandboxRuntime.QuestionText.Trim(), handoffs.ReadQuestion(run.Report.Record.Identity.Run));
    }

    [Fact]
    public async Task A_document_made_in_the_sandbox_is_kept()
    {
        await using var scenario = RunScenario.InDocker().AgentWritesADocument();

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
    public async Task A_link_made_in_the_sandbox_is_refused()
    {
        await using var scenario = RunScenario.InDocker().AgentWritesADocumentWithALink();

        var run = await scenario.RunTaskAsync(TestContext.Current.CancellationToken);

        Assert.Equal(AgentDocumentOutcome.Linked, run.Record.Document);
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
