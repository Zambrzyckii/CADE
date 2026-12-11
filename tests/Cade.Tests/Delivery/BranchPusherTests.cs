using Cade.Domain.Errors;
using Cade.Worker.Delivery;
using Cade.Worker.Git;
using LibGit2Sharp;

namespace Cade.Tests.Delivery;

public sealed class BranchPusherTests : IDisposable
{
    private static readonly Signature Author =
        new("Owner", "owner@example.invalid", new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero));

    private readonly TempRepo _source = TempRepo.Create();
    private readonly TempDir _mirrors = new();
    private readonly TempDir _workspaces = new();
    private readonly Workspace _workspace;

    public BranchPusherTests()
    {
        var mirrorPath = new RepoMirror(_mirrors.Path).EnsureUpToDate(_source.Path, "acme/widgets");
        _workspace = Workspaces.Create(mirrorPath, _workspaces.Path, "t1", "main", "r1");
    }

    public void Dispose()
    {
        _workspaces.Dispose();
        _mirrors.Dispose();
        _source.Dispose();
    }

    private static string RemoteBranchSha(string remotePath)
    {
        using var repo = new Repository(remotePath);
        return repo.Refs["refs/heads/agent/t1"].TargetIdentifier;
    }

    [Theory]
    [InlineData("main")]
    [InlineData("feature/x")]
    [InlineData("agentx/1")]
    public void Push_outside_agent_refs_throws_before_any_network_call(string branch)
    {
        using var remote = TempRepo.Create(bare: true);
        using (var repo = new Repository(_workspace.Path))
        {
            if (repo.Branches[branch] is null)
            {
                repo.CreateBranch(branch);
            }
        }

        Assert.Throws<InvalidInputException>(() =>
            new BranchPusher(null).Push(_workspace with { Branch = branch }, remote.Path));

        using var remoteRepo = new Repository(remote.Path);
        Assert.Empty(remoteRepo.Refs);
    }

    [Fact]
    public void Agent_branch_is_force_pushed_to_a_local_bare_remote()
    {
        using var remote = TempRepo.Create(bare: true);
        File.WriteAllText(Path.Combine(_workspace.Path, "a.txt"), "a");
        WorkspaceCommitter.CommitAll(_workspace, "First", Author);
        var pusher = new BranchPusher(null);

        pusher.Push(_workspace, remote.Path);

        string headSha;
        using (var repo = new Repository(_workspace.Path))
        {
            headSha = repo.Head.Tip.Sha;
            Assert.Equal(headSha, RemoteBranchSha(remote.Path));
            repo.Commit("Amended", Author, Author, new CommitOptions { AmendPreviousCommit = true });
            Assert.NotEqual(headSha, repo.Head.Tip.Sha);
            headSha = repo.Head.Tip.Sha;
        }

        pusher.Push(_workspace, remote.Path);

        Assert.Equal(headSha, RemoteBranchSha(remote.Path));
    }

    [Fact]
    public void Push_ignores_remote_redirects_in_the_workspace_config()
    {
        using var real = TempRepo.Create(bare: true);
        using var decoy = TempRepo.Create(bare: true);
        using (var repo = new Repository(_workspace.Path))
        {
            repo.Config.Set($"url.{decoy.Path}.insteadOf", real.Path);
        }

        new BranchPusher(null).Push(_workspace, real.Path);

        Assert.Equal(_workspace.BaseCommit, RemoteBranchSha(real.Path));
        using var decoyRepo = new Repository(decoy.Path);
        Assert.Empty(decoyRepo.Refs);
    }

    [Fact]
    public void Rejected_push_throws()
    {
        using var remote = TempRepo.Create(bare: true);
        var lockFile = Path.Combine(remote.Path, "refs", "heads", "agent", "t1.lock");
        Directory.CreateDirectory(Path.GetDirectoryName(lockFile)!);
        File.WriteAllText(lockFile, "");

        Assert.Throws<InvalidOperationException>(() => new BranchPusher(null).Push(_workspace, remote.Path));
    }
}
