using Cade.Adapters.Local.Workspaces;
using Cade.Application.Delivery;
using Cade.Domain.Repositories;
using LibGit2Sharp;

namespace Cade.Tests.Adapters.Local;

public sealed class RepositoryMirrorTests
{
    private static readonly RepositoryId Widgets = RepositoryId.Parse("acme/widgets");

    [Fact]
    public void Mirror_is_created_then_fetched()
    {
        using var source = TempRepo.Create();
        using var data = new TempDir();
        var mirror = new RepositoryMirror(TestStorage.Under(data.Path));

        var path = mirror.EnsureUpToDate(RemoteUrl.Parse(source.Path), Widgets, CancellationToken.None);
        var newSha = source.Commit("a.txt", "a", "Add a");
        mirror.EnsureUpToDate(RemoteUrl.Parse(source.Path), Widgets, CancellationToken.None);

        Assert.Equal(Path.Combine(data.Path, "mirrors", "acme", "widgets.git"), path);
        using var repo = new Repository(path);
        Assert.Equal(newSha, repo.Refs["refs/heads/main"].TargetIdentifier);
    }

    [Fact]
    public void Mirror_tracks_every_branch()
    {
        using var source = TempRepo.Create();
        source.CreateBranch("feature");
        using var data = new TempDir();

        var path = new RepositoryMirror(TestStorage.Under(data.Path)).EnsureUpToDate(RemoteUrl.Parse(source.Path), Widgets, CancellationToken.None);

        using var repo = new Repository(path);
        using var sourceRepo = new Repository(source.Path);
        Assert.Equal(sourceRepo.Branches["feature"].Tip.Sha, repo.Refs["refs/heads/feature"].TargetIdentifier);
    }
}
