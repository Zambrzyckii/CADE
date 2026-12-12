using Cade.Domain.Workspaces;
using Cade.Worker.Git;
using LibGit2Sharp;

namespace Cade.Tests.Git;

public sealed class WorkspaceTests : IDisposable
{
    private readonly TempRepo _source = TempRepo.Create();
    private readonly TempDir _data = new();

    public void Dispose()
    {
        _data.Dispose();
        _source.Dispose();
    }

    private Workspace CreateWorkspace() => TestStorage.CreateWorkspace(_data.Path, _source.Path);

    [Fact]
    public void OpenVerified_accepts_a_fresh_workspace()
    {
        var ws = CreateWorkspace();

        using var repo = Workspaces.OpenVerified(ws);

        Assert.Equal("agent/t1", repo.Head.FriendlyName);
    }

    [Fact]
    public void OpenVerified_rejects_core_worktree()
    {
        var ws = CreateWorkspace();
        using var elsewhere = new TempDir();
        using (var repo = new Repository(ws.Location.Value))
        {
            repo.Config.Set("core.worktree", elsewhere.Path);
        }

        Assert.Throws<InvalidOperationException>(() => Workspaces.OpenVerified(ws));
    }

    [Fact]
    public void OpenVerified_rejects_a_git_file()
    {
        var ws = CreateWorkspace();
        using var other = TempRepo.Create();
        var gitPath = Path.Combine(ws.Location.Value, ".git");
        Directory.Delete(gitPath, recursive: true);
        File.WriteAllText(gitPath, $"gitdir: {Path.Combine(other.Path, ".git")}\n");

        Assert.Throws<InvalidOperationException>(() => Workspaces.OpenVerified(ws));
    }

    [Fact]
    public void OpenVerified_rejects_a_symlinked_git_directory()
    {
        var ws = CreateWorkspace();
        using var elsewhere = new TempDir();
        var gitPath = Path.Combine(ws.Location.Value, ".git");
        var moved = Path.Combine(elsewhere.Path, ".git");
        Directory.Move(gitPath, moved);
        Directory.CreateSymbolicLink(gitPath, moved);

        Assert.Throws<InvalidOperationException>(() => Workspaces.OpenVerified(ws));
    }

    [Fact]
    public void OpenVerified_rejects_alternates()
    {
        var ws = CreateWorkspace();
        using var other = TempRepo.Create();
        File.WriteAllText(
            Path.Combine(ws.Location.Value, ".git", "objects", "info", "alternates"),
            Path.Combine(other.Path, ".git", "objects") + "\n");

        Assert.Throws<InvalidOperationException>(() => Workspaces.OpenVerified(ws));
    }

    [Fact]
    public void OpenVerified_rejects_commondir()
    {
        var ws = CreateWorkspace();
        using var other = TempRepo.Create();
        var gitPath = Path.Combine(ws.Location.Value, ".git");
        File.WriteAllText(
            Path.Combine(gitPath, "commondir"),
            Path.GetRelativePath(gitPath, Path.Combine(other.Path, ".git")) + "\n");

        Assert.Throws<InvalidOperationException>(() => Workspaces.OpenVerified(ws));
    }

    [Fact]
    public void OpenVerified_rejects_a_symlink_inside_git()
    {
        var ws = CreateWorkspace();
        using var other = TempRepo.Create();
        var objectsPath = Path.Combine(ws.Location.Value, ".git", "objects");
        Directory.Delete(objectsPath, recursive: true);
        Directory.CreateSymbolicLink(objectsPath, Path.Combine(other.Path, ".git", "objects"));

        Assert.Throws<InvalidOperationException>(() => Workspaces.OpenVerified(ws));
    }
}
