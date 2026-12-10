using Apss.Worker.Git;
using LibGit2Sharp;

namespace Apss.Tests.Git;

public sealed class RepoMirrorTests
{
    [Fact]
    public void Mirror_is_created_then_fetched()
    {
        using var source = TempRepo.Create();
        using var mirrors = new TempDir();
        var mirror = new RepoMirror(mirrors.Path);

        var path = mirror.EnsureUpToDate(source.Path, "acme/widgets");
        var newSha = source.Commit("a.txt", "a", "Add a");
        mirror.EnsureUpToDate(source.Path, "acme/widgets");

        Assert.Equal(Path.Combine(mirrors.Path, "acme", "widgets.git"), path);
        using var repo = new Repository(path);
        Assert.Equal(newSha, repo.Refs["refs/heads/main"].TargetIdentifier);
    }

    [Fact]
    public void Mirror_tracks_every_branch()
    {
        using var source = TempRepo.Create();
        source.CreateBranch("feature");
        using var mirrors = new TempDir();

        var path = new RepoMirror(mirrors.Path).EnsureUpToDate(source.Path, "acme/widgets");

        using var repo = new Repository(path);
        using var sourceRepo = new Repository(source.Path);
        Assert.Equal(sourceRepo.Branches["feature"].Tip.Sha, repo.Refs["refs/heads/feature"].TargetIdentifier);
    }
}
