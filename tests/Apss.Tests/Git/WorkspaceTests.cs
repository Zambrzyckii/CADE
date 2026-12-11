using System.Diagnostics;
using System.Runtime.Versioning;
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

    [Fact]
    public void HideAgentGit_renames_a_git_directory()
    {
        var ws = CreateWorkspace();

        Workspaces.HideAgentGit(ws);

        Assert.False(Directory.Exists(Path.Combine(ws.Path, ".git")));
        Assert.True(File.Exists(Path.Combine(ws.Path, Workspaces.HiddenGitName, "HEAD")));
    }

    [Fact]
    public void HideAgentGit_renames_a_git_file_without_reading_it()
    {
        var ws = CreateWorkspace();
        var gitPath = Path.Combine(ws.Path, ".git");
        Directory.Delete(gitPath, recursive: true);
        File.WriteAllText(gitPath, "gitdir: /nonexistent\n");

        Workspaces.HideAgentGit(ws);

        Assert.False(File.Exists(gitPath));
        Assert.True(File.Exists(Path.Combine(ws.Path, Workspaces.HiddenGitName)));
    }

    [Fact]
    public void HideAgentGit_renames_a_symlink_without_following_it()
    {
        var ws = CreateWorkspace();
        using var elsewhere = new TempDir();
        var gitPath = Path.Combine(ws.Path, ".git");
        Directory.Delete(gitPath, recursive: true);
        Directory.CreateSymbolicLink(gitPath, elsewhere.Path);

        Workspaces.HideAgentGit(ws);

        var hidden = new FileInfo(Path.Combine(ws.Path, Workspaces.HiddenGitName));
        Assert.Null(new FileInfo(gitPath).LinkTarget);
        Assert.Equal(elsewhere.Path, hidden.LinkTarget);
        Assert.True(Directory.Exists(elsewhere.Path));
    }

    [Fact]
    public void HideAgentGit_renames_a_dangling_symlink()
    {
        var ws = CreateWorkspace();
        var gitPath = Path.Combine(ws.Path, ".git");
        Directory.Delete(gitPath, recursive: true);
        File.CreateSymbolicLink(gitPath, "/nonexistent-apss-target");

        Workspaces.HideAgentGit(ws);

        Assert.Null(new FileInfo(gitPath).LinkTarget);
        Assert.Equal("/nonexistent-apss-target", new FileInfo(Path.Combine(ws.Path, Workspaces.HiddenGitName)).LinkTarget);
    }

    [Fact]
    public void HideAgentGit_replaces_an_entry_the_agent_left_at_the_target_name()
    {
        var ws = CreateWorkspace();
        var squatter = Path.Combine(ws.Path, Workspaces.HiddenGitName);
        Directory.CreateDirectory(Path.Combine(squatter, "inner"));
        File.WriteAllText(Path.Combine(squatter, "inner", "file"), "x");

        Workspaces.HideAgentGit(ws);

        Assert.False(Directory.Exists(Path.Combine(ws.Path, ".git")));
        Assert.True(File.Exists(Path.Combine(squatter, "HEAD")));
        Assert.False(Directory.Exists(Path.Combine(squatter, "inner")));
    }

    [Fact]
    public void HideAgentGit_does_nothing_without_a_git_entry()
    {
        var ws = CreateWorkspace();
        Directory.Delete(Path.Combine(ws.Path, ".git"), recursive: true);

        Workspaces.HideAgentGit(ws);

        Assert.False(Path.Exists(Path.Combine(ws.Path, Workspaces.HiddenGitName)));
    }

    [Fact]
    [SupportedOSPlatform("linux")]
    public void HideAgentGit_works_when_the_agent_made_the_workspace_root_read_only()
    {
        var ws = CreateWorkspace();
        const UnixFileMode readOnly = UnixFileMode.UserRead | UnixFileMode.UserExecute
            | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute;
        File.SetUnixFileMode(ws.Path, readOnly);
        try
        {
            Workspaces.HideAgentGit(ws);

            Assert.False(Directory.Exists(Path.Combine(ws.Path, ".git")));
            Assert.True(File.Exists(Path.Combine(ws.Path, Workspaces.HiddenGitName, "HEAD")));
        }
        finally
        {
            File.SetUnixFileMode(ws.Path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [Fact]
    [SupportedOSPlatform("linux")]
    public void HideAgentGit_replaces_a_squatter_that_contains_a_read_only_directory()
    {
        var ws = CreateWorkspace();
        var squatter = Path.Combine(ws.Path, Workspaces.HiddenGitName);
        var inner = Path.Combine(squatter, "inner", "deep");
        Directory.CreateDirectory(inner);
        File.WriteAllText(Path.Combine(inner, "file"), "x");
        const UnixFileMode readOnly = UnixFileMode.UserRead | UnixFileMode.UserExecute;
        File.SetUnixFileMode(inner, readOnly);
        File.SetUnixFileMode(Path.Combine(squatter, "inner"), readOnly);
        File.SetUnixFileMode(squatter, readOnly);
        try
        {
            Workspaces.HideAgentGit(ws);

            Assert.False(Directory.Exists(Path.Combine(ws.Path, ".git")));
            Assert.True(File.Exists(Path.Combine(squatter, "HEAD")));
            Assert.False(Directory.Exists(Path.Combine(squatter, "inner")));
        }
        finally
        {
            foreach (var path in new[] { inner, Path.Combine(squatter, "inner"), squatter }.Where(Directory.Exists))
            {
                File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
        }
    }

    [Fact]
    [SupportedOSPlatform("linux")]
    public void HideAgentGit_works_when_the_agent_removed_all_access_to_the_workspace_root()
    {
        var ws = CreateWorkspace();
        File.SetUnixFileMode(ws.Path, UnixFileMode.None);
        try
        {
            Workspaces.HideAgentGit(ws);

            Assert.False(Directory.Exists(Path.Combine(ws.Path, ".git")));
            Assert.True(File.Exists(Path.Combine(ws.Path, Workspaces.HiddenGitName, "HEAD")));
        }
        finally
        {
            File.SetUnixFileMode(ws.Path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [Fact]
    [SupportedOSPlatform("linux")]
    public void HasGitEntry_is_true_when_the_workspace_root_cannot_be_searched()
    {
        var ws = CreateWorkspace();
        File.SetUnixFileMode(ws.Path, UnixFileMode.None);
        try
        {
            Assert.True(Workspaces.HasGitEntry(ws.Path));
        }
        finally
        {
            File.SetUnixFileMode(ws.Path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }
}
