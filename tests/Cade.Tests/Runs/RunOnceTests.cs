using System.Runtime.Versioning;
using Cade.Adapters.Docker;
using Cade.Worker.Runs;
using Docker.DotNet;
using LibGit2Sharp;
using Microsoft.Extensions.Options;

namespace Cade.Tests.Runs;

[Trait("Category", "Docker")]
[SupportedOSPlatform("linux")]
public sealed class RunOnceTests : IDisposable
{
    private static readonly string AgentBranch = "agent/" + RunOnceFixture.TaskId;

    private readonly TempRepo _seed = TempRepo.Create();
    private readonly TempDir _remote = new();
    private readonly DockerClient _docker = new DockerClientBuilder().Build();
    private readonly RunOnceFixture _fixture;

    public RunOnceTests()
    {
        _fixture = new RunOnceFixture(
            new DockerSandboxRuntime(
                _docker,
                Options.Create(new DockerSandboxOptions { Network = DockerTestEnvironment.SandboxNetwork, ProxyUrl = "http://cade-proxy:3128" })),
            _remote.Path);
    }

    public void Dispose()
    {
        _fixture.Dispose();
        _docker.Dispose();
        _remote.Dispose();
        _seed.Dispose();
    }

    [Fact]
    public async Task Fake_success_ends_with_a_pull_request_and_a_record()
    {
        var record = await Run();

        Assert.Equal(RunOutcome.PullRequestOpened, record.Outcome);
        Assert.Equal(new Uri("https://example.invalid/pr/1"), record.PullRequest);
        var draft = Assert.Single(_fixture.Host.Created);
        Assert.Equal(AgentBranch, draft.Head.Value);
        Assert.Equal("main", draft.Base.Value);
        Assert.Equal(RunOnceFixture.TaskTitle, draft.Title.Value);
        Assert.Equal([RunOnceFixture.GitHubToken], _fixture.Host.CreateTokens);

        using (var source = new Repository(_remote.Path))
        {
            var commit = source.Branches[AgentBranch].Tip;
            Assert.Equal(source.Branches["main"].Tip.Sha, Assert.Single(commit.Parents).Sha);
            Assert.Equal("Owner", commit.Author.Name);
            Assert.Equal("owner@example.invalid", commit.Author.Email);
            Assert.Equal(RunOnceFixture.TaskTitle, commit.MessageShort);
        }

        var runDirectory = _fixture.RunDirectory(record);
        Assert.Equal(record, RunRecordStore.Read(Path.Combine(runDirectory, RunRecordStore.FileName)));
        Assert.Equal(5, File.ReadAllLines(Path.Combine(runDirectory, "transcript.jsonl")).Length);
        Assert.False(Directory.Exists(Path.Combine(_fixture.Layout.Workspaces, record.RunId)));
    }

    [Fact]
    public async Task Agent_without_changes_opens_no_pull_request()
    {
        var record = await Run("nochange");

        Assert.Equal(RunOutcome.NoChanges, record.Outcome);
        Assert.Empty(_fixture.Host.Created);
        Assert.False(SourceHasAgentBranch());
        Assert.False(Directory.Exists(Path.Combine(_fixture.Layout.Workspaces, record.RunId)));
    }

    [Fact]
    public async Task Failed_agent_keeps_workspace_and_records_AgentFailed()
    {
        var record = await Run("fail");

        Assert.Equal(RunOutcome.AgentFailed, record.Outcome);
        Assert.Equal(1, record.ExitCode);
        Assert.Empty(_fixture.Host.Created);
        AssertWorkspaceKeptWithGitHidden(record);
        Assert.True(File.Exists(Path.Combine(_fixture.RunDirectory(record), RunRecordStore.FileName)));
    }

    [Fact]
    public async Task Commit_with_a_secret_is_not_pushed()
    {
        var record = await Run("leak");

        Assert.Equal(RunOutcome.OrchestratorError, record.Outcome);
        Assert.Contains("CLAUDE_CODE_OAUTH_TOKEN", record.Error);
        Assert.DoesNotContain(RunOnceFixture.ClaudeToken, record.Error);
        Assert.Empty(_fixture.Host.Created);
        Assert.False(SourceHasAgentBranch());
        AssertWorkspaceKeptWithGitHidden(record);
    }

    private void AssertWorkspaceKeptWithGitHidden(RunRecord record)
    {
        var workspace = Path.Combine(_fixture.Layout.Workspaces, record.RunId);
        Assert.True(Directory.Exists(workspace));
        Assert.False(Directory.Exists(Path.Combine(workspace, ".git")));
        Assert.True(Directory.Exists(Path.Combine(workspace, ".git.untrusted")));
    }

    private async Task<RunRecord> Run(string? scenario = null)
    {
        DockerTestEnvironment.Require(TestImages.FakeClaude);
        if (scenario is not null)
        {
            _seed.Commit(".cade-fake-script", scenario + "\n", "Add fake script");
        }

        Repository.Clone(_seed.Path, _remote.Path, new CloneOptions { IsBare = true });

        return await _fixture.Subject.ExecuteAsync(_fixture.Request(), CancellationToken.None);
    }

    private bool SourceHasAgentBranch()
    {
        using var source = new Repository(_remote.Path);
        return source.Branches[AgentBranch] is not null;
    }
}
