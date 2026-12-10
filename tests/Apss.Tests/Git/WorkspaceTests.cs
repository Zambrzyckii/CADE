using System.Diagnostics;
using Apss.Worker.Git;
using LibGit2Sharp;

namespace Apss.Tests.Git;

public sealed class WorkspaceTests : IDisposable
{
    private readonly TempRepo _source = TempRepo.Create();
    private readonly TempDir _mirrors = new();
    private readonly TempDir _workspaces = new();
    private readonly string _mirrorPath;

    public WorkspaceTests()
    {
        _mirrorPath = new RepoMirror(_mirrors.Path).EnsureUpToDate(_source.Path, "acme/widgets");
    }

    public void Dispose()
    {
        _workspaces.Dispose();
        _mirrors.Dispose();
        _source.Dispose();
    }

    private Workspace CreateWorkspace(string runId = "r1") =>
        Workspaces.Create(_mirrorPath, _workspaces.Path, "t1", "main", runId);

    [Fact]
    public void Workspace_starts_on_agent_branch_at_base_commit()
    {
        var ws = CreateWorkspace();

        using var repo = new Repository(ws.Path);
        using var sourceRepo = new Repository(_source.Path);
        var sourceSha = sourceRepo.Branches["main"].Tip.Sha;
        Assert.Equal("agent/t1", ws.Branch);
        Assert.Equal("agent/t1", repo.Head.FriendlyName);
        Assert.Equal(sourceSha, repo.Head.Tip.Sha);
        Assert.Equal(sourceSha, ws.BaseCommit);
        Assert.True(File.Exists(Path.Combine(ws.Path, "README.md")));
    }

    [Fact]
    public void Workspace_has_no_alternates()
    {
        var ws = CreateWorkspace();

        Assert.False(File.Exists(Path.Combine(ws.Path, ".git", "objects", "info", "alternates")));
    }

    [Fact]
    public void Create_throws_when_the_run_directory_exists()
    {
        CreateWorkspace();

        Assert.Throws<InvalidOperationException>(() => CreateWorkspace());
    }

    [Fact]
    public void Workspace_shares_no_object_files_with_the_mirror()
    {
        var ws = CreateWorkspace();

        var start = new ProcessStartInfo("/usr/bin/find", [Path.Combine(ws.Path, ".git", "objects"), "-type", "f", "-links", "+1"])
        {
            RedirectStandardOutput = true
        };
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();

        Assert.Equal(0, process.ExitCode);
        Assert.Equal("", output);
    }

    [Fact]
    public void Workspace_has_no_origin_remote()
    {
        var ws = CreateWorkspace();

        using var repo = new Repository(ws.Path);
        Assert.Empty(repo.Network.Remotes);
    }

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
        using (var repo = new Repository(ws.Path))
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
        var gitPath = Path.Combine(ws.Path, ".git");
        Directory.Delete(gitPath, recursive: true);
        File.WriteAllText(gitPath, $"gitdir: {Path.Combine(other.Path, ".git")}\n");

        Assert.Throws<InvalidOperationException>(() => Workspaces.OpenVerified(ws));
    }

    [Fact]
    public void OpenVerified_rejects_a_symlinked_git_directory()
    {
        var ws = CreateWorkspace();
        using var elsewhere = new TempDir();
        var gitPath = Path.Combine(ws.Path, ".git");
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
            Path.Combine(ws.Path, ".git", "objects", "info", "alternates"),
            Path.Combine(other.Path, ".git", "objects") + "\n");

        Assert.Throws<InvalidOperationException>(() => Workspaces.OpenVerified(ws));
    }

    [Fact]
    public void OpenVerified_rejects_commondir()
    {
        var ws = CreateWorkspace();
        using var other = TempRepo.Create();
        var gitPath = Path.Combine(ws.Path, ".git");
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
        var objectsPath = Path.Combine(ws.Path, ".git", "objects");
        Directory.Delete(objectsPath, recursive: true);
        Directory.CreateSymbolicLink(objectsPath, Path.Combine(other.Path, ".git", "objects"));

        Assert.Throws<InvalidOperationException>(() => Workspaces.OpenVerified(ws));
    }
}
